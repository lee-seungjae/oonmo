namespace Oonmo;

internal sealed partial class MainWindow : WindowView
{
    internal MainWindowViewModel Model { get; }
    internal EditorSurface Surface { get; }
    internal bool CheckRecovery { get; init; } = true;
    internal Task Startup { get; private set; } = Task.CompletedTask;
    private bool discard;
    private string? panel;
    private readonly PointerTrace? tracePointer;
    private readonly DocumentWindows documentWindows;
    private readonly CancellationTokenSource lifetime = new();

    internal MainWindow() : this(RemoteImageSource.ForUser()) { }

    internal MainWindow(RemoteImageSource remote, string? recoveryFolder = null, bool trace = false,
        DocumentWindows? windows = null)
        : base("oonmo", 1040, 820, 640, 380, main: true)
    {
        Window.Decorations = WindowDecorations.ExtendClientArea;
        Window.StateChanged += _ => Refresh();
        Window.TitleBarInsetsChanged += _ => Refresh();
        if (trace) tracePointer = new(Window);
        windows ??= new DocumentWindows(RemoteImageSource.ForUser, recoveryFolder, trace);
        documentWindows = windows;
        Model = new MainWindowViewModel(new DocumentDialogs(this),
            uri => Host.Platform.Launcher?.LaunchUriAsync(uri) ?? Task.FromResult(false),
            table => Dialog<TablePasteChoice>(new TablePasteDialog(table)),
            count => Dialog<bool>(new RelativeLinkDialog(count)), remote, recoveryFolder, windows);
        windows.Register(this);
        Surface = new(Model);
        Window.Title = Model.WindowTitle;
        Model.PropertyChanged += (_, e) =>
        {
            // 다른 경로로 파일이 열리면 오류 페이지는 물러난다.
            if (Model.FilePath != null && pathError is { Page: true }) { pathError = null; pathEditing = false; }
            if (e.PropertyName is null or nameof(Model.FileName) or nameof(Model.Dirty))
            {
                string title = Model.WindowTitle;
                if (Window.Title != title) Window.Title = title;
            }
            Refresh();
            UpdateMenu();
        };
        Model.Search.PropertyChanged += (_, _) => Refresh();
        Model.BeforeCommand += Surface.PrepareCommand;
        Model.BeforeCommand += CloseSlash;
        Model.EditorChanged += Surface.OnEditorChanged;
        Model.EditorChanged += FilterSlash;
        Model.EditorChanged += UpdateMenu;
        Surface.SlashTyped += BeginSlash;
        Model.RemoteImagesChanged += Surface.ResetRemoteImages;
        Model.LinkRequested += ShowLinkEditor;
        Model.HeadingRequested += Surface.RevealHeading;
        Model.EditorChanged += () => { if (panel is "Link" or "AlertMenu" or "Languages") Dismiss(); };
        Surface.AlertRequested += ShowAlertMenu;
        Surface.DiagramRequested += () =>
        {
            if (Model.Editor.Current.IsMath) ShowFormula(true);
            else ShowDiagram();
        };
        Surface.LabelRequested += () =>
        {
            if (Model.Editor.SelectedLabel?.Formula != null) ShowFormula(false);
            else Model.EditLabel((label, apply) => Dialog<bool>(new LabelDialog(label, apply)));
        };
        Surface.PropertyPressed += PropertyPressed;
        Surface.ContextRequested += ShowContextMenu;
        Model.ImageRequested += () => Model.EditImage(image =>
            Dialog<DocumentImage?>(new ImageDialog(image, Model.ImageDirectory, Model.Dialogs, Model.RemoteImages)));
        Model.Search.FocusEditor += Surface.Focus;
        Model.Search.ResultsChanged += Refresh;
        Surface.ScrollChanged += () =>
        {
            if (slash != null)
            {
                var caret = Surface.GetCaretRect();
                if (caret.Bottom <= 0 || caret.Top >= Surface.Bounds.Height) CloseSlash();
            }
            ShowScrollBar();
            Refresh();
        };
        Window.Activated += _ => { Model.CheckDisk(); InstallMenu(); };
        Window.Deactivated += _ =>
        {
            CloseSlash();
            HideTooltip();
            if (panel != null) Dismiss();
            Surface.CancelPointer();
            cancelled = true;
            toolDown = false;
        };
        Window.ClosingRequested += e =>
        {
            if (!FinishProperty()) { e.Cancel = true; return; }
            if (discard || !Model.Dirty && !Model.Busy) return;
            e.Cancel = true;
            if (Model.Busy) return;
            Model.RequestClose(() =>
            {
                discard = true;
                Host.Dispatcher!.Post(() => Window.Close());
            });
        };
    }

    protected override void Opened()
    {
        // 포커스가 어디에 있든(오류 페이지를 클릭한 뒤 등) 단축키가 닿게 창 전체에서 받는다.
        Host.Root.Input.PreviewKeyDown += Shortcut;
        InstallMenu();
        Model.Clipboard = Host.Root.Input.Clipboard;
        Model.ClipboardOwner = Window.TryGetPlatformHandle()?.Handle ?? 0;
        Host.Root.LayoutCompleted += _ =>
        {
            PositionTooltip();
            Surface.OnLayout();
            var find = Find("FindBar");
            Surface.UpdateSearch(find == null ? 0 : find.GetBoundingClientRect().Height + 9);
        };
        Surface.OnLayout();
        Surface.Focus();
        if (CheckRecovery) Startup = Model.OfferRecovery(items => Dialog<RecoveryItem?>(new RecoveryDialog(items)));
        if (tracePointer != null) _ = tracePointer.Run(lifetime.Token, Refresh);
    }

    protected override void Closed()
    {
        if (Window.Host is { } host) host.Root.Input.PreviewKeyDown -= Shortcut;
        tooltipDelay?.Dispose();
        scrollBarFade?.Dispose();
        lifetime.Cancel();
        lifetime.Dispose();
        Model.EditorChanged -= Surface.OnEditorChanged;
        Model.RemoteImagesChanged -= Surface.ResetRemoteImages;
        Surface.ReleaseResources();
        Model.Dispose();
    }

    private async Task<T> Dialog<T>(WindowView view)
    {
        var result = await view.Window.ShowDialogAsync<T>(Window);
        Surface.Focus();
        return result!;
    }

    internal Task<bool> ConfirmDiscard() => Dialog<bool>(new DiscardDialog());

    private void ShowFormula(bool display) => Model.EditFormula(display, (source, apply) =>
        Dialog<bool>(new FormulaDialog(Surface.DiagramRenderer, source, display, (text, picture) =>
        {
            apply(text);
            if (picture != null) Surface.UseFormula(text, display, picture);
        })));

    private void ShowDiagram() => Model.EditDiagram(async source =>
    {
        var dialog = new DiagramDialog(Surface.DiagramRenderer, source, Surface.DarkDiagrams);
        var edited = await Dialog<string?>(dialog);
        if (edited != null) Surface.SetDiagramTheme(dialog.IsDark);
        return edited;
    });

    protected override Node Build()
    {
        // 경로를 바꿨는데 열지 못하면 브라우저 오류 페이지처럼 문서 영역을 오류 안내로 바꾼다.
        bool errorPage = pathError is { Page: true };
        var body = new Div
        {
            Id = "Body", Class = "grow", Style = "position:relative;overflow:hidden;",
            Children = { errorPage ? PathErrorPage() : Surface.View() }
        };
        if (property != null && !errorPage) PropertyInput(body, property);
        if (!errorPage && Surface.ScrollMaximum > 0) body.Children.Add(ScrollBar());
        if (Model.Search.IsOpen) body.Children.Add(SearchBar());
        var root = new Div
        {
            Class = "root", OnKeyUpCapture = Surface.OnModifierChanged,
            OnPointerMove = Observe,
            OnWheel = e =>
            {
                if (!UiScale.ZoomModifier(e.Modifiers)) return;
                UiScale.Wheel(e.DeltaY);
                Handled(e);
            },
            OnPointerDownCapture = e =>
            {
                if (slash != null && Find("SlashMenu")?.IsInclusiveAncestorOf(e.Target!) != true) CloseSlash();
                HideTooltip();
                if (property != null && Find("PropertyInput")?.IsInclusiveAncestorOf(e.Target!) != true &&
                    !FinishProperty()) Handled(e);
            },
            OnPointerDown = e =>
            {
                Observe(e);
                if (panel != null && Find(panel)?.IsInclusiveAncestorOf(e.Target!) != true) Dismiss();
            },
            OnPointerUp = _ => toolDown = false,
            Children = { Header() }
        };
        if (!Model.SourceMode) root.Children.Add(Toolbar());
        // 주소가 바뀌지 않은 오류(빈 경로·형식 오류)는 문서 영역 위 띠로만 알린다.
        if (pathError is { Page: false } banner)
            root.Children.Add(Label("PathError", banner.Title, "path-error-bar"));
        if (Model.HasFileWarning) root.Children.Add(FileWarning());
        body.Key = "body";
        root.Children.Add(body);
        if (tracePointer != null) root.Children.Add(Label("PointerTrace", tracePointer.Message, "small ellipsis"));
        root.Children.Add(Footer());
        if (panel != null) root.Children.Add(Panel());
        if (slash != null && choices.Length != 0) root.Children.Add(SlashMenu());
        if (tooltip is { } tip)
            root.Children.Add(new Div
            {
                Id = "ToolbarTooltip", Ref = RefFor("ToolbarTooltip"), Class = "toolbar-tooltip",
                Role = Role.Tooltip, Children = { tip.Text }
            });
        if (OperatingSystem.IsLinux() && Window.WindowState == WindowState.Normal)
            AddResizeBorders(root);
        return root;
    }

    private void Observe(PointerEvent e) => tracePointer?.Count(e.Target == Surface.Element);

    private void Shortcut(KeyEvent e)
    {
        Surface.OnModifierChanged(e);
        HideTooltip();
        if (Model.Busy || Composing || Model.Editor.Composition != null || e.IsComposing) return;
        if (SlashKey(e)) { Handled(e); return; }
        if (PropertyKey(e)) return;
        if (IsPathShortcut(e)) { Handled(e); ShowPath(); return; }
        if (PathKey(e)) { Handled(e); return; }
        if (toolDown && e.PhysicalKey == PhysicalKey.Escape)
        {
            cancelled = true;
            toolDown = false;
            Handled(e);
        }
        else if (panel != null) PanelKey(e);
        else if (e.HasPrimaryModifier && e.PhysicalKey is PhysicalKey.KeyN or PhysicalKey.KeyO or PhysicalKey.KeyW &&
            !e.Modifiers.HasFlag(KeyModifiers.Shift) && !e.Modifiers.HasFlag(KeyModifiers.AltGraph))
        {
            Handled(e);
            if (e.PhysicalKey == PhysicalKey.KeyN) Model.New();
            else if (e.PhysicalKey == PhysicalKey.KeyO) Model.Open();
            else Window.Close();
        }
        else if (e.HasPrimaryModifier && e.PhysicalKey == PhysicalKey.Slash && !e.Modifiers.HasFlag(KeyModifiers.Shift))
        {
            Handled(e);
            SwitchMode(!Model.SourceMode);
        }
        else SearchKey(e);
    }

    private (float Y, float Offset)? drag;
    private bool scrollBarActive;
    private IDisposable? scrollBarFade;

    // 맥 시스템 설정이 스크롤할 때만 보기(Overlay)면 스크롤 중과 직후, 막대에 손을 올렸을 때만 보인다.
    private bool OverlayScrollBar => OperatingSystem.IsMacOS() && Window.Host is { } host &&
        host.Window.PreferredScrollbarStyle == ScrollbarStyle.Overlay;

    internal static bool ScrollBarShown(bool overlay, bool active) => !overlay || active;

    private void ShowScrollBar(bool hold = false)
    {
        if (!OverlayScrollBar) return;
        scrollBarFade?.Dispose();
        scrollBarFade = null;
        if (!scrollBarActive) { scrollBarActive = true; Refresh(); }
        if (hold || Root?.Clock is not { } clock) return;
        scrollBarFade = clock.Schedule(TimeSpan.FromMilliseconds(800), () =>
        {
            scrollBarFade = null;
            if (drag != null) return;
            scrollBarActive = false;
            Refresh();
        });
    }

    private Node ScrollBar()
    {
        float view = Surface.Bounds.Height, max = Surface.ScrollMaximum;
        float height = Math.Max(24, view * view / (view + max));
        float range = Math.Max(1, view - height);
        float top = range * Surface.ScrollOffset / max;
        var thumb = new Div
        {
            Id = "Thumb", Class = "thumb", AriaLabel = "문서 스크롤",
            Style = FormattableString.Invariant(
                $"top:{top}px;height:{height}px;opacity:{(ScrollBarShown(OverlayScrollBar, scrollBarActive || drag != null) ? 1 : 0)};"),
            OnPointerDown = e =>
            {
                drag = (e.Position.Y, Surface.ScrollOffset);
                e.CurrentTarget!.SetPointerCapture(e.PointerId);
                Handled(e);
            },
            OnPointerMove = e =>
            {
                if (drag is { } from) Surface.ScrollOffset = from.Offset + (e.Position.Y - from.Y) * max / range;
            },
            OnPointerUp = e => { drag = null; e.CurrentTarget!.ReleasePointerCapture(e.PointerId); ShowScrollBar(); },
            OnPointerCancel = _ => { drag = null; ShowScrollBar(); }
        };
        return new Div
        {
            Id = "DocumentScroll", Class = "track", Key = "scroll", Children = { thumb },
            OnPointerEnter = _ => ShowScrollBar(hold: true),
            OnPointerLeave = _ => ShowScrollBar(),
            OnPointerDown = e =>
            {
                Surface.ScrollOffset += e.Position.Y < Surface.Bounds.Top + top ? -view : view;
                e.PreventDefault();
            },
            OnWheel = e =>
            {
                // 배율 휠은 루트에서 처리하므로 스크롤 막대 위에서도 문서가 스크롤되지 않는다.
                if (!UiScale.ZoomModifier(e.Modifiers)) Surface.ScrollOffset += e.DeltaY;
                e.PreventDefault();
            }
        };
    }
}
