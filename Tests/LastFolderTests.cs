using Oonmo;
using static Checks;

internal static class LastFolderTests
{
    internal static void Model()
    {
        string root = Path.Combine(Path.GetTempPath(), "oonmo-last-folder-" + Guid.NewGuid().ToString("N"));
        string preference = Path.Combine(root, "설정", "last-folder");
        string docs = Path.Combine(root, "문서");
        string nested = Path.Combine(docs, "하위");
        Directory.CreateDirectory(nested);
        string cwd = Environment.CurrentDirectory;
        try
        {
            LastFolder.Configure(preference);
            Eq(LastFolder.StartDirectory(), null, "저장된 폴더가 없으면 시작 폴더 없음");

            LastFolder.Remember(Path.Combine(docs, "회의록.md"));
            Eq(LastFolder.StartDirectory(), docs, "연 파일이 있는 폴더가 시작 폴더");
            Eq(File.ReadAllText(preference), docs, "마지막 폴더를 설정 파일에 저장");

            LastFolder.Configure(preference);
            Eq(LastFolder.StartDirectory(), docs, "다시 읽으면 저장된 폴더 유지");

            LastFolder.Remember(Path.Combine(nested, "메모.md"));
            Eq(LastFolder.StartDirectory(), nested, "다른 파일을 열면 그 폴더로 갱신");

            Directory.Delete(nested);
            Eq(LastFolder.StartDirectory(), docs, "폴더가 사라지면 존재하는 상위 폴더로");

            LastFolder.Remember(null);
            LastFolder.Remember("");
            Eq(LastFolder.StartDirectory(), docs, "경로가 없으면 기억하지 않음");

            // 대화상자를 여는 동안만 작업 폴더가 시작 폴더로 바뀌고 닫으면 돌아온다.
            Environment.CurrentDirectory = root;
            using (LastFolder.UseAsCurrentDirectory())
            {
                Eq(Environment.CurrentDirectory, docs, "대화상자 동안 작업 폴더는 시작 폴더");
                using (LastFolder.UseAsCurrentDirectory())
                    Eq(Environment.CurrentDirectory, docs, "두 번째 대화상자도 시작 폴더");
                Eq(Environment.CurrentDirectory, docs, "하나가 닫혀도 아직 시작 폴더");
            }
            Eq(Environment.CurrentDirectory, root, "대화상자가 닫히면 원래 폴더로 복귀");

            File.WriteAllText(preference, "  \n");
            LastFolder.Configure(preference);
            Eq(LastFolder.StartDirectory(), null, "빈 설정값은 시작 폴더 없음");
            using (LastFolder.UseAsCurrentDirectory())
                Eq(Environment.CurrentDirectory, root, "시작 폴더가 없으면 작업 폴더 그대로");
        }
        finally
        {
            Environment.CurrentDirectory = cwd;
            LastFolder.Configure(null);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
