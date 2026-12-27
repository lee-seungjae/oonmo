using System.Collections.Immutable;
using System.IO.Compression;
using System.Text.Json;

namespace Oonmo;

// 저장용 마크다운은 편집한 줄을 정규화하며 마지막 빈 문단도 생략할 수 있다.
// 복구에는 편집 중인 블록과 서식 구간, 원문 정보를 그대로 사용한다.
public static class RecoveryFormat
{
    private const Mark KnownMarks = Mark.Bold | Mark.Italic | Mark.Strike | Mark.Code | Mark.Superscript | Mark.Subscript |
        Mark.Underline | Mark.Highlight;

    private static bool ValidFence(Paragraph block, string marker, bool hasOriginal)
    {
        if (block.Kind != Kind.Code || block.IndentedCode || marker.Length < 3 ||
            marker[0] is not ('`' or '~') || marker.AsSpan().ContainsAnyExcept(marker[0])) return false;
        // 코드 자체를 편집하면 원문이 사라진다. 다른 문단만 편집했다면 남은 블록 원문을 확인한다.
        if (block.Source == null) return !hasOriginal;
        return hasOriginal || Markdown.Read(block.Source).Blocks is [{ UnclosedFence: var open }] && open == marker;
    }

    // 문서별 이미지 폴더를 도입하기 전의 복구본에는 문서 이름이 없다.
    internal sealed record Picture(string Alt, string Target, string Title, string? Directory, int? Width, int? Data,
        string? DocumentName = null, string? SourceTarget = null, bool Angled = false, string? Reference = null,
        string? HtmlTag = null);
    // KeyStart는 키 밖이면 null, 새 키의 첫 구간이면 true, 같은 키의 서식이 달라지면 false다.
    internal sealed record Run(int Length, Mark Marks, string? Link, Picture? Image,
        string? LinkTitle = null, bool LinkAngled = false, bool AutoLink = false, string? LinkSourceUrl = null,
        bool? KeyStart = null, ReferenceUse? Reference = null, bool ContinueReference = false, string? Label = null,
        MarkTags? Tags = null, bool LinkStart = false);
    internal sealed record Cell(int Column, bool Header, ColumnAlignment Alignment, string? Divider, string? Extra);
    internal sealed record OldParagraph(Kind Kind, string Text, Run[] Runs, string Eol, string? Source,
        bool Done, int Number, string Language, int Depth, ImmutableArray<SourceLine> Lines, Cell? Cell,
        string? UnclosedFence, char NumberDelimiter, int OriginalNumber, int OriginalParentColumn, bool OriginalTightStart);
    internal sealed record OldBody(string NewLine, string Preamble, OldParagraph[] Blocks);
    internal sealed record Paragraph(Kind Kind, string Text, Run[] Runs, string Eol, string? Source, string Language,
        ImmutableArray<SourceLine> Lines, string? UnclosedFence, bool OriginalTightStart,
        ImmutableArray<PathStep> Path, ImmutableArray<string> Margins, string? OriginalPrefix,
        string? Divider, string? Extra, bool IndentedCode = false, string? FootnoteId = null);
    // 이전 복구본은 정의 원문을 편집 블록 사이에 따로 기록했다.
    internal sealed record DefinitionGap(int Before, string Raw, int ItemDepth = 0, bool Placeholder = false);
    internal sealed record Body(string NewLine, string Preamble, Paragraph[] Blocks,
        Picture?[]? SourceImages = null, string? Verbatim = null, DefinitionGap[]? Definitions = null, int[]? SourceOrder = null);

    // 길이가 같은 그림만 비교한다. 파일 앞부분이 같은 경우도 많아 중간과 끝을 먼저 확인하되
    // 원본 바이트가 전부 일치할 때만 같은 그림으로 취급한다.
    private static readonly IEqualityComparer<ImmutableArray<byte>> ImageByteComparer =
        EqualityComparer<ImmutableArray<byte>>.Create(
            (a, b) => a == b || a.Length == b.Length &&
                a[^1] == b[^1] && a[a.Length / 2] == b[b.Length / 2] && a.AsSpan().SequenceEqual(b.AsSpan()),
            data => data.Length);

    public static void Write(ZipArchive archive, Document document)
    {
        // 별도로 읽은 그림을 여러 번 붙여넣어도 같은 배열은 한 번만 검사한다.
        var byReference = new Dictionary<ImmutableArray<byte>, int>();
        var byContent = new Dictionary<ImmutableArray<byte>, int>(ImageByteComparer);
        int SaveBytes(ImmutableArray<byte> bytes)
        {
            if (byReference.TryGetValue(bytes, out int index)) return index;
            if (!byContent.TryGetValue(bytes, out index))
            {
                index = byContent.Count;
                byContent.Add(bytes, index);
                using var entry = archive.CreateEntry($"images/{index}", CompressionLevel.NoCompression).Open();
                entry.Write(bytes.AsSpan());
            }
            byReference.Add(bytes, index);
            return index;
        }

        Picture? SaveImage(DocumentImage? image)
        {
            if (image == null) return null;
            int? data = image.Data.IsEmpty ? null : SaveBytes(image.Data);
            return new(image.Alt, image.Target, image.Title, image.Directory, image.Width, data, image.DocumentName,
                image.SourceTarget, image.Angled, image.Reference, image.HtmlTag);
        }

        var blocks = document.Blocks.Select(b => new Paragraph(b.Leaf, b.Text,
            b.Content.Runs().Select(r =>
            {
                var link = r.Style.Target;
                bool continues = b.Content.ContinuesLink(r.Start);
                return new Run(r.End - r.Start, r.Style.Marks, link?.Url, SaveImage(r.Style.Image),
                    link?.Title, link?.Angled ?? false, link?.AutoLink ?? false, link?.SourceUrl,
                    r.Style.IsKeycap ? r.Start == 0 || !r.Style.SharesKey(b.Content.Styles[r.Start - 1]) : null,
                    continues ? null : link?.Reference, continues && link?.Reference != null,
                    r.Style.Label?.Raw, r.Style.Tags, link != null && !continues);
            }).ToArray(),
            b.Eol, b.Source, b.Language,
            b.Lines, b.UnclosedFence, b.OriginalTightStart, b.Path, b.Margins, b.OriginalPrefix,
            b.Divider, b.Extra, b.IndentedCode, b.Note?.Id)).ToArray();
        var assets = document.IsSource ? document.SourceImages.Select(SaveImage).ToArray() : null;
        using var output = archive.CreateEntry("document.json", CompressionLevel.Fastest).Open();
        var body = new Body(document.NewLine, document.Preamble, blocks, assets, document.Verbatim,
            SourceOrder: document.SourceOrder.IsEmpty ? null : document.SourceOrder.ToArray());
        JsonSerializer.Serialize(output, body, CoreJson.Default.Body);
    }

    private static Body Upgrade(OldBody old)
    {
        var shapes = old.Blocks.Select(b =>
        {
            if (b == null || b.Depth < 0 || (b.Kind == Kind.Cell) != (b.Cell != null))
                throw new InvalidDataException();
            return new ContainerPaths.Legacy(b.Kind, b.Depth, b.Number, b.NumberDelimiter, b.Done, b.Source,
                b.Cell is { } c ? new(c.Column, c.Header, c.Alignment) : null);
        }).ToArray();
        var paths = ContainerPaths.FromLegacy(shapes);
        var reader = new PathReader();
        var blocks = new Paragraph[shapes.Length];
        for (int i = 0; i < blocks.Length; i++)
        {
            var b = old.Blocks[i];
            var path = paths[i];
            reader.Visit(i, path, b.Kind == Kind.Cell);
            if (b.Cell is { } cell)
            {
                int offset = i - reader.Start(0), columns = reader[0].Columns!.Value.Length;
                if (cell.Column != offset % columns || cell.Header != (offset < columns) ||
                    !Enum.IsDefined(cell.Alignment)) throw new InvalidDataException();
            }
            var source = b.Source;
            ImmutableArray<string> margins = [];
            var kind = b.Kind;
            if (shapes[i].IsList || kind == Kind.Quote)
            {
                if (source != null) (source, margins) = Markdown.SplitLegacySource(source, kind);
                kind = Kind.Body;
            }
            blocks[i] = new(kind, b.Text, b.Runs, b.Eol, source, b.Language, b.Lines, b.UnclosedFence,
                b.OriginalTightStart, path, margins, null, b.Cell?.Divider, b.Cell?.Extra);
        }
        return new(old.NewLine, old.Preamble, blocks);
    }

    public static Document Read(ZipArchive archive, int? version = null)
    {
        var images = new Dictionary<int, ImmutableArray<byte>>();
        DocumentImage? LoadImage(Picture? picture)
        {
            if (picture == null) return null;
            if (picture.Width is <= 0 || picture.Data is < 0 ||
                picture.Directory is { } folder && !Path.IsPathFullyQualified(folder)) throw new InvalidDataException();
            ImmutableArray<byte> bytes = [];
            if (picture.Data is { } index && !images.TryGetValue(index, out bytes))
            {
                var entry = archive.GetEntry($"images/{index}") ?? throw new InvalidDataException();
                if (entry.Length is < 1 or > 67108864) throw new InvalidDataException();
                using var input = entry.Open();
                var buffer = new byte[entry.Length];
                input.ReadExactly(buffer);
                bytes = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(buffer);
                images.Add(index, bytes);
            }
            return new(picture.Alt, picture.Target)
            {
                Title = picture.Title, Directory = picture.Directory, DocumentName = picture.DocumentName,
                Width = picture.Width, Data = bytes, SourceTarget = picture.SourceTarget, Angled = picture.Angled,
                Reference = picture.Reference, HtmlTag = picture.HtmlTag
            };
        }

        using var source = archive.GetEntry("document.json")?.Open() ?? throw new InvalidDataException();
        using var json = JsonDocument.Parse(source);
        var root = json.RootElement;
        bool legacy = version == 1 || version == null && root.TryGetProperty("Blocks", out var saved) &&
            saved.ValueKind == JsonValueKind.Array && saved.GetArrayLength() > 0 && saved[0].TryGetProperty("Depth", out _);
        var body = legacy ? Upgrade(root.Deserialize(CoreJson.Default.OldBody) ?? throw new InvalidDataException())
            : root.Deserialize(CoreJson.Default.Body) ?? throw new InvalidDataException();
        if (body.Blocks.Length == 0 || body.NewLine is not ("\n" or "\r" or "\r\n")) throw new InvalidDataException();
        var blocks = ImmutableList.CreateBuilder<Block>();
        foreach (var b in body.Blocks)
        {
            // 문단 간격은 빈 인용 줄과 들여쓰기도 보존한다. 개별 원문 줄의 끝에는 개행 하나만 온다.
            if (b == null || !Enum.IsDefined(b.Kind) || b.Margins.IsDefault || b.Margins.Any(m => m == null) ||
                b.Eol is [not ('\r' or '\n'), ..] || b.Eol.AsSpan().ContainsAnyExcept("\r\n \t>") ||
                b.Lines.IsDefault || b.Lines.Any(line => line.Start < 0 || line.Length < 0 ||
                    line.Start > b.Text.Length - line.Length || line.Eol is not ("" or "\r" or "\n" or "\r\n")))
                throw new InvalidDataException();
            if (b.UnclosedFence is { } fence && !ValidFence(b, fence, body.Verbatim != null))
                throw new InvalidDataException();
            var styles = ImmutableArray.CreateBuilder<Ink>(b.Text.Length);
            foreach (var r in b.Runs)
            {
                if (r == null || r.Length <= 0 || r.Length > b.Text.Length - styles.Count || (r.Marks & ~KnownMarks) != 0 ||
                    (r.Image != null || r.Label != null) && (r.Length != 1 || b.Text[styles.Count] != '\uFFFC'))
                    throw new InvalidDataException();
                var ink = new Ink(r.Marks, Image: LoadImage(r.Image))
                {
                    Tags = r.Tags,
                    Label = r.Label switch
                    {
                        null => null,
                        _ when r.Image != null => throw new InvalidDataException(),
                        { } markup when b.Kind == Kind.Definition && Markdown.IsDefinition(markup) => Markdown.DefinitionLabel(markup),
                        { } markup when MathSyntax.Inline(markup, 0) is { } math && math.Raw == markup => math,
                        { } markup when Footnotes.At(markup, 0) is { } note && note.Raw == markup => note,
                        { } markup when markup.StartsWith("<!--", StringComparison.Ordinal) && markup.Length >= 7 &&
                            markup.IndexOf("-->", 4, StringComparison.Ordinal) == markup.Length - 3 => new(markup),
                        _ => throw new InvalidDataException()
                    },
                    Key = r.KeyStart switch
                    {
                        true => new Keycap(),
                        false when styles.Count > 0 => styles[^1].Key,
                        _ => null
                    },
                    Target = r.ContinueReference
                        ? styles.Count > 0 && styles[^1].Target is { Reference: not null } previous
                            ? previous : throw new InvalidDataException()
                        : r.Link == null ? null : new(r.Link, r.LinkTitle, r.LinkAngled, r.AutoLink, r.LinkSourceUrl)
                            { Reference = r.Reference }
                };
                // LinkStart가 없는 이전 복구본도 서식만 달라진 일반 링크는 하나로 이어 준다.
                if (!r.LinkStart && ink.Target is { AutoLink: false, Reference: null } link &&
                    styles.Count > 0 && styles[^1].Target == link)
                    ink = ink with { Target = styles[^1].Target };
                for (int i = 0; i < r.Length; i++) styles.Add(ink);
            }
            if (styles.Count != b.Text.Length) throw new InvalidDataException();
            // 레이블 도입 전의 복구본에는 정의가 일반 글자로 들어 있다.
            var content = new Rich(b.Text, styles.MoveToImmutable());
            if (b.Kind == Kind.Footnote) content = Footnotes.ExpandFormulas(content);
            if (b.Kind == Kind.Definition && !content.HasObjects && b.Source is { } rawDefinition && Markdown.IsDefinition(rawDefinition))
                content = Markdown.DefinitionLabel(rawDefinition).AsRich();
            if ((b.Kind == Kind.Footnote) != (b.FootnoteId != null) ||
                b.FootnoteId != null && Footnotes.Reference(b.FootnoteId) == null) throw new InvalidDataException();
            blocks.Add(new Block(b.Kind, content, b.Eol, b.Source,
                b.Language)
            {
                Note = b.FootnoteId == null ? null : new(b.FootnoteId),
                Path = b.Path, Lines = b.Lines, UnclosedFence = b.UnclosedFence, IndentedCode = b.IndentedCode,
                OriginalTightStart = b.OriginalTightStart, OriginalPrefix = b.OriginalPrefix,
                Margins = b.Margins, Divider = b.Divider, Extra = b.Extra
            });
        }
        if (body.Definitions is { Length: > 0 } gaps)
        {
            if (body.SourceImages != null) throw new InvalidDataException();
            RestoreDefinitions(blocks, gaps);
        }
        var document = new Document(blocks.ToImmutable(), body.NewLine, body.Preamble);
        if (body.SourceImages is { } pictures)
        {
            if (body.Verbatim != null || body.Preamble != "" || document.Blocks.Any(b =>
                b.Kind != Kind.Body || b.Path.Length != 0 || b.Text.AsSpan().ContainsAny('\r', '\n') ||
                b.Content.Styles.Any(s => s != default)) || document.Blocks[^1].Eol != "" ||
                document.Blocks.SkipLast(1).Any(b => b.Eol is not ("\n" or "\r" or "\r\n")))
                throw new InvalidDataException();
            var assets = pictures.Select(p => LoadImage(p) ?? throw new InvalidDataException()).ToImmutableArray();
            if (assets.DistinctBy(image => image.Target).Count() != assets.Length) throw new InvalidDataException();
            return document with { SourceImages = assets };
        }
        if (body.Definitions is { Length: > 0 }) document = Markdown.RefreshReferences(document);
        if (body.SourceOrder is { } order && (body.Verbatim == null ||
            !order.Order().SequenceEqual(Enumerable.Range(0, document.Blocks.Count))))
            throw new InvalidDataException();
        document = Footnotes.Arrange(document, out var moved, sourceOrder: true);
        if (body.Verbatim is { } raw)
        {
            // 예전 복구본은 최상위 각주만 옮겼다. 빈 인용·항목이 생기면 원문 순서도 다시 맞춘다.
            Document? parsed = null;
            if (body.SourceOrder != null)
                moved = moved.IsEmpty ? [.. body.SourceOrder] : (parsed = Markdown.Read(raw)).SourceOrder;
            if (!moved.IsEmpty && moved.Length != document.Blocks.Count) throw new InvalidDataException();
            document = document with { SourceOrder = moved };
            // 목록과 인용이 끝날 때마다 열린 펜스가 남을 수 있다. 각주를 옮긴 뒤의 순서로 비교한다.
            if (document.Blocks.Any(b => b.UnclosedFence != null) && !document.Blocks.Select(b => b.UnclosedFence)
                .SequenceEqual((parsed ?? Markdown.Read(raw)).Blocks.Select(b => b.UnclosedFence)))
                throw new InvalidDataException();
        }
        return legacy ? Markdown.WithOriginalPrefixes(document) : document with { Verbatim = body.Verbatim };
    }

    private static void RestoreDefinitions(ImmutableList<Block>.Builder blocks, DefinitionGap[] gaps)
    {
        // 뒤에서부터 끼워 넣으면 앞쪽 정의가 가리키는 원래 블록 번호는 변하지 않는다.
        int last = blocks.Count;
        foreach (var gap in gaps.Reverse())
        {
            if (gap == null || gap.Before < 0 || gap.Before > last) throw new InvalidDataException();
            int i = last = gap.Before;
            var definition = Markdown.Read(gap.Raw).Blocks[0];
            if (definition.Leaf != Kind.Definition)
            {
                // 목록 후속 줄의 들여쓰기는 단독으로 읽으면 코드가 될 수 있다.
                definition = Markdown.Read(gap.Raw.TrimStart(' ', '\t')).Blocks[0];
                if (definition.Leaf != Kind.Definition) throw new InvalidDataException();
            }
            if (gap.Placeholder && i < blocks.Count && blocks[i] is { Length: 0, Source: "" })
                blocks.RemoveAt(i);
            else if (gap.ItemDepth > 0 && i < blocks.Count && blocks[i].Path.Length >= gap.ItemDepth)
            {
                var path = blocks[i].Path;
                blocks[i] = blocks[i] with { Path = [.. path[..gap.ItemDepth].Continued(), .. path[gap.ItemDepth..]] };
            }
            if (i > 0 && definition.Quoted && blocks[i - 1].Eol.Contains('>') &&
                blocks[i - 1].Path.Continued().SequenceEqual(definition.Path.Continued()))
                definition = definition with { Path = definition.Path.Continued() };
            blocks.Insert(i, definition);
        }
    }
}
