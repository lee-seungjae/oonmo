using Oonmo;
using static Checks;

static class MacTextKeysTests
{
    public static void Model()
    {
        void Is(PhysicalKey key, KeyModifiers modifiers, MacTextKey expected, bool extend = false) =>
            Eq((MacTextKeys.Classify(key, modifiers, out bool actual), actual), (expected, extend),
                $"맥 키 {key} {modifiers}");

        // ⌥는 단어·문단, ⌘는 줄·문서 단위다.
        Is(PhysicalKey.ArrowLeft, KeyModifiers.Alt, MacTextKey.WordLeft);
        Is(PhysicalKey.ArrowRight, KeyModifiers.Alt | KeyModifiers.Shift, MacTextKey.WordRight, extend: true);
        Is(PhysicalKey.ArrowUp, KeyModifiers.Alt, MacTextKey.ParagraphStart);
        Is(PhysicalKey.ArrowDown, KeyModifiers.Alt | KeyModifiers.Shift, MacTextKey.ParagraphEnd, extend: true);
        Is(PhysicalKey.Backspace, KeyModifiers.Alt, MacTextKey.WordDeleteBackward);
        Is(PhysicalKey.Delete, KeyModifiers.Alt, MacTextKey.WordDeleteForward);
        Is(PhysicalKey.ArrowLeft, KeyModifiers.Meta, MacTextKey.LineStart);
        Is(PhysicalKey.ArrowRight, KeyModifiers.Meta | KeyModifiers.Shift, MacTextKey.LineEnd, extend: true);
        Is(PhysicalKey.ArrowUp, KeyModifiers.Meta, MacTextKey.DocumentStart);
        Is(PhysicalKey.ArrowDown, KeyModifiers.Meta | KeyModifiers.Shift, MacTextKey.DocumentEnd, extend: true);
        Is(PhysicalKey.Backspace, KeyModifiers.Meta, MacTextKey.LineDeleteBackward);
        Is(PhysicalKey.Delete, KeyModifiers.Meta, MacTextKey.LineDeleteForward);

        // ⌃ 텍스트 키는 Shift 없이 눌렀을 때만이다.
        Is(PhysicalKey.KeyA, KeyModifiers.Control, MacTextKey.LineStart);
        Is(PhysicalKey.KeyE, KeyModifiers.Control, MacTextKey.LineEnd);
        Is(PhysicalKey.KeyF, KeyModifiers.Control, MacTextKey.CharRight);
        Is(PhysicalKey.KeyB, KeyModifiers.Control, MacTextKey.CharLeft);
        Is(PhysicalKey.KeyN, KeyModifiers.Control, MacTextKey.LineDown);
        Is(PhysicalKey.KeyP, KeyModifiers.Control, MacTextKey.LineUp);
        Is(PhysicalKey.KeyD, KeyModifiers.Control, MacTextKey.CharDeleteForward);
        Is(PhysicalKey.KeyH, KeyModifiers.Control, MacTextKey.CharDeleteBackward);
        Is(PhysicalKey.KeyK, KeyModifiers.Control, MacTextKey.KillLineEnd);
        Is(PhysicalKey.KeyA, KeyModifiers.Control | KeyModifiers.Shift, MacTextKey.None, extend: true);

        // 명령 단축키와 수정 키 조합은 본문 이동으로 가로채지 않는다.
        Is(PhysicalKey.KeyB, KeyModifiers.Meta, MacTextKey.None);
        Is(PhysicalKey.KeyZ, KeyModifiers.Control, MacTextKey.None);
        Is(PhysicalKey.ArrowLeft, KeyModifiers.Meta | KeyModifiers.Alt, MacTextKey.None);
        Is(PhysicalKey.ArrowLeft, KeyModifiers.Control, MacTextKey.None);
        Is(PhysicalKey.ArrowLeft, KeyModifiers.None, MacTextKey.None);
        Is(PhysicalKey.Backspace, KeyModifiers.None, MacTextKey.None);
    }

    // 실행 경로는 운영체제와 무관하게 직접 불러 확인한다. 맥에서만 키가 이쪽으로 들어온다.
    public static void Window(MainWindow window, Action<string> open)
    {
        var surface = window.Surface;
        open("첫째 둘째 셋째\n\n다음 문단");
        var editor = surface.Editor;
        editor.Move(8);
        surface.RunMacTextKey(MacTextKey.WordLeft, extend: false);
        Eq(editor.Caret, 6, "⌥+←는 단어 처음으로 이동");
        surface.RunMacTextKey(MacTextKey.LineStart, extend: false);
        Eq(editor.Caret, 0, "⌘+←와 ⌃A는 줄 처음으로 이동");
        surface.RunMacTextKey(MacTextKey.LineEnd, extend: true);
        Eq(editor.SelectedText, "첫째 둘째 셋째", "⇧⌘+→는 줄 끝까지 선택");
        surface.RunMacTextKey(MacTextKey.CharLeft, extend: false);
        Eq(editor.Caret, 0, "⌃B는 선택을 왼쪽 끝으로 접음");
        surface.RunMacTextKey(MacTextKey.CharRight, extend: false);
        Eq(editor.Caret, 1, "⌃F는 한 글자 오른쪽으로 이동");
        surface.RunMacTextKey(MacTextKey.DocumentEnd, extend: false);
        Eq(editor.Caret, editor.Doc.Text.Length, "⌘+↓는 문서 끝으로 이동");
        surface.RunMacTextKey(MacTextKey.ParagraphStart, extend: false);
        Eq(editor.Caret, editor.Doc.Start(1), "⌥+↑는 문단 처음으로 이동");
        surface.RunMacTextKey(MacTextKey.DocumentStart, extend: false);
        Eq(editor.Caret, 0, "⌘+↑는 문서 처음으로 이동");

        editor.Move(5);
        surface.RunMacTextKey(MacTextKey.LineDeleteBackward, extend: false);
        Eq(editor.Doc.Text, " 셋째\n다음 문단", "⌘+⌫는 줄 처음까지 삭제");
        editor.Undo();
        Eq(editor.Doc.Text, "첫째 둘째 셋째\n다음 문단", "줄 삭제는 한 번에 복구");
        editor.Move(3);
        surface.RunMacTextKey(MacTextKey.LineDeleteForward, extend: false);
        Eq(editor.Doc.Text, "첫째 \n다음 문단", "⌘+⌦는 줄 끝까지 삭제");
        editor.Undo();
        editor.Move(8);
        surface.RunMacTextKey(MacTextKey.KillLineEnd, extend: false);
        Eq(editor.Doc.Text, "첫째 둘째 셋째다음 문단", "줄 끝에서 ⌃K는 줄바꿈까지 삭제");
        editor.Undo();
        editor.Select(0, 2);
        surface.RunMacTextKey(MacTextKey.LineDeleteBackward, extend: false);
        Eq(editor.Doc.Text, " 둘째 셋째\n다음 문단", "선택이 있으면 선택 범위만 삭제");
    }
}
