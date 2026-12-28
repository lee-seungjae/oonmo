namespace Oonmo;

public sealed partial class MainWindowViewModel
{
    private DocumentMonitor? monitor;
    private readonly RecoveryStore? recovery;
    private string? recoveryWarning;
    private string? recoveredFrom;
    private string? diskVersion;
    private (string? Path, string? Anchor) opening;
    private string? savingPath;

    internal bool UntitledAndEmpty => file == null && !Dirty && !Editor.CanUndo && !Editor.CanRedo &&
        Editor.Composition == null && Editor.Doc.Text.Length == 0;

    internal bool OwnsPath(string path) =>
        LocalDocument.SamePath(path, file?.LocalPath) || LocalDocument.SamePath(path, opening.Path) ||
        LocalDocument.SamePath(path, savingPath);

    public string FileWarning { get; private set; } = "";
    public bool FileMissing { get; private set; }
    public bool HasFileWarning => FileWarning.Length > 0;

    internal void CheckDisk() => monitor?.Schedule();

    private void RecoveryWarning(string? message)
    {
        recoveryWarning = message;
        Changed(nameof(Message));
    }

    internal Task OfferRecovery(Func<IReadOnlyList<RecoveryItem>, Task<RecoveryItem?>> choose)
    {
        if (recovery == null) return Task.CompletedTask;
        return RunAsync(async () =>
        {
            var items = await recovery.Find();
            if (items.Count == 0 || await choose(items) is not { } item) return;
            var point = await recovery.Open(item);
            var header = point.Header;
            bom = header.Bom;
            recoveredFrom = header.OriginalPath;
            name = header.Name.EndsWith(" (복구본).md", StringComparison.Ordinal)
                ? header.Name : $"{Path.GetFileNameWithoutExtension(header.Name)} (복구본).md";
            // 첫 저장은 반드시 다른 이름으로 저장 대화상자를 거친다.
            saved = null;
            var editor = new Editor(point.Document);
            editor.Select(header.Anchor, header.Caret);
            Editor = editor;
        });
    }

    private void ReportDisk(string? current, bool unavailable = false)
    {
        bool warned = HasFileWarning;
        FileMissing = !unavailable && current == null && diskVersion != null;
        FileWarning = unavailable ? "원본 파일을 확인할 수 없습니다." :
            FileMissing ? "원본 파일이 이동되거나 삭제됐습니다." :
            current != diskVersion ? "다른 곳에서 파일을 변경했습니다." : "";
        if (warned != HasFileWarning) status = "";
        Changed(nameof(FileMissing));
        Changed(nameof(FileWarning));
        Changed(nameof(HasFileWarning));
        Changed(nameof(Message));
    }

    private void SetFile(DocumentFile? target, Document? snapshot, string? version)
    {
        recovery?.Clear();
        recoveredFrom = null;
        monitor?.Dispose();
        if (!ReferenceEquals(file, target)) file?.Dispose();
        file = target;
        name = file?.Name ?? "제목 없음.md";
        saved = snapshot;
        diskVersion = version;
        ReportDisk(version);
        monitor = target?.LocalPath is { } path ? new DocumentMonitor(path, ReportDisk) : null;
    }

    public void New() => Edit(() => windows.New(this));

    public void Open() => Run(async () =>
    {
        if (await Dialogs.Open() is not { } target || windows.Route(target, this)) return;
        await Load(target);
    });

    internal void OpenFile(DocumentFile target, string? anchor = null) => Run(() => Load(target, anchor));

    // Page가 true면 문서 영역 전체를 오류 페이지로 바꾸고, false면 위쪽 띠로만 알린다.
    internal sealed record PathOpenError(string Title, string Detail, bool Page);

    // 경로 칸에서 입력한 파일을 이 창에서 연다. 브라우저처럼 주소가 바뀌면 보던 문서는 닫고,
    // 열기에 실패하면 빈 문서 위에 오류를 보여 준다. done이 false면 칸을 유지한다.
    internal async Task<(bool Done, PathOpenError? Error, string? Path)> OpenPath(string input)
    {
        (bool, PathOpenError?, string?) result = (false, null, null);
        await RunAsync(async () =>
        {
            string text = input.Trim();
            // 탐색기에서 복사한 경로는 따옴표로 감싸져 있을 수 있다.
            if (text.Length >= 2 && text[0] == text[^1] && text[0] is '"' or '\'') text = text[1..^1].Trim();
            if (text.Length == 0) { result = (false, new("파일 경로를 입력하세요.", "열 파일의 경로를 입력하고 Enter를 누르세요.", false), null); return; }
            text = Environment.ExpandEnvironmentVariables(text);
            if (text == "~" || text.StartsWith("~/", StringComparison.Ordinal) ||
                text.StartsWith("~\\", StringComparison.Ordinal))
                text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), text[1..].TrimStart('/', '\\'));
            // 경로 칸은 전체 경로를 보여 주는 자리라 상대 경로는 받지 않는다.
            if (!Path.IsPathFullyQualified(text))
            {
                result = (false, new("전체 경로를 입력하세요.", "상대 경로는 열 수 없습니다. 드라이브나 루트부터 시작하는 전체 경로를 입력하세요.", false), null);
                return;
            }
            string path;
            try { path = ActualCase(Path.GetFullPath(text)); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                result = (false, new("경로 형식이 올바르지 않습니다.", "경로를 확인하고 다시 입력하세요.", false), null);
                return;
            }
            // 다른 창에서 열어 둔 파일은 그 창으로 이동하고 이 창은 그대로 둔다.
            if (windows.Find(path) is { } owner && owner.Model != this)
            {
                windows.Route(DocumentFile.Local(path), this);
                result = (true, null, path);
                return;
            }
            if (!await ConfirmDiscard()) { result = (false, null, path); return; }
            // 주소가 바뀌었으므로 열기 성공 여부와 관계없이 보던 문서는 닫는다.
            SetDocument(null, Markdown.Read(""));
            if (Directory.Exists(path)) { result = (false, new("폴더는 열 수 없습니다.", "파일 경로를 입력하세요.", true), path); return; }
            if (!File.Exists(path)) { result = (false, new("파일을 찾을 수 없습니다.", "경로가 바뀌었거나 파일이 이동·삭제됐을 수 있습니다. 경로를 확인하고 다시 입력하세요.", true), path); return; }
            if (!DocumentFile.IsMarkdown(path))
            {
                result = (false, new("마크다운 파일이 아닙니다.", ".md 또는 .markdown 파일만 열 수 있습니다.", true), path);
                return;
            }
            try
            {
                await Load(DocumentFile.Local(path));
                result = (true, null, path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                InvalidDataException or ArgumentException)
            {
                result = (false, new("파일을 열 수 없습니다.", ex.Message, true), path);
            }
        });
        return result;
    }

    // 대소문자를 가리지 않는 파일시스템에서는 실제 파일·폴더 이름의 대소문자로 맞춘다.
    // 없는 구간부터는 입력한 대로 둔다.
    private static string ActualCase(string path)
    {
        string root = Path.GetPathRoot(path) ?? "";
        string current = root;
        foreach (string segment in path[root.Length..].Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            string name = segment;
            try
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(current))
                {
                    string actual = Path.GetFileName(entry);
                    if (actual.Equals(segment, StringComparison.OrdinalIgnoreCase)) { name = actual; break; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            current = Path.Combine(current, name);
        }
        return current;
    }

    internal void RequestHeading(string anchor)
    {
        // 같은 파일을 읽는 중에 다른 제목을 요청하면 마지막으로 클릭한 제목으로 이동한다.
        if (opening.Path != null) opening.Anchor = anchor;
        else RevealHeading(anchor);
    }

    internal void SetDocument(DocumentFile? target, Document document, bool hasBom = false, string? version = null)
    {
        bom = hasBom;
        SetFile(target, document, version);
        Editor = new Editor(document);
    }

    public void Reload() => Run(async () =>
    {
        if (file != null && await ConfirmDiscard()) await Load(file);
    });

    private async Task Load(DocumentFile target, string? anchor = null)
    {
        try
        {
            opening = (target.LocalPath, anchor);
            string text;
            string? version = null;
            if (target.LocalPath is { } path)
            {
                var bytes = await File.ReadAllBytesAsync(path);
                version = LocalDocument.Version(bytes);
                text = Utf8.GetString(bytes);
            }
            else
            {
                await using var stream = await target.OpenReadAsync();
                using var reader = new StreamReader(stream, Utf8, false);
                text = await reader.ReadToEndAsync();
            }
            bool hasBom = text.StartsWith('\uFEFF');
            var document = ImageStore.Bind(Markdown.ReadFile(hasBom ? text[1..] : text), target);
            // 읽기와 파싱이 끝나기 전까지 현재 문서와 복구본을 유지한다.
            SetDocument(target, document, hasBom, version);
            LastFolder.Remember(target.LocalPath);
            if (opening.Anchor is { } heading) RevealHeading(heading);
        }
        finally
        {
            opening = default;
            if (!ReferenceEquals(target, file)) target.Dispose();
        }
    }

    public void Save() => SaveDocument(false);
    public void SaveCopy() => SaveDocument(true);
    public void Recreate()
    {
        if (FileMissing) SaveDocument(false, recreate: true);
    }

    internal void SaveDocument(bool saveAs, bool recreate = false) => Run(async () =>
    {
        string suggestion = saveAs && HasFileWarning ? $"{Path.GetFileNameWithoutExtension(name)} - 사본.md" : name;
        bool fromDialog = saveAs || file == null;
        var target = fromDialog ? await Dialogs.SaveAs(suggestion) : file;
        if (target == null) return;
        bool same = target.LocalPath is { } path && LocalDocument.SamePath(path, file?.LocalPath);
        try
        {
            string? version = null;
            if (target.LocalPath is { } local)
            {
                if (windows.Find(local) is { } owner && owner.Model != this)
                    throw new IOException("다른 창에서 열어 둔 파일입니다. 다른 이름으로 저장해 주세요.");
                savingPath = local;
                // 같은 파일을 '다른 이름으로 저장'에서 다시 골라도 변경 검사를 건너뛰지 않는다.
                version = await Task.Run(() => LocalDocument.VersionAt(local));
                if (same && version != (recreate ? null : diskVersion))
                    throw new FileConflictException(version);
            }

            if (saveAs)
            {
                int changed = LinkAddress.CountChangedTargets(Editor.LinkAddresses(), file?.Directory, target.Directory);
                if (changed > 0 && !await confirmLinkChanges(changed)) return;
            }
            bool sourceMode = Editor.SourceMode;
            Editor.CommitDefinition();
            var original = Editor.BodyDocument;
            var bound = ImageStore.Bind(original, file?.Directory != null ? file : target);
            var skipped = new List<string>();
            var snapshot = await ImageStore.Prepare(bound, target, skipped.Add);
            if (!sourceMode) snapshot = Markdown.CloseFences(snapshot);
            var data = Utf8.GetBytes((bom ? "\uFEFF" : "") + Markdown.WriteSource(snapshot));
            if (target.LocalPath is { } destination)
                version = await LocalDocument.Save(destination, data, version);
            else
            {
                // 경로를 제공하지 않는 저장소는 공급자가 제공한 스트림으로만 쓸 수 있다.
                await using var stream = await target.OpenWriteAsync();
                await stream.WriteAsync(data);
                if (stream.CanSeek && stream.Length > data.Length) stream.SetLength(data.Length);
                await stream.FlushAsync();
            }
            SetFile(target, snapshot, version);
            if (fromDialog) LastFolder.Remember(target.LocalPath);
            Editor.AcceptSavedDocument(original, snapshot);
            recovery?.Track(Editor, Dirty, name, file?.LocalPath, bom);
            status = skipped.Count switch
            {
                0 => "저장 완료",
                1 => $"저장 완료 · 이미지 1개 복사 생략 ({skipped[0]})",
                _ => $"저장 완료 · 이미지 {skipped.Count}개 복사 생략 ({skipped[0]} 외 {skipped.Count - 1}개)"
            };
            Changed(nameof(FileName));
            Changed(nameof(Dirty));
        }
        catch (FileConflictException ex)
        {
            if (same) ReportDisk(ex.Version);
            status = "파일이 변경되어 저장을 중단했습니다.";
        }
        finally
        {
            savingPath = null;
            if (!ReferenceEquals(target, file)) target.Dispose();
        }
    });
}
