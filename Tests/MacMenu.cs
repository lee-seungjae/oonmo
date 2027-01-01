using Oonmo;
using static Checks;

static class MacMenuTests
{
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
    }
}
