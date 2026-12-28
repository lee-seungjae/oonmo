namespace Oonmo;

internal sealed partial class FormulaDialog(IDiagramRenderer renderer, string initial, bool display,
    Action<string, FormulaPicture?> apply)
    : WindowView(display ? "독립 수식" : "인라인 수식", 640, display ? 420 : 320, 420, 260)
{
    private string source = initial, status = "";
    private bool error;
    private FormulaPicture? picture;
    private CancellationTokenSource? pending;

    protected override void Opened()
    {
        Field("SourceBox")?.Focus();
        Preview(false);
    }

    protected override void Closed() => pending?.Cancel();

    private void Status(string message, bool failed = false)
    {
        status = message;
        error = failed;
        Refresh();
        (Find("Preview") as DrawingSurfaceElement)?.InvalidatePaint();
    }

    private async void Preview(bool debounce)
    {
        pending?.Cancel();
        picture = null;
        if (Composing || string.IsNullOrWhiteSpace(source))
        {
            Status("구분 기호를 빼고 TeX 수식을 입력하세요.");
            return;
        }
        Status("미리보기 갱신 중…");
        using var work = new CancellationTokenSource();
        pending = work;
        try
        {
            if (debounce) await Task.Delay(300, work.Token);
            var result = await renderer.GetAsync(new(source, DisplayMath: display), true, work.Token);
            if (work.IsCancellationRequested) return;
            if (result.MathJson is not { } data)
            {
                Status(result.Error ?? "수식을 확인해 주세요.", true);
                return;
            }
            var preview = await Task.Run(() => FormulaPicture.Read(data), work.Token);
            if (work.IsCancellationRequested) return;
            picture = preview;
            Status("미리보기 갱신 완료");
        }
        catch (Exception)
        {
            if (!work.IsCancellationRequested) Status("미리보기를 만들 수 없습니다.", true);
        }
        finally { if (pending == work) pending = null; }
    }

    private void Apply()
    {
        if (Composing) return;
        // 조판이 실패해도 잘못된 식을 나중에 수정할 수 있게 원문을 저장한다.
        try { apply(source, picture); }
        catch (ArgumentException ex) { Status(ex.Message, true); return; }
        Window.Close(true);
    }

    private void Paint(DrawingSurfacePaintContext ctx)
    {
        if (picture is not { } math) return;
        var box = ctx.ContentBox;
        float scale = Math.Min(1.5f, Math.Min((box.Width - 16) / math.Width, (box.Height - 16) / math.Height));
        if (scale <= 0) return;
        float w = math.Width * scale, h = math.Height * scale;
        math.Svg.Draw(ctx.DrawingContext, new Rect(box.Center.X - w / 2, box.Center.Y - h / 2, w, h));
    }

    protected override Node Build()
    {
        var input = Edit("SourceBox", source, @"예: \frac{a}{b} + c^2", value =>
        {
            source = value.ReplaceLineEndings("\n");
            Preview(true);
        }, multiline: display);
        if (display) input.Class = "grow";
        input.Style = "font:15px Consolas,Menlo,monospace;line-height:1.55;white-space:pre-wrap;";
        input.OnCompositionUpdate = _ => Preview(true);
        input.OnCompositionEnd = _ => Host.Dispatcher!.Post(() => { if (IsMounted) Preview(true); });
        var stage = new DrawingSurface(Paint)
        {
            Id = "Preview", Ref = RefFor("Preview"), ClipToBounds = true,
            Class = "grow", Style = "width:100%;background:#ffffff;"
        };
        var panel = new Div { Class = "root dialog", OnKeyDownCapture = e =>
        {
            if (Composing) return;
            if (e.PhysicalKey == PhysicalKey.Escape) { Handled(e); Window.Close(); }
            else if (e.HasPrimaryModifier && e.PhysicalKey == PhysicalKey.Enter) { Handled(e); Apply(); }
        }};
        panel.Children.Add(input);
        panel.Children.Add(stage);
        panel.Children.Add(Label("Status", status, error ? "error ellipsis" : "small ellipsis"));
        panel.Children.Add(Box("row", Box("grow"), ActionButton("Cancel", "취소", () => Window.Close()),
            ActionButton("ApplyButton", OperatingSystem.IsMacOS() ? "적용   ⌘↵" : "적용   Ctrl+↵", Apply, css: "primary")));
        return panel;
    }
}
