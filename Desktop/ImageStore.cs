using System.Collections.Immutable;
using System.Runtime.InteropServices;
using AwAUI.Imaging;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Oonmo;

internal static class ImageStore
{
    internal static readonly string[] Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.gif", "*.bmp", "*.svg"];
    private const int MaxBytes = 64 * 1024 * 1024;
    internal const long MaxPixels = 50_000_000;

    internal static bool Supported(string name) =>
        Patterns.Contains("*" + Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    internal static Uri? RemoteUri(DocumentImage image) =>
        image.Data.IsEmpty && Uri.TryCreate(image.Target, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri : null;

    internal static string FailureMessage(DocumentImage image, RemoteImageSource? remote) =>
        RemoteUri(image) == null ? "이미지 파일을 열 수 없습니다" :
        remote?.Enabled == true ? "외부 이미지를 불러오지 못했습니다" : "외부 이미지 · 자동 로딩 꺼짐";

    // 문서에서 가져온 주소로 네트워크, 절대 경로, 다른 URI 스킴에 접근하지 않는다.
    internal static string? Resolve(DocumentImage image, string? directory)
    {
        directory = image.Directory ?? directory;
        if (string.IsNullOrEmpty(directory)) return null;
        string relative = Uri.UnescapeDataString(image.Target.Split(['?', '#'], 2)[0]).Replace('\\', '/');
        if (relative.StartsWith('/') || relative.Contains(':') || relative.Any(char.IsControl) ||
            !Supported(relative)) return null;
        return Path.GetFullPath(relative, directory);
    }

    internal static Document Bind(Document doc, DocumentFile? source)
    {
        if (source?.Directory is not { } directory) return doc;
        var blocks = doc.Blocks.ToBuilder();
        for (int i = 0; i < blocks.Count; i++)
            foreach (var (at, image) in blocks[i].Content.Images())
                if (image.Directory == null && image.Data.IsEmpty && RemoteUri(image) == null)
                    blocks[i] = blocks[i].WithImage(at, image with { Directory = directory, DocumentName = source.Name });
        var bound = blocks.ToImmutable();
        return ReferenceEquals(bound, doc.Blocks) ? doc : doc.WithImageBindings(bound);
    }

    internal static async Task<byte[]> Read(Stream stream, CancellationToken token, int limit = MaxBytes)
    {
        InvalidDataException TooLarge() => new(limit < 1024 * 1024
            ? $"이미지 파일이 {limit >> 10}KiB를 넘습니다." : $"이미지 파일이 {limit >> 20}MiB를 넘습니다.");
        if (stream.CanSeek && stream.Length > limit) throw TooLarge();
        using var data = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, token)) > 0)
        {
            if (data.Length + read > limit) throw TooLarge();
            data.Write(buffer, 0, read);
        }
        return data.ToArray();
    }

    internal static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new InvalidDataException("이미지 크기가 잘못되었습니다.");
        if ((long)width * height > MaxPixels)
            throw new InvalidDataException("이미지가 5천만 픽셀을 넘습니다.");
    }

    // 원격 캐시에는 헤더가 허용 범위인 파일만 넣는다. 픽셀은 표시할 때 한 번만 푼다.
    internal static void Validate(byte[] bytes)
    {
        ReadOnlySpan<byte> data = bytes;
        try
        {
            switch (ImageDecoder.DetectFormat(data))
            {
                case ImageFormat.Png:
                    PngImage.Inspect(data);
                    break;
                case ImageFormat.Jpeg:
                    var jpeg = JpegCodec.ReadInfo(bytes);
                    CheckSize(jpeg.Width, jpeg.Height);
                    break;
                case ImageFormat.WebP:
                    var webp = WebPCodec.ReadInfo(bytes);
                    CheckSize(webp.Width, webp.Height);
                    break;
                case ImageFormat.Gif:
                    GifPlayback.Inspect(data);
                    break;
                case ImageFormat.Bmp when data.Length >= 26:
                    if (ReadUInt32LittleEndian(data[14..]) == 12)
                        CheckSize(ReadUInt16LittleEndian(data[18..]), ReadUInt16LittleEndian(data[20..]));
                    else
                        CheckSize(ReadInt32LittleEndian(data[18..]), Math.Abs(ReadInt32LittleEndian(data[22..])));
                    break;
                default:
                    throw new InvalidDataException("지원하지 않거나 손상된 이미지입니다.");
            }
        }
        catch (Exception ex) when (ex is NotSupportedException or OverflowException)
        {
            throw new InvalidDataException("이미지 헤더가 잘못되었습니다.", ex);
        }
    }

    internal static Bitmap Decode(byte[] bytes) => DecodeForDisplay(bytes).Bitmap;

    private static (Bitmap Bitmap, byte[]? Svg, GifPlayback? Gif) DecodeForDisplay(byte[] bytes,
        GifPlayback.Position? resume = null, string? localName = null, byte[]? remoteSvg = null)
    {
        if (localName != null && IsSvg(localName))
        {
            var svg = StaticSvg.Sanitize(bytes);
            return (StaticSvg.Resize(svg), svg, null);
        }
        var format = ImageDecoder.DetectFormat(bytes);
        if (format is not (ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Gif or ImageFormat.WebP or ImageFormat.Bmp))
            throw new InvalidDataException("지원하지 않거나 손상된 이미지입니다.");
        // 디코더가 버퍼를 할당하기 전에 파일에 기록된 픽셀 수를 제한한다.
        try
        {
            if (format == ImageFormat.Png) return (PngImage.Decode(bytes), remoteSvg, null);
            if (format == ImageFormat.Gif)
            {
                GifPlayback.Inspect(bytes);
                var animation = GifCodec.DecodeAnimation(bytes);
                var gif = animation.FrameCount > 1 ? new GifPlayback(animation, resume) : null;
                return (animation.RenderFrame(gif?.Index ?? 0), null, gif);
            }
            return (ImageDecoder.Decode(bytes, MaxPixels), null, null);
        }
        catch (NotSupportedException ex) { throw new InvalidDataException("지원하지 않는 이미지 형식 또는 크기입니다.", ex); }
    }

    private static bool IsSvg(string name) => name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);

    // 삽입과 다른 이름으로 저장할 때도 표시와 같은 검사를 거치고, 원본 바이트만 보관한다.
    private static async Task<byte[]> ReadOriginal(Stream stream, string name)
    {
        var data = await Read(stream, default, IsSvg(name) ? StaticSvg.MaxBytes : MaxBytes);
        await Task.Run(() => DecodeForDisplay(data, localName: name).Bitmap.Dispose());
        return data;
    }

    private static DocumentImage Pending(string name, byte[] bytes) =>
        new(Path.GetFileNameWithoutExtension(name), Uri.EscapeDataString(name))
        {
            Data = ImmutableCollectionsMarshal.AsImmutableArray(bytes)
        };

    internal static async Task<DocumentImage> Import(StorageFile file)
    {
        if (!Supported(file.Name)) throw new InvalidDataException("지원하지 않는 이미지 형식입니다.");
        await using var input = await file.OpenReadAsync();
        var data = await ReadOriginal(input, file.Name);
        return Pending(Path.GetFileName(file.Name), data);
    }

    internal static DocumentImage Screenshot(Bitmap bitmap)
    {
        CheckSize(bitmap.Width, bitmap.Height);
        var png = PngCodec.Encode(bitmap);
        if (png.Length > MaxBytes) throw new InvalidDataException("이미지 파일이 64MB를 넘습니다.");
        return Pending($"screenshot-{DateTime.Now:yyyyMMdd-HHmmss}.png", png) with { Alt = "스크린샷" };
    }

    internal static async Task<Bitmap> Load(DocumentImage image, string? directory, CancellationToken token = default,
        RemoteImageSource? remote = null, bool cachedOnly = false) =>
        (await LoadForDisplay(image, directory, token, remote, cachedOnly)).Bitmap;

    internal static async Task<(Bitmap Bitmap, byte[]? Svg, GifPlayback? Gif)> LoadForDisplay(DocumentImage image,
        string? directory, CancellationToken token, RemoteImageSource? remote, bool cachedOnly = false,
        GifPlayback.Position? resume = null)
    {
        if (RemoteUri(image) is { } uri && remote != null)
        {
            var (bytes, svg) = await remote.Read(uri, token, cachedOnly);
            return await Task.Run(() => DecodeForDisplay(bytes, resume, remoteSvg: svg), token);
        }
        byte[] data;
        string name;
        if (!image.Data.IsEmpty)
        {
            data = ImmutableCollectionsMarshal.AsArray(image.Data)!;
            name = Uri.UnescapeDataString(image.Target);
        }
        else
        {
            name = Resolve(image, directory) ?? throw new FileNotFoundException();
            await using var stream = File.OpenRead(name);
            data = await Read(stream, token, IsSvg(name) ? StaticSvg.MaxBytes : MaxBytes);
        }
        return await Task.Run(() => DecodeForDisplay(data, resume, name), token);
    }

    // 참조한 파일이 없거나 이미지 검사에 실패하면 복사를 생략한다. 권한 등 다른 입출력 오류는 호출자에게 전달한다.
    private static async Task<byte[]?> ReadForCopy(string path)
    {
        try
        {
            await using var input = File.OpenRead(path);
            return await ReadOriginal(input, path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException
            or InvalidDataException or System.Xml.XmlException or EndOfStreamException
            or ArgumentException or FormatException or OverflowException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    // 먼저 필요한 이미지를 저장한다. 성공한 뒤에만 해당 상대 경로를 본문에 기록한다.
    internal static async Task<Document> Prepare(Document doc, DocumentFile destination, Action<string>? onSkipped = null)
    {
        var directory = destination.Directory;
        string folderName = Path.GetFileNameWithoutExtension(destination.Name) + ".assets";
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var skipped = new HashSet<string>(comparer);
        var blocks = doc.Blocks.ToBuilder();
        var paths = new Dictionary<DocumentImage, string>();
        for (int i = 0; i < blocks.Count; i++)
        {
            foreach (var (at, image) in blocks[i].Content.Images())
            {
                var original = Resolve(image, null);
                // 같은 문서의 기존 경로는 그대로 둔다. 다른 문서로 복사한 그림은 같은 폴더에서도 구분한다.
                bool sameDocument = comparer.Equals(image.Directory, directory) &&
                    (image.DocumentName == null || comparer.Equals(image.DocumentName, destination.Name));
                if (image.Data.IsEmpty && (sameDocument || original == null))
                    continue;
                if (!paths.TryGetValue(image, out var target))
                {
                    var bytes = image.Data;
                    if (bytes.IsEmpty && original != null)
                    {
                        var data = skipped.Contains(original) ? null : await ReadForCopy(original);
                        if (data == null)
                        {
                            if (skipped.Add(original)) onSkipped?.Invoke(Path.GetFileName(original));
                            // 사본을 다시 열었을 때와 같은 폴더에서 원래 상대 경로를 해석한다.
                            blocks[i] = blocks[i].WithImage(at, image with
                            {
                                Directory = directory, DocumentName = destination.Name
                            });
                            continue;
                        }
                        bytes = ImmutableCollectionsMarshal.AsImmutableArray(data);
                    }
                    if (directory == null) throw new IOException("이미지가 있는 문서는 로컬 폴더에 저장해 주세요.");
                    string name = Path.GetFileName(original ?? Uri.UnescapeDataString(image.Target));
                    target = await Store(directory, folderName, name, bytes);
                    paths.Add(image, target);
                }
                blocks[i] = blocks[i].WithImage(at, image with
                {
                    Target = target, Data = [], Directory = directory, DocumentName = destination.Name
                });
            }
        }
        if (paths.Count != 0) return Markdown.WithImagePaths(doc, blocks.ToImmutable());
        return skipped.Count == 0 ? doc : doc.WithImageBindings(blocks.ToImmutable());
    }

    private static bool SamePixels(Bitmap a, Bitmap b)
    {
        if (a.Size != b.Size || a.Format != b.Format) return false;
        for (int y = 0; y < a.Height; y++)
            if (!a.GetRow(y).SequenceEqual(b.GetRow(y))) return false;
        return true;
    }

    private static string? FindExisting(string folder, string name, ImmutableArray<byte> data)
    {
        var bytes = ImmutableCollectionsMarshal.AsArray(data)!;
        var size = name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? PngImage.ComparableSize(bytes) : null;
        Span<byte> prefix = stackalloc byte[24];
        Bitmap? original = null;
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            {
                if (!Supported(file.Name) || file.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                    file.Length > MaxBytes) continue;
                bool png = size.HasValue && file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
                if (!png && file.Length != bytes.Length) continue;
                try
                {
                    using var stream = file.OpenRead();
                    if (stream.Length > MaxBytes) continue;
                    // 크기가 다른 PNG는 IHDR까지만 읽고 건너뛴다.
                    if (png)
                    {
                        stream.ReadExactly(prefix);
                        if (!prefix[..8].SequenceEqual(bytes.AsSpan(0, 8)) ||
                            !prefix[16..24].SequenceEqual(bytes.AsSpan(16, 8))) continue;
                        stream.Position = 0;
                    }
                    var candidate = new byte[stream.Length];
                    stream.ReadExactly(candidate);
                    if (bytes.AsSpan().SequenceEqual(candidate)) return file.Name;
                    if (!png || PngImage.ComparableSize(candidate) != size) continue;
                    original ??= Decode(bytes);
                    using var bitmap = Decode(candidate);
                    if (SamePixels(original, bitmap)) return file.Name;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // 읽을 수 없거나 손상된 파일은 재사용하지 않는다.
                }
            }
            return null;
        }
        finally { original?.Dispose(); }
    }

    private static async Task<string> Store(string directory, string folderName, string name, ImmutableArray<byte> data)
    {
        string folder = Path.Combine(directory, folderName);
        if (Path.GetFileName(name) != name || !Supported(name) || name.Contains(':') ||
            (Directory.CreateDirectory(folder).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("이미지를 저장할 폴더와 파일 이름을 확인해 주세요.");
        string Relative(string file) => Uri.EscapeDataString(folderName) + "/" + Uri.EscapeDataString(file);
        // 같은 이름이어도 내용이 다르면 별도 파일로 둔다. 다른 문서가 참조하는 파일은 건드리지 않는다.
        var existing = await Task.Run(() => FindExisting(folder, name, data));
        if (existing != null) return Relative(existing);
        string temp = Path.Combine(folder, $".oonmo-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await stream.WriteAsync(data.AsMemory());
            for (int n = 1; ; n++)
            {
                var candidate = n == 1 ? name : $"{Path.GetFileNameWithoutExtension(name)}-{n}{Path.GetExtension(name)}";
                var path = Path.Combine(folder, candidate);
                try { File.Move(temp, path); return Relative(candidate); }
                catch (IOException) when (File.Exists(path) || Directory.Exists(path)) { }
            }
        }
        finally { File.Delete(temp); }
    }
}
