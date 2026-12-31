using AwAUI.Svg;

namespace Oonmo;

internal sealed partial class MainWindow
{
    private static SvgDocument Icon(string path) => SvgDocument.Parse(
        $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'><path d='{path}' stroke='currentColor' fill='none' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'/></svg>");

    private static readonly Dictionary<string, SvgDocument> Icons = new()
    {
        ["SearchButton"] = Icon("M16.5 10.5A6 6 0 1 1 4.5 10.5A6 6 0 1 1 16.5 10.5 M15 15L20 20"),
        ["FrontButton"] = Icon("M4 4H20V20H4Z M4 9H20 M8 13H10 M13 13H16 M8 16H10 M13 16H15"),
        ["NewButton"] = Icon("M5 12H19 M12 5V19"),
        ["OpenButton"] = Icon("M4 18V6H10L12 8H19V11 M4 18L7 11H21L18 18Z"),
        ["SaveButton"] = Icon("M5 5H16L19 8V19H5Z M9 19V13H15V19 M14 5V9"),
        ["UndoButton"] = Icon("M10 5L5 10L10 15 M5 10H14L17 11L19 14V18"),
        ["RedoButton"] = Icon("M14 5L19 10L14 15 M19 10H10L7 11L5 14V18"),
        ["ParagraphButton"] = Icon("M5 10L9 14L13 10"),
        ["ItalicButton"] = Icon("M11 6H18 M6 18H13 M15 6L9 18"),
        ["UnderlineButton"] = Icon("M6.5 4.5V11A5.5 5.5 0 0 0 17.5 11V4.5 M4.5 20H19.5"),
        ["StrikeButton"] = Icon("M18 7Q17 4 12 4Q6 4 7 8L10 10 M14 14Q20 16 16 19Q10 22 6 17 M4 12H20"),
        ["HighlightButton"] = Icon("M15.5 3L7 11.5L12.5 17L21 8.5Z M8 12.5L5 15.5L8.5 19L11.5 16 M3 21H12"),
        ["CodeButton"] = Icon("M7 7L2 12L7 17 M17 7L22 12L17 17 M10 20L14 4"),
        ["RuleButton"] = Icon("M3 12H21"),
        ["AlertsButton"] = Icon("M3 3V21 M8 4V9 M8 12V12.2 M13 5H21 M13 11H19 M8 18H21"),
        ["DetailsButton"] = Icon("M3 6L6 9L9 6 M13 7H21 M6 13V20 M11 14H21 M11 19H18"),
        ["DisplayMathButton"] = Icon("M19 7V4H5L13 12L5 20H19V17"),
        ["InlineMathButton"] = Icon("M13 4Q9 2 8 7L6 17Q5 22 2 20 M4 10H11 M14 11L20 19 M21 11L12 19"),
        ["MermaidButton"] = Icon("M8 3H16V9H8Z M12 9V12 M5 15V12H19V15 M2 15H8V21H2Z M16 15H22V21H16Z"),
        ["LinkButton"] = Icon("M9 15L15 9 M9 11L6.5 13.5A3.54 3.54 0 0 0 11.5 18.5L14 16 M10 8L12.5 5.5A3.54 3.54 0 0 1 17.5 10.5L15 13"),
        ["FootnoteButton"] = Icon("M3 19L8 6L13 19 M5 14H11 M16 6L19 4V12 M16 12H22"),
        ["ImageButton"] = Icon("M5 4.5H19Q20.5 4.5 20.5 6V18Q20.5 19.5 19 19.5H5Q3.5 19.5 3.5 18V6Q3.5 4.5 5 4.5Z M4 17L9 12L12 15L16 10L20 14 M10 8.5A1.3 1.3 0 1 1 7.4 8.5A1.3 1.3 0 1 1 10 8.5"),
        ["TableButton"] = Icon("M5 4.5H19Q20.5 4.5 20.5 6V18Q20.5 19.5 19 19.5H5Q3.5 19.5 3.5 18V6Q3.5 4.5 5 4.5Z M4 9.5H20 M4 14.5H20 M10 10V19"),
        ["BulletButton"] = Icon("M9 6H21 M9 12H21 M9 18H21 M3 6H6 M3 12H6 M3 18H6"),
        ["NumberButton"] = Icon("M9 6H21 M9 12H21 M9 18H21 M3 6L5 5V9 M3 14Q7 12 6 15L3 18H6"),
        ["TaskButton"] = Icon("M8 5H16Q19 5 19 8V16Q19 19 16 19H8Q5 19 5 16V8Q5 5 8 5Z M8 12L11 15L16 9"),
        ["OutdentButton"] = Icon("M4 5H20 M11 10H20 M11 14H20 M4 19H20 M7 9L4 12L7 15"),
        ["IndentButton"] = Icon("M4 5H20 M11 10H20 M11 14H20 M4 19H20 M4 9L7 12L4 15"),
        ["ListSpacingButton"] = Icon("M5 4V20 M2 7L5 4L8 7 M2 17L5 20L8 17 M11 5H21 M11 12H21 M11 19H21"),
        ["QuoteButton"] = Icon("M5 7H11V13L9 17L6 19L5 17L8 15L9 13H5Z M14 7H20V13L18 17L15 19L14 17L17 15L18 13H14Z"),
        ["BoldButton"] = Icon("M7 5H13Q18 5 18 8.5T13 12H7V5 M7 12H14Q19 12 19 15.5T14 19H7V12"),
    };

    private bool toolDown, cancelled;
    private IDisposable? tooltipDelay;
    private (Element Anchor, string Text)? tooltip;

    private Button WithTooltip(Button button, string text)
    {
        button.OnPointerEnter = e =>
        {
            if (e.PointerType == PointerType.Touch || e.Buttons != PointerButtons.None) return;
            HideTooltip();
            var anchor = e.CurrentTarget!;
            tooltipDelay = Root!.Clock!.Schedule(TimeSpan.FromMilliseconds(300), () =>
            {
                tooltipDelay = null;
                if (!anchor.IsVisible || anchor.Root != Root) return;
                tooltip = (anchor, text);
                Refresh();
            });
        };
        button.OnPointerLeave = _ => HideTooltip();
        return button;
    }

    private void HideTooltip()
    {
        tooltipDelay?.Dispose();
        tooltipDelay = null;
        if (tooltip == null) return;
        tooltip = null;
        Refresh();
    }

    private void PositionTooltip()
    {
        if (tooltip is not { } tip || Find("ToolbarTooltip") is not { } box) return;
        var anchor = tip.Anchor.GetBoundingClientRect();
        // 버튼 모서리에서도 손 모양 포인터가 첫 글자를 덮지 않도록 두 축에 여백을 둔다.
        const float gap = 6, margin = 8;
        float right = Root!.ViewportSize.Width - margin - (anchor.Right + gap);
        float left = anchor.Left - gap - margin;
        // 어느 쪽에도 한 줄로 들어가지 않으면 넓은 쪽에서 줄을 바꾼다.
        float limit = MathF.Floor(Math.Max(right, left));
        box.SetStyleOverride("max-width", FormattableString.Invariant($"{limit}px"));
        float width = box.GetBoundingClientRect().Width;
        float x = width <= right || right >= left ? anchor.Right + gap : anchor.Left - gap - width;
        // 창을 좁혀도 직전 위치가 다음 너비 측정에 영향을 주지 않게 그릴 위치만 옮긴다.
        box.SetStyleOverride("transform", FormattableString.Invariant($"translate({MathF.Round(x)}px,{anchor.Bottom + gap}px)"));
    }

    private Button Tool(string id, string hint, Action run, bool enabled = true, bool active = false)
    {
        var button = new Button
        {
            Id = id, Ref = RefFor(id), TabIndex = -1, AriaLabel = hint,
            Class = "tool" + (active ? " linked" : ""),
            Disabled = Model.Busy || !enabled,
            OnPointerDown = e =>
            {
                e.PreventDefault();
                toolDown = true;
                // 바깥 클릭으로 닫히는 언어 메뉴가 버튼에서 손을 뗄 때 다시 열리지 않도록 한다.
                cancelled = id == "LanguageButton" && panel == "Languages";
            },
            OnClick = _ =>
            {
                if (cancelled || Model.Busy || !enabled) return;
                Surface.Focus();
                run();
            }
        };
        if (id is "ParagraphButton" or "InsertButton" or "LanguageButton")
        {
            switch (id)
            {
                case "ParagraphButton":
                    button.Class += " paragraph";
                    button.Children.Add(Label("ParagraphLabel", Model.ParagraphStyle, "ellipsis"));
                    break;
                case "LanguageButton":
                    button.Class += " language";
                    button.Children.Add(Label("LanguageLabel", CurrentLanguage.Name, "grow ellipsis"));
                    button.AriaLabel = "코드 언어 " + CurrentLanguage.Name;
                    break;
                default:
                    button.Class += " insert";
                    button.Children.Add(Box("", "삽입"));
                    break;
            }
            button.Children.Add(new AwAUI.UI.Svg(Icons["ParagraphButton"]) { Width = 18, Height = 18, Style = "pointer-events:none;" });
        }
        else button.Children.Add(new AwAUI.UI.Svg(Icons[id]) { Width = 22, Height = 22, Style = "pointer-events:none;" });
        if (id == "SaveButton")
        {
            button.Class = "primary save";
            button.Children.Add("저장");
        }
        return WithTooltip(button, hint);
    }

    private void SwitchMode(bool source)
    {
        Model.SetSourceMode(source);
        Surface.Focus();
    }

    private Button ModeButton(bool source)
    {
        var button = ActionButton(source ? "SourceMode" : "BodyMode", source ? "소스" : "본문",
            () => SwitchMode(source), !Model.Busy, "mode", Model.SourceMode == source);
        button.OnPointerDown = e => e.PreventDefault();
        return WithTooltip(button, $"본문 · 소스 전환   {ShortcutLabel.Primary("/")}");
    }

    private Button InsertTool(string id)
    {
        var command = Insertion(id);
        return Tool(id + "Button", command.Hint, command.Run, command.Enabled);
    }

    private Node FormatTools()
    {
        if (Model.Editor.CanSetCodeLanguage)
            return Box("row format-tools code-tools", Box("small", "언어"),
                Tool("LanguageButton", "코드 언어 선택", ShowLanguages, active: panel == "Languages"));
        return Box("row format-tools",
            Tool("BoldButton", $"굵게   {ShortcutLabel.Primary("B")}", () => Model.Toggle(Mark.Bold), Model.CanFormatInline, Model.Bold),
            Tool("ItalicButton", $"기울임   {ShortcutLabel.Primary("I")}", () => Model.Toggle(Mark.Italic), Model.CanFormatInline, Model.Italic),
            Tool("UnderlineButton", $"밑줄   {ShortcutLabel.Primary("U")}", () => Model.Toggle(Mark.Underline), Model.CanFormatInline, Model.Underline),
            Tool("StrikeButton", $"취소선   {ShortcutLabel.Primary("X", shift: true)}", () => Model.Toggle(Mark.Strike), Model.CanFormatInline, Model.Strike),
            Tool("HighlightButton", $"하이라이트   {ShortcutLabel.Primary("H", shift: true)}", () => Model.Toggle(Mark.Highlight), Model.CanFormatInline, Model.Highlight),
            Tool("CodeButton", $"인라인 코드   {ShortcutLabel.Primary("E")}", () => Model.Toggle(Mark.Code), Model.CanFormatInline, Model.InlineCode));
    }

    private Node Toolbar() => Box("row toolbar",
        Tool("UndoButton", $"실행 취소   {ShortcutLabel.Primary("Z")}", Model.Undo, Model.CanUndo),
        Tool("RedoButton", $"다시 실행   {ShortcutLabel.Primary("Z", shift: true)}", Model.Redo, Model.CanRedo),
        Box("separator"),
        Tool("ParagraphButton", "문단 스타일", () => OpenPanel("Styles", "Body"), Model.CanChangeParagraph),
        Tool("BulletButton", "글머리 목록", () => Model.ToggleBlock(Kind.Bullet), Model.CanChangeParagraph, Model.Bullet),
        Tool("NumberButton", "번호 목록", () => Model.ToggleBlock(Kind.Number), Model.CanChangeParagraph, Model.Number),
        Tool("TaskButton", "체크리스트", () => Model.ToggleBlock(Kind.Task), Model.CanChangeParagraph, Model.TaskList),
        Tool("OutdentButton", "목록 내어쓰기   Shift+Tab", Model.Outdent, Model.CanOutdent),
        Tool("IndentButton", "목록 들여쓰기   Tab", Model.Indent, Model.CanIndent),
        Tool("ListSpacingButton", Model.ListSpacingHint, Model.ToggleListSpacing, Model.CanToggleListSpacing, Model.LooseList),
        Tool("QuoteButton", "인용문", () => Model.ToggleBlock(Kind.Quote), Model.CanFormatBlock, Model.Quote),
        Box("separator"),
        FormatTools(),
        Box("separator"),
        InsertTool("Link"), InsertTool("Image"), InsertTool("Table"),
        Tool("InsertButton", "삽입", ShowInsertMenu));

    private Node Footer() => Box("row bottom small",
        Label("StatusLabel", Model.Message, "grow ellipsis"),
        ActionButton("RemoteButton", Model.RemoteImagesLabel, () => OpenPanel("Remote", "RemoteCheck"),
            !Model.Busy, picked: Model.LoadRemoteImages),
        Label("ZoomLabel", UiScale.Label),
        Label("CharacterCount", Model.Count));

    private Node FileWarning() => Box("row warning", Box("grow", Model.FileWarning),
        Model.FileMissing ? ActionButton("RecreateButton", "다시 만들기", Model.Recreate, !Model.Busy)
            : ActionButton("ReloadButton", "다시 열기", Model.Reload, !Model.Busy),
        ActionButton("CopyButton", "다른 이름으로 저장", Model.SaveCopy, !Model.Busy));
}
