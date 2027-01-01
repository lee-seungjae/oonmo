namespace Oonmo;

internal abstract partial class WindowView : Component
{
    private static readonly Bitmap AppIcon = LoadIcon();
    protected static readonly ImageSource Logo = ImageSource.FromBitmap(AppIcon);

    private static Bitmap LoadIcon()
    {
        using var stream = typeof(WindowView).Assembly.GetManifestResourceStream("Oonmo.ico")!;
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return AwAUI.Imaging.IcoCodec.Decode(data);
    }

    internal Window Window { get; }
    internal UIHost Host => Window.Host!;
    private readonly Dictionary<string, Ref<Element>> references = [];
    protected Ref<Element> RefFor(string name)
    {
        if (!references.TryGetValue(name, out var reference)) references[name] = reference = new();
        return reference;
    }
    protected Element? Find(string id) => references.GetValueOrDefault(id)?.Current;
    protected InputElement? Field(string id) => Find(id) as InputElement;
    protected bool Composing => Root?.Input.TextInputTarget?.CompositionText is { Length: > 0 };

    // 배율 100% 기준의 최소 크기. 실제 최소 크기는 배율에 비례한다.
    private readonly int baseMinWidth, baseMinHeight;

    protected WindowView(string title, int width, int height, int minWidth, int minHeight, bool main = false)
    {
        baseMinWidth = minWidth;
        baseMinHeight = minHeight;
        // 저장된 배율로 시작해도 처음부터 같은 논리 크기로 열린다.
        double scale = UiScale.Current;
        Window = new(new WindowOptions
        {
            Title = title, Icon = AppIcon,
            Size = new((float)(width * scale), (float)(height * scale)),
            MinWidth = minWidth * scale, MinHeight = minHeight * scale,
            ShowInTaskbar = main, StartupLocation = main ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        }) { Content = this };
        // 다른 화면으로 옮기면 작업 영역 제한이 달라질 수 있어 최소 크기를 다시 맞춘다.
        Window.PositionChanged += _ =>
        {
            if (scaleSubscribed) ApplyScale(UiScale.Current);
        };
        // 최대화·최소화 중에는 크기를 바꾸지 않으므로 일반 창으로 돌아올 때 맞춘다.
        Window.StateChanged += _ =>
        {
            if (scaleSubscribed && Window.WindowState == WindowState.Normal) ApplyScale(UiScale.Current);
        };
        Window.Styles.Add(Styles);
        Window.Opened += _ =>
        {
            ApplyScale(UiScale.Current);
            if (!scaleSubscribed)
            {
                scaleSubscribed = true;
                UiScale.Changed += ApplyScale;
                Host.Root.Input.PreviewKeyDown += ZoomKey;
            }
            Opened();
        };
        Window.Closed += _ =>
        {
            if (scaleSubscribed)
            {
                scaleSubscribed = false;
                UiScale.Changed -= ApplyScale;
                if (Window.Host is { } host) host.Root.Input.PreviewKeyDown -= ZoomKey;
            }
            Closed();
        };
    }

    private bool scaleSubscribed;
    private bool applyingScale;
    private double appliedScale;
    private bool scaleAppliedOnce;

    // 대화상자 안에서도 같은 단축키로 배율을 바꾼다.
    private void ZoomKey(KeyEvent e)
    {
        if (UiScale.TryKey(e)) Handled(e);
    }

    // 문서 창과 대화상자 모두 같은 화면 배율을 쓴다. 최소 크기도 배율에 비례시켜
    // 확대해도 상단 버튼이 잘리지 않게 하고, 창이 새 최소 크기보다 작으면 함께 키운다.
    // 배율을 줄이면 최소 크기만 돌아오고 창 크기는 강제로 줄이지 않는다.
    private void ApplyScale(double scale)
    {
        if (applyingScale) return;
        applyingScale = true;
        try
        {
            bool first = !scaleAppliedOnce;
            scaleAppliedOnce = true;
            bool scaleChanged = scale != appliedScale;
            bool changed = scaleChanged;
            appliedScale = scale;
            // 최소 크기를 올리면 플랫폼이 창을 바로 키울 수 있어 원래 크기를 먼저 읽어 둔다.
            var originalSize = Window.ClientSize;
            if (Window.Host is { } host && host.ContentScale != scale)
            {
                host.ContentScale = scale;
                changed = true;
            }
            var area = DocumentWindowLayout.WorkArea(Window);
            // 최소 크기가 작업 영역보다 크면 작업 영역까지로 제한한다. 그 이상은 화면에 들어가지 않는다.
            float minWidth = (float)(baseMinWidth * scale), minHeight = (float)(baseMinHeight * scale);
            if (area is { } work)
            {
                minWidth = Math.Min(minWidth, work.Width);
                minHeight = Math.Min(minHeight, work.Height);
            }
            if (Window.MinWidth != minWidth) { Window.MinWidth = minWidth; changed = true; }
            if (Window.MinHeight != minHeight) { Window.MinHeight = minHeight; changed = true; }
            if (Window.WindowState == WindowState.Normal)
            {
                var grown = new Size(Math.Max(originalSize.Width, minWidth),
                    Math.Max(originalSize.Height, minHeight));
                // 처음 열 때만 작업 영역보다 큰 초기 크기를 줄인다. 이후에는 사용자가 정한 크기를 건드리지 않는다.
                if (first && area is { } bounds)
                    grown = new(Math.Min(grown.Width, bounds.Width), Math.Min(grown.Height, bounds.Height));
                if (grown != Window.ClientSize) Window.Resize(grown);
                if (grown != originalSize) changed = true;
                // 창을 키웠거나 배율이 바뀌었을 때만 작업 영역 안으로 끌어온다.
                // 창을 옮기는 중에는 위치를 건드리지 않는다.
                if (area is { } limits && (grown != originalSize || scaleChanged || first))
                {
                    var position = Window.Position;
                    var clamped = new Point(
                        Math.Clamp(position.X, limits.Left, Math.Max(limits.Left, limits.Right - grown.Width)),
                        Math.Clamp(position.Y, limits.Top, Math.Max(limits.Top, limits.Bottom - grown.Height)));
                    if (clamped != position) Window.Position = clamped;
                }
            }
            if (changed) Refresh();
        }
        finally { applyingScale = false; }
    }

    protected override void OnMount()
    {
        // 파일·그림 작업의 await 이후에도 같은 창을 만든 UI 스레드에서 후속 처리를 한다.
        if (SynchronizationContext.Current is not UiContext)
            SynchronizationContext.SetSynchronizationContext(new UiContext(Root!.Host!.Dispatcher!));
    }
    protected virtual void Opened() { }
    protected virtual void Closed() { }
    protected void Refresh()
    {
        if (IsMounted) Invalidate();
    }
    protected void FocusAfterLayout(string id, bool select = false)
    {
        Root!.RequestAfterLayout(() =>
        {
            var element = Find(id);
            element?.Focus();
            if (select && element is InputElement input) input.SelectAll();
        });
    }
    protected static void Handled(Event e)
    {
        e.PreventDefault();
        e.StopPropagation();
    }
    protected static Div Box(string css, params Node[] children) =>
        new() { Class = css, Children = new NodeList(children) };
    protected static Div Label(string id, string value, string css = "") =>
        new() { Id = id, Class = css, Children = { value } };
    protected Button ActionButton(string id, string label, Action action, bool enabled = true,
        string css = "", bool picked = false) => new(label)
    {
        Id = id, Ref = RefFor(id), Class = css + (picked ? " linked" : ""),
        Disabled = !enabled, OnClick = _ => { if (enabled) action(); }
    };
    protected Input Edit(string id, string value, string placeholder, Action<string> change, bool multiline = false)
    {
        Input input = multiline ? new TextArea() : new Input();
        input.Id = id;
        input.Ref = RefFor(id);
        input.AriaLabel = placeholder;
        input.Placeholder = placeholder;
        input.Value = value;
        input.OnInput = e => change(e.Value);
        return input;
    }

    private static readonly AwAUI.Css.StyleSheet Styles = AwAUI.Css.StyleSheet.Parse("""
        .root { width:100%;height:100%;display:flex;flex-direction:column;font:14px "Segoe UI","Noto Sans","Noto Sans KR","Malgun Gothic","Apple SD Gothic Neo","Noto Sans CJK KR",sans-serif;color:#243738;background:#fffffd; }
        .row { display:flex;align-items:center;flex-direction:row;gap:8px; }
        .column { display:flex;flex-direction:column;gap:10px; }
        .dialog { padding:22px;gap:14px;background:#fafcfb; }
        .paste-scroll { overflow-y:auto; }
        .paste-preview { gap:0;background:white;border:1px solid #cfdedb;border-radius:6px;overflow:hidden; }
        .paste-row { height:34px;align-items:stretch;flex-shrink:0;gap:0;border-top:1px solid #dee6e5; }
        .paste-head { background:#edf4f2;font-weight:bold;text-align:center;border-top:0; }
        .paste-value { padding:7px 10px;border-left:1px solid #dee6e5; }
        .paste-value:first-child { border-left:0; }
        button.aw-checkbox { background:transparent;padding:0; }
        button.aw-checkbox:hover { color:#127669; }
        .grow { flex:1 1 0;min-width:0;min-height:0; }
        .ellipsis { white-space:nowrap;overflow:hidden;text-overflow:ellipsis; }
        .small { font-size:12px;color:#536665; }
        .title { font-size:17px;font-weight:bold; }
        .error { color:#ac3d34;font-size:13px; }
        button { display:flex;align-items:center;justify-content:center;cursor:pointer;white-space:nowrap;
            background:#eff4f2;color:#344949;border:0;border-radius:6px;height:32px;padding:0 10px;font:inherit; }
        button:hover { background:#dfece7; }
        button:focus-visible { outline:2px solid #459488; }
        button.primary { background:#127669;color:white;font-weight:bold; }
        button.primary:hover { background:#0f6559; }
        button.linked { color:#0c7161;background:#d5eee5; }
        button:disabled { opacity:0.38;cursor:default; }
        input,textarea { color:#202d31;background:white;font:inherit;border:1px solid #c9d8d4;border-radius:5px;padding:5px 8px;min-width:0; }
        input:placeholder-shown,textarea:placeholder-shown { color:#94a6a2; }
        input { height:32px; }
        input:focus,textarea:focus { border-color:#127669; }
        .modes { background:#f1f5f4;border:1px solid #dce6e3;border-radius:8px;padding:2px;gap:2px; }
        button.mode { background:transparent;color:#536665;font-size:13px;height:28px;padding:0 11px; }
        button.mode:hover { background:#e4efea; }
        button.mode.linked { background:white;color:#0c7161;font-weight:bold;border:1px solid #c9ded9; }
        .head { height:52px;padding:0 0 0 18px;gap:12px;border-bottom:1px solid #dee6e5; }
        .brand { gap:6px;margin-right:9px;flex-shrink:0;font-size:20px;font-weight:bold; }
        .logo { width:32px;height:32px; }
        .document-name { gap:8px; }
        .path-box { flex:1 1 0;min-width:0; }
        .path-error-bar { background:#fdecea;color:#ac3d34;font-size:13px;padding:8px 16px;border-bottom:1px solid #f0d2ce; }
        .path-error-page { width:100%;height:100%;display:flex;align-items:center;justify-content:center;background:#fffffd; }
        .path-error-card { display:flex;flex-direction:column;align-items:flex-start;gap:14px;width:560px;max-width:88%;padding:40px 44px; }
        .path-error-icon { width:52px;height:52px;border-radius:26px;background:#fdecea;color:#ac3d34;font-size:30px;font-weight:bold;display:flex;align-items:center;justify-content:center; }
        .path-error-title { font-size:26px;font-weight:bold;color:#243738; }
        .path-error-detail { font-size:15px;line-height:1.6;color:#536665; }
        .path-error-path { font-family:Consolas,"Malgun Gothic",monospace;font-size:13px;color:#344949;background:#f1f5f4;border:1px solid #dce6e3;border-radius:8px;padding:10px 14px;word-break:break-all; }
        .path-error-hint { font-size:13px;color:#7a8a88; }
        .filename { color:#3f5251;min-width:0;flex:0 1 auto; }
        .dirty-mark { width:6px;height:6px;border-radius:3px;background:#10786a;flex-shrink:0; }
        .actions { gap:6px;flex-shrink:0; }
        .actions button.tool { width:36px;flex:0 0 36px; }
        button.save { gap:5px;min-width:78px; }
        .caption-buttons { gap:0;flex-shrink:0; }
        button.caption-button { width:46px;height:51px;padding:0;flex-shrink:0;border-radius:0;cursor:default;background:transparent;color:#1d2a2a; }
        button.caption-button:hover { background:#e9edec; }
        button.caption-button:active { background:#dce2e1; }
        button.close:hover { background:#c42b1c;color:white; }
        button.close:active { background:#ad2419;color:white; }
        @media (max-width:799px) {
            .head { padding-left:12px;gap:8px; }
            .brand { gap:4px;margin-right:4px;font-size:17px; }
            .logo { width:28px;height:28px; }
            .filename { font-size:13px; }
            .document-name { gap:6px;margin-right:6px; }
            .actions { gap:2px; }
            button.mode { padding:0 7px; }
            .actions button.tool { width:31px;flex-basis:31px; }
            button.save { gap:3px;min-width:64px;padding:0 7px;font-size:13px; }
            button.caption-button { width:43px; }
        }
        .toolbar { height:50px;justify-content:center;gap:0;background:#f9fbfa;border-bottom:1px solid #e1e7e5; }
        .tool { background:transparent;padding:0;flex:0 1 38px;min-width:24px;height:33px; }
        .tool.paragraph { flex-basis:104px;min-width:76px;gap:4px;font-size:13px; }
        .tool.insert { flex-basis:72px;min-width:56px;gap:4px;font-size:13px; }
        .format-tools { flex:0 1 228px;min-width:144px;gap:0; }
        .code-tools { justify-content:center;gap:10px;padding:0 8px; }
        .code-tools .small { flex-shrink:0;white-space:nowrap; }
        .tool.language { flex-basis:148px;background:white;border:1px solid #c9d8d4;padding:0 6px 0 10px;gap:5px;font-size:13px; }
        .tool.language.linked { border-color:#459488;background:#eaf4f0; }
        .tool:hover { background:#e4efea; }
        .toolbar-tooltip { position:absolute;left:0;top:0;z-index:5;pointer-events:none;white-space:pre-wrap;
            background:#202d31;color:white;font-size:13px;padding:5px 11px;border-radius:6px; }
        .separator { margin:0 6px;height:18px;width:1px;background:#d9e3df; }
        .menu-rule { flex:0 0 1px;margin:5px 8px;background:#e1e7e5; }
        .bottom { height:35px;padding:0 23px;border-top:1px solid #e1e7e5; }
        .popup { position:absolute;display:flex;flex-direction:column;background:white;border:1px solid #d5dfdb;
            box-shadow:0 5px 20px #173e3424;border-radius:9px;padding:12px;gap:6px;z-index:4; }
        .menu button { justify-content:flex-start; }
        .menu-label { flex:1;text-align:left; }
        .menu-shortcut { margin-left:24px;color:#7d8f8b;font-size:12px; }
        .slash-menu { padding:6px;gap:0;overflow-y:auto; }
        .slash-item { flex:0 0 32px;flex-direction:row;gap:10px;padding:0 12px 0 8px;background:transparent; }
        @media (max-height:474px) {
            .toolbar-menu .slash-item { flex-basis:24px; }
            .toolbar-menu .menu-rule { margin:3px 8px; }
        }
        .slash-item:hover { background:#eaf4f0; }
        .language-menu { padding:8px;gap:6px; }
        .language-search { position:relative; }
        .language-search input { width:100%;padding-left:31px;font-size:13px; }
        .language-search input:focus-visible { outline:1px solid #459488; }
        .language-list { display:flex;flex-direction:column;overflow-y:auto; }
        .language-list .slash-item { font-size:13px;gap:7px; }
        .check-space { width:16px;flex-shrink:0; }
        .slash-icon { width:23px;display:flex;align-items:center;justify-content:center;font-size:13px;font-weight:bold; }
        .warning { background:#fff1cf;padding:6px 16px; }
        .find { right:23px;top:9px;width:478px;z-index:2; }
        .find input { flex:1; }
        .find button { font-size:13px; }
        .cell { flex:1;height:25px;border-radius:3px;padding:0;border:1px solid #d7e3df; }
        .track { position:absolute;right:0;top:0;bottom:0;width:13px; }
        .thumb { position:absolute;right:2px;width:8px;background:#c3d1cd;border-radius:4px;cursor:pointer;transition:opacity .25s; }
        .thumb:hover { background:#91a7a1; }
        """);
}
