using AwAUI.Svg;

namespace Oonmo;

internal sealed partial class MainWindow
{
    private static readonly SvgDocument MinimizeIcon = Icon("M3 13H21");
    private static readonly SvgDocument MaximizeIcon = Icon("M4 4H20V20H4Z");
    private static readonly SvgDocument RestoreIcon = Icon("M3 8H16V21H3Z M8 8V3H21V16H16");
    private static readonly SvgDocument CloseIcon = Icon("M4 4L20 20M4 20L20 4");

    private static Button WindowButton(string region, string label, SvgDocument icon, Action action) => new()
    {
        Id = "window-" + region, Class = "caption-button " + region, AriaLabel = label, TabIndex = -1,
        Attributes = { ["data-window-region"] = region },
        Children = { new AwAUI.UI.Svg(icon) { Width = 14, Height = 14, Style = "pointer-events:none;" } },
        OnPointerDown = e => e.PreventDefault(),
        OnClick = _ => action()
    };

    // 상단에서 경로가 쓸 수 있는 너비를 어림해, 넘치면 앞부분을 줄이고 파일명이 있는 뒷부분을 남긴다.
    private string ShortenPath(string path)
    {
        if (!path.Contains('/') && !path.Contains('\\')) return path;
        double available = Window.ClientSize.Width / UiScale.Current - 610;
        if (available < 80) available = 80;
        static double Width(char c) => c is '/' or '\\' ? 5 : c > '\u1100' ? 14 : 7.2;
        if (path.Sum(Width) <= available) return path;
        double used = Width('…');
        int start = path.Length;
        while (start > 0 && used + Width(path[start - 1]) <= available) used += Width(path[--start]);
        return "…" + path[start..];
    }

    private Node Header()
    {
        // 전체 경로를 보여 주고, 길면 앞부분을 줄여 파일명이 남게 한다. 미저장 표시는 항상 남긴다.
        var document = pathOpen ? PathField()
            : Box("row grow document-name",
                Label("DocumentName", ShortenPath(Model.FilePath ??
                    (pathError is { Page: true } ? pathText : Model.FileName)), "filename ellipsis"));
        if (Model.Dirty)
            document.Children.Add(new Div { Id = "DirtyMark", Class = "dirty-mark", AriaLabel = "저장하지 않은 변경 사항" });

        var modes = Box("row modes", ModeButton(false), ModeButton(true));
        var actions = Box("row actions",
            Tool("SearchButton", "찾기   Ctrl+F  ·  바꾸기   Ctrl+H", () => ShowSearch(false), active: Model.Search.IsOpen),
            Tool("NewButton", "새 문서   Ctrl+N", Model.New),
            Tool("OpenButton", "파일 열기   Ctrl+O", Model.Open),
            Tool("SaveButton", "저장   Ctrl+S", Model.Save));
        var bar = Box("row head",
            Box("row brand", new Image { Source = Logo, Class = "logo", Alt = "" }, Label("AppName", "oonmo")),
            document, modes, actions);

        // 앱 이름과 파일명, 여백은 운영체제가 드래그와 더블클릭을 처리한다.
        bar.Attributes["data-window-region"] = "caption";
        modes.Attributes["data-window-region"] = actions.Attributes["data-window-region"] = "client";
        if (OperatingSystem.IsMacOS())
        {
            // macOS에서는 왼쪽의 기본 창 버튼을 그대로 사용한다.
            bar.Style = FormattableString.Invariant($"padding-left:{Math.Max(12, Window.TitleBarInsets.Left)}px;padding-right:16px;");
        }
        else
        {
            bool maximized = Window.WindowState == WindowState.Maximized;
            bar.Children.Add(Box("row caption-buttons",
                WindowButton("minimize", "최소화", MinimizeIcon, () => Window.Minimize()),
                WindowButton("maximize", maximized ? "이전 크기로 복원" : "최대화",
                    maximized ? RestoreIcon : MaximizeIcon, () => Window.ToggleMaximize()),
                WindowButton("close", "닫기", CloseIcon, () => Window.Close())));
        }
        return bar;
    }

    // X11과 Wayland는 창 장식을 직접 그릴 때 크기 조절 영역도 앱이 지정한다.
    private static void AddResizeBorders(Div root)
    {
        void Border(string edge, string bounds) => root.Children.Add(new Div
        {
            Attributes = { ["data-window-region"] = "resize-" + edge },
            Style = $"position:absolute;z-index:6;cursor:{edge}-resize;{bounds}"
        });
        Border("n", "top:0;left:8px;right:8px;height:4px;");
        Border("s", "bottom:0;left:8px;right:8px;height:4px;");
        Border("w", "left:0;top:8px;bottom:8px;width:4px;");
        Border("e", "right:0;top:8px;bottom:8px;width:4px;");
        Border("nw", "top:0;left:0;width:8px;height:8px;");
        Border("ne", "top:0;right:0;width:8px;height:8px;");
        Border("sw", "bottom:0;left:0;width:8px;height:8px;");
        Border("se", "bottom:0;right:0;width:8px;height:8px;");
    }
}
