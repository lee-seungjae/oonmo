using Oonmo;
using static Checks;

static class Notifications
{
    public static void Model()
    {
        var editor = new Editor(Markdown.Read(""));
        var changes = new List<(string Text, Kind Kind, int Anchor, int Caret, bool Undo, bool Redo, bool Composing)>();
        editor.Changed += () => changes.Add((editor.Doc.Text, editor.Current.Kind, editor.Anchor,
            editor.Caret, editor.CanUndo, editor.CanRedo, editor.Composition != null));

        editor.Undo();
        editor.Move(0);
        editor.Delete(true);
        editor.CancelComposition();
        editor.SetKind(Kind.Body);
        Eq(changes.Count, 0, "no edits to publish");
        Eq(editor.CanUndo, false, "reapplying the current paragraph kind is not an edit");

        editor.Insert("# ");
        Eq(changes.Single(), ("", Kind.H1, 0, 0, true, false, false), "only the converted heading is visible");
        changes.Clear();
        editor.Insert("한글");
        editor.Delete(true);
        Eq(changes.Count, 2, "backspace does not publish its temporary selection");
        Eq(changes[^1], ("한", Kind.H1, 1, 1, true, false, false), "final deletion");

        editor.Select(1, 0);
        changes.Clear();
        editor.Compose("ㅎ", 1, 1);
        editor.Compose("하", 1, 1);
        editor.FinishComposition();
        Eq(changes.Count, 3, "one change per preedit and commit");
        Eq(changes[0], ("ㅎ", Kind.H1, 1, 1, true, false, true), "selection replaced with preedit");
        Eq(changes[1], ("하", Kind.H1, 1, 1, true, false, true), "no cancelled text between updates");
        Eq(changes[2], ("하", Kind.H1, 1, 1, true, false, false), "commit clears preedit before notifying");
        editor.Undo();
        Eq(changes[^1], ("한", Kind.H1, 1, 0, true, true, false), "undo restores original selection");
        editor.Compose("ㄱ", 1, 1);
        editor.CancelComposition();
        Eq(changes[^1], ("", Kind.H1, 0, 0, true, false, false), "cancel leaves the selection deleted");
    }

    internal static void StatusBar(MainWindow window, Action<string> open,
        Action<PhysicalKey, KeyModifiers> key, KeyModifiers ctrl)
    {
        var model = window.Model;
        string Status() => window.Get("StatusLabel").TextContent;
        string modifier = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl";
        string enter = $"{modifier}+Enter";
        string code = $"{enter}로 코드 블록 아래에 새 문단 만들기";
        string table = $"{enter}로 표 아래에서 이어 쓰기";
        string details = $"{enter}로 접기 영역 아래에 새 문단 만들기";
        void Continue(string expected)
        {
            Eq(Status(), expected, "현재 블록을 벗어나는 단축키 안내");
            key(PhysicalKey.Enter, ctrl);
            window.TextInput("이어서");
            var block = model.Editor.Current;
            Eq((block.Kind, block.Path.IsEmpty, block.Text, Status()), (Kind.Body, true, "이어서", ""),
                "안내한 위치에 일반 본문을 입력하면 단축키 안내 해제");
        }

        model.Blank();
        Eq(Status(), "", "새 문서의 상태 표시줄 왼쪽은 비움");
        window.TextInput("편집");
        Eq(Status(), "", "편집해도 변경 상태 문구 없음");
        const string source = "[문서](https://example.org)\n\n```cs\nint n = 1;\n```";
        open(source);
        Eq(Status(), "", "저장된 문서의 일반 문단에 안내 없음");
        model.Editor.Move(model.Editor.Doc.Text.Length);
        Eq(Status(), code, "문서 끝의 코드 블록으로 이동");
        model.SetSourceMode(true);
        Eq((Status(), model.Editor.Doc.Text), ("", source), "소스 모드와 원문에 안내 없음");
        model.SetSourceMode(false);
        Eq(Status(), code, "본문 모드로 돌아오면 코드 블록 안내 복원");
        var link = ToWindow(window.Surface, window.Surface.GetTextBounds(0, 1).Center);
        window.MouseMove(link);
        Eq(Status(), $"{modifier}+클릭으로 열기   https://example.org", "단축키보다 링크 주소 우선");
        window.MouseMove(window.Surface.Bounds.Center);
        Eq(Status(), code, "링크를 벗어나면 단축키 안내 복원");
        model.Save();
        WaitForUi(() => !model.Busy);
        window.MouseMove(link);
        Eq(Status(), "저장 완료", "링크 주소보다 저장 결과 우선");
        window.MouseMove(window.Surface.Bounds.Center);
        model.OpenLink("#없는-제목");
        window.MouseMove(link);
        Eq(Status().Contains("제목을 찾을 수 없"), true, "링크 주소보다 오류 우선");
        window.MouseMove(window.Surface.Bounds.Center);
        key(PhysicalKey.ArrowLeft, KeyModifiers.None);
        Continue(code);

        open("| 열 |\n| --- |\n| 값 |");
        Continue(table);
        open("<details>\n<summary>제목</summary>\n\n내용\n\n</details>");
        Eq(Status(), details, "접기 제목에서 영역 밖으로 나가는 안내");
        model.Editor.Select(0, 1);
        Eq(Status(), "", "선택 중에는 접기 영역을 나갈 수 없음");
        model.Editor.Move(model.Editor.Doc.Text.Length);
        Continue(details);
        open("<details>\n<summary>제목</summary>\n\n```\nx\n```\n\n</details>");
        model.Editor.Move(model.Editor.Doc.Text.Length);
        Eq(Status(), code, "접기 안에서는 코드 블록을 먼저 나감");
        key(PhysicalKey.Enter, ctrl);
        Eq(Status(), details, "코드 블록을 나와도 접기 영역 안에 있으면 안내 전환");
    }

    // 입력 처리기와 뷰 모델 명령을 거치지 않고 편집기를 직접 변경한다.
    // 모델의 변경만으로 바인딩과 본문 레이아웃이 모두 갱신되어야 한다.
    public static void Window(MainWindow window, ITextInputClient ime)
    {
        var model = window.Model;
        var previous = model.Editor;
        model.Blank();
        var editor = model.Editor;
        int changes = 0;
        void CountChange() => changes++;
        model.EditorChanged += CountChange;
        previous.Insert("old");
        Eq(changes, 0, "previous editor detached");

        editor.Toggle(Mark.Bold);
        Eq(window.Get("BoldButton").HasClass("linked"), true, "pending format binding");
        Eq(window.Visible("DirtyMark"), false, "서식만 켜면 미저장 표시 없음");
        editor.Insert("한글");
        Eq((window.Visible("DirtyMark"), window.Window.Title), (true, "제목 없음.md  • — oonmo"), "편집 후 상단과 창 제목의 미저장 표시");
        Eq(window.Get("CharacterCount").TextContent, "2자", "model edit refreshes count");
        Eq(!window.Get("UndoButton").IsDisabled, true, "history binding");
        editor.Undo();
        Eq(!window.Get("UndoButton").IsDisabled, false, "last undo sees an empty undo stack");
        Eq(!window.Get("RedoButton").IsDisabled, true, "redo is already available");
        Eq((window.Visible("DirtyMark"), window.Window.Title), (false, "제목 없음.md — oonmo"), "실행 취소로 미저장 표시 해제");
        editor.Redo();
        Eq(!window.Get("RedoButton").IsDisabled, false, "last redo sees an empty redo stack");
        editor.Select(0, 1);
        Eq(window.Get("CharacterCount").TextContent, "1자 선택", "selection binding");
        editor.SetKind(Kind.H2);
        Eq(window.Get("ParagraphLabel").TextContent, "제목 2", "paragraph style binding");
        editor.Move(2);
        editor.Insert(string.Concat(Enumerable.Repeat("\n한글", 40)));
        Eq(window.Surface.ScrollMaximum > 0, true, "edit recomputes layout before next paint");
        Eq(window.Surface.ScrollOffset > 0, true, "caret revealed after direct edit");
        editor.Undo();
        Eq(window.Surface.ScrollMaximum, 0d, "undo shrinks the scroll extent");
        Eq(changes, 9, "one surface update per edit");
        model.EditorChanged -= CountChange;

        int before = window.Ime.StateChangedCount;
        editor.Compose("ㅎ", 1, 1);
        editor.Compose("한", 1, 1);
        Eq(window.Get("CharacterCount").TextContent, "3자", "preedit updates visible count");
        Eq(editor.CommittedInput.Text, "한글", "preedit does not change committed IME text");
        Eq(ime.GetText(new(0, ime.Length)), "한글한", "입력기에는 조합 중인 글자도 포함");
        Eq(window.Ime.StateChangedCount > before, true, "조합 중 캐럿 위치 알림");
        int composing = window.Ime.StateChangedCount;
        editor.FinishComposition();
        PumpUi();
        Eq((editor.CommittedInput.Text, window.Ime.StateChangedCount - composing), ("한글한", 1), "model commit notifies IME once");
    }
}
