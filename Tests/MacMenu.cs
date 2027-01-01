using Oonmo;
using static Checks;

static class MacMenuTests
{
    public static void Model()
    {
        Eq(MainWindow.ScrollBarShown(overlay: false, active: false), true, "항상 표시 설정에서는 스크롤바가 보임");
        Eq(MainWindow.ScrollBarShown(overlay: true, active: false), false, "스크롤할 때만 보기에서는 평소에 숨김");
        Eq(MainWindow.ScrollBarShown(overlay: true, active: true), true, "스크롤 중에는 스크롤바가 보임");
    }

    public static void Window(MainWindow window, Action<string> open)
    {
        open("메뉴 본문");
        var menu = window.BuildMenu();
        Eq(string.Join(",", menu.Items.Select(item => item.Text)), "파일,편집,윈도우", "맥 메뉴바 메뉴 구성");
        NativeMenuItem Item(string menuText, string text) => menu.Items
            .Single(item => item.Text == menuText).Submenu!.Items
            .Single(item => item.Text == text);
        Eq(Item("파일", "새 문서").Gesture, "Meta+N", "새 문서 단축키 표시");
        Eq(Item("파일", "다른 이름으로 저장…").Gesture, "Meta+Shift+S", "다른 이름으로 저장 단축키 표시");
        Eq(Item("편집", "실행 취소").Gesture, null, "실행 취소는 입력칸 단축키를 가로채지 않음");
        Eq(Item("윈도우", "최소화").Gesture, "Meta+M", "최소화 단축키 표시");
        var find = Item("편집", "찾기").Submenu!.Items;
        Eq(string.Join(",", find.Select(item => item.Gesture)), "Meta+F,Meta+Alt+F,Meta+G,Meta+Shift+G",
            "찾기 메뉴 단축키 표시");

        Item("편집", "전체 선택").RaiseClick();
        Eq(window.Model.Editor.SelectedText, "메뉴 본문", "메뉴 전체 선택");
        find[0].RaiseClick();
        Eq(window.Model.Search.IsOpen, true, "메뉴 찾기가 찾기 창을 엶");
        window.Model.Search.Close();

        // 본문 우클릭 메뉴는 선택을 유지하고 위치에 맞는 항목을 붙인다.
        open("첫째 둘째 [링크](https://example.org) 끝");
        var editor = window.Model.Editor;
        editor.Select(3, 5);
        Point At(int position)
        {
            var box = window.Surface.GetTextBounds(position, 1);
            return ToWindow(window.Surface, box.Center);
        }
        window.RightClick(At(3));
        Eq(window.Visible("ContextMenu"), true, "선택 영역 우클릭으로 메뉴 표시");
        Eq(editor.SelectedText, "둘째", "우클릭해도 선택 유지");
        if (Environment.GetEnvironmentVariable("OONMO_MENU_IMAGE") is { } image)
        {
            using var shot = window.Capture();
            PngCodec.Save(shot, image);
        }
        window.Click("ContextBold");
        Eq(Markdown.Write(editor.Doc).Contains("**둘째**"), true, "메뉴 굵게 적용");
        Eq(window.Visible("ContextMenu"), false, "항목을 고르면 메뉴 닫힘");
        window.RightClick(At(6));
        Eq(window.Visible("ContextOpenLink"), true, "링크 위에서는 링크 열기 항목 표시");
        window.KeyDown(PhysicalKey.Escape);
        Eq(window.Visible("ContextMenu"), false, "Esc로 메뉴 닫힘");
    }
}
