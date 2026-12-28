namespace Oonmo;

// 파일 대화상자가 시작할 폴더. 마지막으로 연 파일이 있는 폴더를 설정에 저장해
// 다시 실행해도 유지한다. AwAUI 파일 대화상자에는 시작 폴더를 지정하는 방법이 없어서,
// 대화상자를 여는 동안만 작업 폴더를 이 폴더로 바꿨다가 닫으면 되돌린다.
internal static class LastFolder
{
    private static string? preference;
    private static string? current;
    private static readonly object gate = new();
    private static string? restoreTo;
    private static int dialogs;

    internal static string? UserPreferencePath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        return string.IsNullOrEmpty(root) ? null : Path.Combine(root, "Oonmo", "last-folder");
    }

    // 저장 위치를 정하고 이전 폴더를 읽는다. 위치가 없으면 저장하지 않는다.
    internal static void Configure(string? path)
    {
        preference = path;
        current = null;
        if (path == null) return;
        try
        {
            string saved = File.ReadAllText(path).Trim();
            if (saved.Length > 0) current = saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // 파일을 열었거나 다른 이름으로 저장했을 때 그 파일이 있는 폴더를 기억한다.
    internal static void Remember(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return;
        string? folder = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(folder) || folder == current) return;
        current = folder;
        if (preference == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preference)!);
            File.WriteAllText(preference, folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"마지막 폴더를 저장할 수 없습니다. {e.Message}");
        }
    }

    // 저장된 폴더가 사라졌으면 존재하는 상위 폴더까지 올라간다. 없으면 null이다.
    internal static string? StartDirectory()
    {
        for (string? folder = current; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            try
            {
                if (Directory.Exists(folder)) return folder;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }

    // 대화상자를 여는 동안 작업 폴더를 시작 폴더로 맞춘다. 여러 창에서 동시에 열어도
    // 마지막 대화상자가 닫힐 때 원래 폴더로 돌아간다.
    internal static IDisposable UseAsCurrentDirectory()
    {
        string? start = StartDirectory();
        if (start == null) return Noop.Instance;
        lock (gate)
        {
            if (dialogs == 0) restoreTo = Environment.CurrentDirectory;
            dialogs++;
            Program.TrySetCurrentDirectory(start);
        }
        return new Scope();
    }

    private sealed class Scope : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                if (--dialogs == 0 && restoreTo != null)
                {
                    Program.TrySetCurrentDirectory(restoreTo);
                    restoreTo = null;
                }
            }
        }
    }

    private sealed class Noop : IDisposable
    {
        internal static readonly Noop Instance = new();
        public void Dispose() { }
    }
}
