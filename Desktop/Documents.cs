namespace Oonmo;

internal sealed record DocumentFile(string Name, Func<Task<Stream>> OpenReadAsync,
    Func<Task<Stream>> OpenWriteAsync, IDisposable? Handle = null, string? LocalPath = null,
    string? ImageDirectory = null) : IDisposable
{
    internal static readonly string[] MarkdownPatterns = ["*.md", "*.markdown"];

    internal static bool IsMarkdown(string path) =>
        MarkdownPatterns.Contains("*" + Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    internal static DocumentFile Local(string path) =>
        new(Path.GetFileName(path), () => Task.FromResult<Stream>(File.OpenRead(path)),
            () => Task.FromResult<Stream>(File.OpenWrite(path)), LocalPath: path);

    public static DocumentFile? From(StorageFile? file) =>
        file == null ? null : new(file.Name, file.OpenReadAsync, file.OpenWriteAsync, LocalPath: string.IsNullOrEmpty(file.Path) ? null : file.Path);
    public string? Directory => ImageDirectory ?? Path.GetDirectoryName(LocalPath);
    public void Dispose() => Handle?.Dispose();
}

internal interface IDocumentDialogs
{
    Task<DocumentFile?> Open();
    Task<DocumentFile?> SaveAs(string name);
    Task<IReadOnlyList<StorageFile>> PickImages(bool multiple);
    Task<bool> ConfirmDiscard();
}

internal sealed class DocumentDialogs(MainWindow owner) : IDocumentDialogs
{
    public async Task<IReadOnlyList<StorageFile>> PickImages(bool multiple)
    {
        using var folder = LastFolder.UseAsCurrentDirectory();
        return await owner.Host.Platform.Files!.OpenFilesAsync(new FilePickerOptions
        {
            Title = multiple ? "이미지 삽입" : "이미지 교체", AllowMultiple = multiple,
            Owner = owner.Host.Window, FileTypes = { FileType("이미지", ImageStore.Patterns) }
        });
    }

    private static FilePickerFileType FileType(string name, string[] patterns)
    {
        var type = new FilePickerFileType(name);
        foreach (var pattern in patterns) type.Patterns.Add(pattern);
        return type;
    }

    private static readonly FilePickerFileType MarkdownFile = FileType("Markdown", DocumentFile.MarkdownPatterns);

    public async Task<DocumentFile?> Open()
    {
        using var folder = LastFolder.UseAsCurrentDirectory();
        return DocumentFile.From((await owner.Host.Platform.Files!.OpenFilesAsync(new FilePickerOptions
        {
            Title = "열기", Owner = owner.Host.Window, FileTypes = { MarkdownFile }, AllowMultiple = false
        })).FirstOrDefault());
    }

    public async Task<DocumentFile?> SaveAs(string name)
    {
        using var folder = LastFolder.UseAsCurrentDirectory();
        return DocumentFile.From(await owner.Host.Platform.Files!.SaveFileAsync(new FilePickerOptions
        {
            Title = "저장", DefaultExtension = "md", SuggestedFileName = name,
            Owner = owner.Host.Window, FileTypes = { MarkdownFile }
        }));
    }

    public Task<bool> ConfirmDiscard() => owner.ConfirmDiscard();
}
