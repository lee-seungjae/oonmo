using Oonmo;
using static Checks;

internal static class PathBarTests
{
    internal static void Window(MainWindow window, KeyModifiers ctrl, TestDialogs files,
        DesktopApplicationLifetime lifetime)
    {
        string folder = Path.Combine(Path.GetTempPath(), "oonmo-path-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        string first = Path.Combine(folder, "첫째.md");
        string second = Path.Combine(folder, "둘째.md");
        string third = Path.Combine(folder, "sub", "셋째.markdown");
        File.WriteAllText(first, "첫째 내용");
        File.WriteAllText(second, "둘째 내용");
        File.WriteAllText(third, "셋째 내용");
        try
        {
            window.Model.OpenFile(DocumentFile.Local(first));
            WaitForUi(() => window.Model.FileName == "첫째.md" && !window.Model.Busy);
            Eq(window.Input("PathBox").Value, first, "포커스가 없을 때도 주소창에 전체 경로 표시");
            window.Click("PathBox");
            Eq((window.Input("PathBox").Value, window.Input("PathBox").IsFocused), (first, true), "주소창 클릭하면 선택 상태로 편집");
            window.KeyDown(PhysicalKey.Escape);
            window.Surface.Editor.Select(1, 3);
            PumpUi();

            window.KeyDown(PhysicalKey.KeyL, ctrl);
            Eq(window.Input("PathBox").Value, first, "Ctrl+L로 전체 경로가 선택 상태로 열림");
            Eq(window.Input("PathBox").IsFocused, true, "경로 칸에 포커스");
            window.KeyDown(PhysicalKey.KeyC, ctrl);
            WaitForUi(() => window.Clipboard.GetTextAsync().GetAwaiter().GetResult() == first);
            Eq(window.Clipboard.GetTextAsync().GetAwaiter().GetResult(), first, "선택된 경로를 그대로 복사");

            window.KeyDown(PhysicalKey.Escape);
            Eq((window.Input("PathBox").Value, window.Input("PathBox").IsFocused), (first, false), "Esc로 편집을 끝내고 현재 경로 표시");
            Eq((window.Surface.IsFocused, window.Surface.Editor.SelectedText), (true, "째 "),
                "Esc 뒤 편집기 포커스와 선택 유지");

            window.KeyDown(PhysicalKey.KeyD, KeyModifiers.Alt);
            Eq(window.Input("PathBox").Value, first, "Alt+D로도 경로 칸 열림");
            window.Fill("PathBox", "둘째.md");
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy && window.Visible("PathError"));
            Eq((window.Model.FileName, window.Visible("PathBox")), ("첫째.md", true),
                "상대 경로는 받지 않고 현재 문서 유지");
            window.Fill("PathBox", "\"" + second + "\"");
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => window.Model.FileName == "둘째.md" && !window.Model.Busy);
            Eq((window.Surface.Editor.Doc.Text, window.Input("PathBox").Value), ("둘째 내용", second),
                "따옴표 붙은 전체 경로를 고쳐 같은 창에서 열기");

            window.KeyDown(PhysicalKey.KeyL, ctrl);
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => window.Model.FileName == "둘째.md" && !window.Model.Busy);
            Eq((window.Surface.Editor.Doc.Text, window.Input("PathBox").Value), ("둘째 내용", second),
                "현재 파일 경로 그대로 Enter면 다시 읽기");

            window.KeyDown(PhysicalKey.KeyL, ctrl);
            window.Fill("PathBox", Path.Combine(folder, "없는.md"));
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy && window.Visible("PathError"));
            Eq((window.Model.FileName, window.Surface.Editor.Doc.Text, window.Visible("PathBox"),
                window.Input("PathBox").Value),
                ("제목 없음.md", "", true, Path.Combine(folder, "없는.md")),
                "없는 파일이면 보던 문서를 닫고 오류와 시도한 경로를 남김");
            window.KeyDown(PhysicalKey.KeyD, KeyModifiers.Alt);
            Eq((window.Input("PathBox").Value, window.Visible("PathError")),
                (Path.Combine(folder, "없는.md"), true), "오류 상태에서 Alt+D를 다시 눌러도 입력한 경로 유지");
            window.KeyDown(PhysicalKey.Escape);
            Eq((window.Visible("PathBox"), window.Visible("PathError"),
                window.Input("PathBox").Value), (true, true, Path.Combine(folder, "없는.md")),
                "오류 페이지에서 Esc를 눌러도 시도한 경로 유지");
            window.KeyDown(PhysicalKey.KeyD, KeyModifiers.Alt);
            Eq(window.Input("PathBox").Value, Path.Combine(folder, "없는.md"),
                "Esc 뒤 Alt+D로 다시 열어도 시도한 경로 유지");
            window.Click("PathError");
            window.KeyDown(PhysicalKey.KeyD, KeyModifiers.Alt);
            Eq(window.Input("PathBox").Value, Path.Combine(folder, "없는.md"),
                "오류 페이지를 클릭해 포커스가 옮겨가도 Alt+D 동작");
            window.Fill("PathBox", Path.Combine(folder, "sub"));
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy && window.Visible("PathError"));
            Eq((window.Model.FileName, window.Get("PathError").TextContent.Contains("폴더")), ("제목 없음.md", true), "폴더 경로는 열지 않음");
            window.Fill("PathBox", Path.Combine(folder, "그림.png"));
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy && window.Visible("PathError"));
            Eq(window.Get("PathError").TextContent.Contains("찾을 수 없"), true, "없는 파일은 확장자보다 먼저 안내");
            File.WriteAllText(Path.Combine(folder, "메모.txt"), "메모");
            window.Fill("PathBox", Path.Combine(folder, "메모.txt"));
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy && window.Visible("PathError"));
            Eq(window.Get("PathError").TextContent.Contains("마크다운"), true, "마크다운이 아닌 파일은 열지 않음");
            int windows = lifetime.Windows.Count;
            window.KeyDown(PhysicalKey.KeyN, ctrl);
            Eq(lifetime.Windows.Count, windows + 1, "경로 칸이 열려 있어도 Ctrl+N은 새 창");
            lifetime.Windows.Last(w => w != window.Window).Close();
            PumpUi();
            window.Fill("PathBox", second);
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy);
            Eq((window.Model.FileName, window.Input("PathBox").Value, window.Input("PathBox").IsFocused),
                ("둘째.md", second, false), "오류 뒤 경로를 고쳐 다시 열면 문서로 포커스 이동");
            window.Click("PathBox");
            window.Fill("PathBox", Path.Combine(folder, "없는.md"));
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy && window.Visible("PathError"));
            Eq(window.Get("PathError").TextContent.Contains("찾을 수 없"), true,
                "다시 잘못된 경로를 열면 오류 페이지 표시");
            window.Fill("PathBox", second);
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy);

            // 저장하지 않은 변경이 있으면 기존 파일 열기와 같은 확인을 거친다.
            window.Surface.Focus();
            window.TextInput("수정");
            Eq(window.Model.Dirty, true, "수정으로 미저장 상태");
            files.Discard = false;
            window.KeyDown(PhysicalKey.KeyL, ctrl);
            window.Fill("PathBox", first);
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy);
            Eq((window.Model.FileName, window.Model.Dirty, window.Visible("PathBox")), ("둘째.md", true, true),
                "저장 확인에서 취소하면 현재 문서와 경로 칸 유지");
            files.Discard = true;
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => window.Model.FileName == "첫째.md" && !window.Model.Busy);
            Eq(window.Input("PathBox").Value, first, "저장 확인 뒤 다른 파일 열림");

            // 새 문서에서는 빈 칸으로 열려 경로를 입력해 열 수 있다.
            window.Model.Blank();
            window.KeyDown(PhysicalKey.KeyL, ctrl);
            Eq(window.Input("PathBox").Value, "", "새 문서는 빈 경로 칸");
            window.Fill("PathBox", third);
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => window.Model.FileName == "셋째.markdown" && !window.Model.Busy);
            Eq(window.Surface.Editor.Doc.Text, "셋째 내용", "새 문서에서 절대 경로 입력해 열기");

            // 대소문자가 다르게 입력해도 실제 파일시스템 경로의 대소문자로 맞춘다.
            Directory.CreateDirectory(Path.Combine(folder, "CaseDir"));
            string cased = Path.Combine(folder, "CaseDir", "ReadMe.md");
            File.WriteAllText(cased, "대소문자");
            window.Click("PathBox");
            window.Fill("PathBox", Path.Combine(folder, "casedir", "readme.md"));
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy);
            Eq((window.Model.FileName, window.Input("PathBox").Value), ("ReadMe.md", cased),
                "실제 경로 대소문자로 정규화");
            window.Click("PathBox");
            window.Fill("PathBox", Path.Combine(folder, "casedir", "없는.md"));
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy && window.Visible("PathError"));
            Eq(window.Input("PathBox").Value, Path.Combine(folder, "CaseDir", "없는.md"),
                "없는 파일도 있는 구간까지는 실제 대소문자로 정규화");
            window.Fill("PathBox", second);
            window.KeyDown(PhysicalKey.Enter);
            WaitForUi(() => !window.Model.Busy);
            window.Model.Blank();
        }
        finally
        {
            files.Discard = true;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
