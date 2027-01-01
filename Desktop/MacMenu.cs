namespace Oonmo;

internal sealed partial class MainWindow
{
    private NativeMenu? macMenu;
    private readonly Dictionary<string, NativeMenuItem> menuItems = [];
    private NativeMenu? windowListMenu;
    private string menuState = "";

    private NativeMenuItem MenuItem(string id, string text, string? gesture, Action click)
    {
        var item = new NativeMenuItem(text, click) { Gesture = gesture };
        menuItems[id] = item;
        return item;
    }

    private static NativeMenu Submenu(params NativeMenuItem[] items)
    {
        var menu = new NativeMenu();
        foreach (var item in items) menu.Items.Add(item);
        return menu;
    }

    private static NativeMenuItem Menu(string text, NativeMenu submenu) =>
        new(text) { Submenu = submenu };

    // 메뉴 단축키는 입력칸에 포커스가 있어도 메뉴가 먼저 받으므로, 편집 명령은 포커스 쪽으로 보낸다.
    private InputElement? FocusedInput =>
        Window.Host?.Root.FocusManager.FocusedElement as InputElement;

    private void MenuCopy(bool cut)
    {
        if (FocusedInput is { } input)
        {
            if (input.SelectedText.Length == 0 || Model.Clipboard is not { } clipboard) return;
            string text = input.SelectedText;
            int start = input.SelectionStart, end = input.SelectionEnd;
            _ = clipboard.SetTextAsync(text);
            if (cut && !input.ReadOnly) input.ReplaceRange(start, end, "");
            return;
        }
        Model.Copy(cut);
    }

    private async void MenuPaste()
    {
        if (FocusedInput is { ReadOnly: false } input)
        {
            if (Model.Clipboard is { } clipboard && await clipboard.GetTextAsync() is { Length: > 0 } text)
                input.ReplaceRange(input.SelectionStart, input.SelectionEnd, text);
            return;
        }
        Model.Paste(false);
    }

    private void MenuSelectAll()
    {
        if (FocusedInput is { } input) input.SelectAll();
        else Model.Editor.Select(0, Surface.Length);
    }

    private void MenuFind(int action)
    {
        var search = Model.Search;
        if (action == 0) ShowSearch(false);
        else if (action == 1) ShowSearch(true);
        else if (search.Query.Length == 0) ShowSearch(false);
        else if (action == 2) search.Next();
        else search.Previous();
    }

    internal NativeMenu BuildMenu()
    {
        menuItems.Clear();
        var file = Submenu(
            MenuItem("New", "새 문서", "Meta+N", Model.New),
            MenuItem("Open", "열기…", "Meta+O", Model.Open),
            NativeMenuItem.Separator(),
            MenuItem("Save", "저장", "Meta+S", Model.Save),
            MenuItem("SaveAs", "다른 이름으로 저장…", "Meta+Shift+S", Model.SaveCopy),
            NativeMenuItem.Separator(),
            MenuItem("Close", "창 닫기", "Meta+W", () => Window.Close()));
        // 실행 취소·다시 실행에 단축키를 붙이면 입력칸의 실행 취소까지 메뉴가 가로챈다. 단축키는 기존 키 처리가 맡는다.
        var find = Submenu(
            MenuItem("Find", "찾기…", "Meta+F", () => MenuFind(0)),
            MenuItem("Replace", "찾기 및 바꾸기…", "Meta+Alt+F", () => MenuFind(1)),
            MenuItem("FindNext", "다음 찾기", "Meta+G", () => MenuFind(2)),
            MenuItem("FindPrevious", "이전 찾기", "Meta+Shift+G", () => MenuFind(3)));
        var edit = Submenu(
            MenuItem("Undo", "실행 취소", null, Model.Undo),
            MenuItem("Redo", "다시 실행", null, Model.Redo),
            NativeMenuItem.Separator(),
            MenuItem("Cut", "잘라내기", "Meta+X", () => MenuCopy(cut: true)),
            MenuItem("Copy", "복사", "Meta+C", () => MenuCopy(cut: false)),
            MenuItem("Paste", "붙여넣기", "Meta+V", MenuPaste),
            MenuItem("SelectAll", "전체 선택", "Meta+A", MenuSelectAll),
            NativeMenuItem.Separator(),
            Menu("찾기", find));
        // 창 목록은 상태가 바뀔 때 최소화·확대/축소와 구분선 뒤에 다시 채운다.
        var window = Submenu(
            MenuItem("Minimize", "최소화", "Meta+M", () => Window.Minimize()),
            MenuItem("Zoom", "확대/축소", null, () => Window.ToggleMaximize()),
            NativeMenuItem.Separator());
        windowListMenu = window;
        return Submenu(Menu("파일", file), Menu("편집", edit), Menu("윈도우", window));
    }

    private void InstallMenu()
    {
        if (!OperatingSystem.IsMacOS()) return;
        macMenu ??= BuildMenu();
        if (!ReferenceEquals(Host.Platform.MenuBar.Menu, macMenu))
            Host.Platform.MenuBar.Menu = macMenu;
        menuState = "";
        UpdateMenu();
    }

    private void UpdateMenu()
    {
        if (macMenu == null || !ReferenceEquals(Host.Platform.MenuBar.Menu, macMenu)) return;
        bool busy = Model.Busy;
        bool selection = Model.Editor.HasSelection || FocusedInput?.SelectedText.Length > 0;
        var windows = documentWindows.All;
        string state = string.Join("|", busy, Model.CanUndo, Model.CanRedo, selection,
            string.Join(",", windows.Select(w => w.Model.FileName + (w == this ? "*" : ""))));
        if (state == menuState) return;
        menuState = state;
        foreach (string id in new[] { "New", "Open", "Save", "SaveAs", "Close", "Paste", "SelectAll",
                     "Find", "Replace", "FindNext", "FindPrevious" })
            menuItems[id].IsEnabled = !busy;
        menuItems["Undo"].IsEnabled = !busy && Model.CanUndo;
        menuItems["Redo"].IsEnabled = !busy && Model.CanRedo;
        menuItems["Cut"].IsEnabled = menuItems["Copy"].IsEnabled = !busy && selection;
        // 창 목록은 최소화·확대/축소와 구분선 뒤에 다시 채운다.
        while (windowListMenu!.Items.Count > 3) windowListMenu.Items.RemoveAt(3);
        foreach (var view in windows)
        {
            var target = view;
            windowListMenu.Items.Add(new NativeMenuItem(view.Model.FileName,
                () => DocumentWindows.Activate(target)) { IsChecked = view == this });
        }
        macMenu.NotifyChanged();
    }
}
