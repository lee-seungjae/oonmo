namespace Oonmo;

internal sealed partial class MainWindow
{
    private string label = "", address = "";
    private bool insertLink, linkError;
    private int rows = 1, columns = 1;
    private int alertIndex;
    private Rect alertAnchor;

    private void ShowAlertMenu(int index, Rect anchor)
    {
        alertIndex = index;
        alertAnchor = anchor;
        OpenPanel("AlertMenu", "Alert" + (Model.Editor.Doc.Blocks[index].Alert ?? AlertKind.Note));
    }

    private void AlertMenu(Div box)
    {
        void Choose(AlertKind? kind)
        {
            Dismiss();
            Model.Edit(() => Model.Editor.SetAlert(alertIndex, kind));
        }
        box.Class = "popup menu slash-menu";
        box.AriaLabel = "알림 종류";
        var current = Model.Editor.Doc.Blocks[alertIndex].Alert;
        foreach (var style in AlertStyle.All)
        {
            string id = "Alert" + style.Title;
            box.Children.Add(new Button
            {
                Id = id, Ref = RefFor(id), Class = style.Kind == current ? "slash-item linked" : "slash-item",
                AriaLabel = $"{style.Title} · {style.Label}",
                Children = { new AwAUI.UI.Svg(style.Icon) { Width = 16, Height = 16 },
                    Box("grow", style.Title), Box("small", style.Label) },
                OnClick = _ => Choose(style.Kind)
            });
        }
        if (current != null) box.Children.Add(ActionButton("AlertQuote", "일반 인용문으로 변경", () => Choose(null)));
    }

    private static readonly string[] InsertIds =
    [
        "Link", "Image", "Table", "Footnote", "InlineMath", "DisplayMath", "Mermaid", "Rule", "Details", "Front"
    ];

    private void ShowInsertMenu() => Model.Edit(() =>
        OpenPanel("Insert", InsertIds.First(id => Insertion(id).Enabled) + "Item"));

    // 바로 가기 버튼과 삽입 메뉴는 같은 편집 상태에서 이름과 실행 가능 여부를 계산한다.
    private readonly record struct InsertCommand(string Name, Action Run, bool Enabled = true,
        string? Caption = null, string? Shortcut = null)
    {
        public string Hint => (Caption ?? Name + " 삽입") + (Shortcut == null ? "" : "   " + Shortcut);
    }

    private InsertCommand Insertion(string id)
    {
        var editor = Model.Editor;
        bool selected = editor.HasSelection;
        return id switch
        {
            "Link" => new("링크", Model.EditLink, Model.CanEditLink, Model.LinkAction,
                ShortcutLabel.Primary("K")),
            "Image" => new("이미지", Model.ImageCommand, !Model.InSummary, ImageCaption()),
            "Table" => new("표", ShowTableTools, Model.CanUseTable,
                Model.InTable ? "표 편집" : selected && Model.CanUseTable ? "표로 교체" : null),
            "Footnote" => new("각주", () => Model.Edit(editor.InsertFootnote), editor.CanInsertFootnote),
            "InlineMath" => editor.SelectedLabel?.Formula != null
                ? new("인라인 수식", () => ShowFormula(false), Caption: "인라인 수식 편집")
                : new("인라인 수식", () => ShowFormula(false), editor.CanInsertInlineMath),
            "DisplayMath" => FigureCommand(true),
            "Mermaid" => FigureCommand(false),
            "Rule" => new("구분선", () => Model.Edit(editor.InsertRule), editor.CanInsertRule),
            "Details" => new("접기 블록", () => Model.Edit(editor.InsertDetails), editor.CanInsertDetails),
            "Front" => new("Frontmatter", ShowProperties, Caption: Metadata == null ? null : "Frontmatter 편집"),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };

        string? ImageCaption()
        {
            if (editor.SelectedImage != null) return "이미지 편집";
            // 일반 코드 블록에서는 선택한 코드를 남기고 블록 뒤에 이미지를 넣는다.
            if (!selected || editor.Doc.Blocks[editor.Doc.Locate(editor.Start).Index] is { Kind: Kind.Code, IsFigure: false })
                return null;
            return "이미지로 교체";
        }
    }

    private InsertCommand FigureCommand(bool math)
    {
        var editor = Model.Editor;
        // Enter와 마찬가지로 개체 하나에 딸려 온 공백과 개행은 편집 대상에서 뺀다.
        var range = editor.SelectedFigure;
        var block = range is { } r ? editor.Doc.Blocks[editor.Doc.Locate(r.Start).Index] : editor.Current;
        bool edit = (!editor.HasSelection || range != null) && (math ? block.IsMath : block.IsMermaid);
        bool insert = !editor.HasSelection && block.Kind is not (Kind.Cell or Kind.Summary or Kind.Footnote);
        void Run()
        {
            if (range is { } selection) editor.Select(selection.Start, selection.End);
            if (math) ShowFormula(true);
            else ShowDiagram();
        }
        string name = math ? "독립 수식" : "Mermaid 다이어그램";
        return new(name, Run, edit || insert, edit ? name + " 편집" : null);
    }

    private void InsertMenu(Div box)
    {
        box.AriaLabel = "삽입";
        foreach (var id in InsertIds)
        {
            if (id is "InlineMath" or "Rule" or "Front") box.Children.Add(Box("menu-rule"));
            var command = Insertion(id);
            string key = id + "Item";
            var button = new Button
            {
                Id = key, Ref = RefFor(key), Class = "slash-item", AriaLabel = command.Hint,
                Disabled = !command.Enabled, OnClick = _ =>
                {
                    if (!command.Enabled) return;
                    Dismiss();
                    command.Run();
                },
                Children = { Box("slash-icon", new AwAUI.UI.Svg(Icons[id + "Button"]) { Width = 19, Height = 19 }),
                    Box("grow", command.Caption ?? command.Name) }
            };
            if (command.Shortcut != null) button.Children.Add(Box("small", command.Shortcut));
            if (id == "Details" && Model.Editor.CanWrapInDetails && !Model.Editor.HasSelection && !command.Enabled)
                button.Children.Add(Box("small", "문단 맨 앞에서"));
            box.Children.Add(button);
        }
    }

    private static readonly AwAUI.Svg.SvgDocument LanguageCheck = Icon("M4 12L10 18L20 6");
    private CodeLanguage CurrentLanguage => CodeLanguage.From(Model.Editor.Current.CodeLanguage);
    private string languageQuery = "";
    private CodeLanguage[] languages = [];
    private int languageIndex;

    private void ShowLanguages() => Model.Edit(() =>
    {
        if (!Model.Editor.CanSetCodeLanguage) return;
        FilterLanguages("");
        OpenPanel("Languages", "LanguageSearch");
    });

    private void FilterLanguages(string query)
    {
        languageQuery = query;
        var current = CurrentLanguage;
        languages = CodeLanguage.Search(query, current).ToArray();
        languageIndex = string.IsNullOrWhiteSpace(query) && current != CodeLanguage.Plain ? 1 : 0;
        Refresh();
        Root!.RequestAfterLayout(() => Find("LanguageList")?.ScrollController?.JumpTo(0, 0));
    }

    private void ChooseLanguage(CodeLanguage language)
    {
        Dismiss();
        // 같은 언어를 다시 고르면 원래 별칭과 펜스 표기를 유지한다.
        if (language != CurrentLanguage) Model.Edit(() => Model.Editor.SetCodeLanguage(language.Id));
    }

    private void LanguageMenu(Div box, float height)
    {
        box.Class = "popup menu language-menu";
        box.AriaLabel = "코드 언어 선택";
        box.Children.Add(Box("language-search",
            Edit("LanguageSearch", languageQuery, "언어 검색 또는 직접 입력", FilterLanguages),
            new AwAUI.UI.Svg(Icons["SearchButton"])
            {
                Width = 17, Height = 17,
                Style = "position:absolute;left:9px;top:8px;color:#536665;pointer-events:none;"
            }));
        var list = new Div
        {
            Id = "LanguageList", Ref = RefFor("LanguageList"), Class = "language-list",
            Style = FormattableString.Invariant($"max-height:{Math.Min(306, height - 54)}px;")
        };
        box.Children.Add(list);
        var current = CurrentLanguage;
        if (languages.Length == 0)
            list.Children.Add(Box("small", languageQuery.Trim().ToLowerInvariant() is "math" or "mermaid"
                ? "수식과 다이어그램은 삽입 메뉴에서 추가하세요." : "언어 이름을 한 단어로 입력하세요."));
        for (int i = 0; i < languages.Length; i++)
        {
            var lang = languages[i];
            string id = "LanguageOption" + i;
            var check = Box("check-space");
            if (current == lang) check.Children.Add(new AwAUI.UI.Svg(LanguageCheck) { Width = 16, Height = 16 });
            var button = new Button
            {
                Id = id, Ref = RefFor(id), Key = id, TabIndex = -1, AriaLabel = lang.Name,
                Class = i == languageIndex ? "slash-item linked" : "slash-item",
                OnPointerDown = e => e.PreventDefault(),
                OnClick = _ => ChooseLanguage(lang),
                Children = { check, Box("grow ellipsis", lang.Name) }
            };
            if (lang.Custom && lang != current)
                button.Children.Add(Box("small", "직접 지정"));
            else if (lang.Id.Length > 0 && !lang.Id.Equals(lang.Name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                button.Children.Add(Box("small", lang.Id));
            list.Children.Add(button);
            if (lang == current && string.IsNullOrWhiteSpace(languageQuery)) list.Children.Add(Box("menu-rule"));
        }
    }

    private void OpenPanel(string name, string first)
    {
        panel = name;
        Refresh();
        FocusAfterLayout(first, select: true);
    }

    private void Dismiss()
    {
        panel = null;
        Refresh();
        Surface.Focus();
    }

    private Node Panel()
    {
        var box = new Div { Id = panel!, Ref = RefFor(panel!), Key = panel!, Class = "popup" };
        var anchor = panel switch
        {
            "PropertyMenu" => propertyAnchor,
            "ContextMenu" => contextAnchor,
            "AlertMenu" => alertAnchor,
            "Styles" => Find("ParagraphButton")!.GetBoundingClientRect(),
            "Languages" => Find("LanguageButton")!.GetBoundingClientRect(),
            "Insert" => Find("InsertButton")!.GetBoundingClientRect(),
            "Table" => Find("TableButton")!.GetBoundingClientRect(),
            _ => Surface.GetCaretRect().Offset(Surface.Bounds.X, Surface.Bounds.Y)
        };
        var (w, h) = panel switch
        {
            "PropertyMenu" => (205, 292),
            "ContextMenu" => (224, ContextItems().Count * 32 + 24),
            "AlertMenu" => (198, 206),
            "Insert" => (232, 0),
            "Languages" => (248, 0),
            "Link" => (356, 270), "Table" => (336, 304), _ => (184, 0)
        };
        var size = Root!.ViewportSize;
        float x = Math.Clamp(panel == "Insert" ? anchor.Right - w : anchor.X, 8, Math.Max(8, size.Width - w - 8));
        float y = Math.Clamp(anchor.Bottom + 4, 6, Math.Max(6, size.Height - h - 6));
        box.Style = FormattableString.Invariant($"width:{w}px;left:{x}px;top:{y}px;");
        if (panel is "Insert" or "Styles")
        {
            box.Class = "popup menu slash-menu toolbar-menu";
            box.Style += FormattableString.Invariant($"max-height:{size.Height - y - 8}px;");
        }
        switch (panel)
        {
            case "Link":
                box.Children.Add(Box("title", Model.LinkAction ?? "링크 삽입"));
                if (insertLink)
                {
                    box.Children.Add(Box("small", "표시할 텍스트"));
                    box.Children.Add(Edit("LinkLabel", label, "비워 두면 주소가 표시됩니다", s => label = s));
                }
                box.Children.Add(Box("small", "링크 주소"));
                box.Children.Add(Edit("LinkAddress", address, "https://example.com, 안내.md#설치, #설치", s => address = s));
                if (linkError) box.Children.Add(Label("LinkError", "웹 주소, mailto:, .md·.markdown 상대 경로 또는 #앵커를 입력하세요.", "error"));
                var actions = Box("row");
                if (Model.Editor.CanRemoveLink)
                    actions.Children.Add(ActionButton("RemoveLinkButton", "링크 해제", () => { Model.SetLink(null); Dismiss(); }));
                actions.Children.Add(Box("grow"));
                actions.Children.Add(ActionButton("CancelLinkButton", "취소", Dismiss));
                actions.Children.Add(ActionButton("ApplyLinkButton", "적용", ApplyLink, css: "primary"));
                box.Children.Add(actions);
                break;
            case "Remote":
                box.Style = "bottom:37px;right:55px;width:295px;";
                box.Children.Add(ActionButton("RemoteCheck", (Model.LoadRemoteImages ? "☑" : "☐") + " 외부 이미지 자동 로딩",
                    () => Model.LoadRemoteImages = !Model.LoadRemoteImages, picked: Model.LoadRemoteImages));
                box.Children.Add(Box("small", "켠 뒤에는 모든 문서에서 외부 이미지를 불러옵니다. 이미지 서버에 내 IP 주소와 요청 시각이 기록될 수 있습니다."));
                break;
            case "Insert": InsertMenu(box); break;
            case "Languages": LanguageMenu(box, size.Height - y - 8); break;
            case "Styles":
                box.AriaLabel = "문단 스타일";
                bool canFormatBlock = Model.CanFormatBlock;
                foreach (var kind in new[] { Kind.Body, Kind.H1, Kind.H2, Kind.H3, Kind.H4, Kind.H5, Kind.H6, Kind.Code })
                {
                    string title = kind switch { Kind.Body => "본문", Kind.Code => "코드 블록", _ => $"제목 {kind - Kind.H1 + 1}" };
                    if (kind == Kind.Code) box.Children.Add(Box("menu-rule"));
                    box.Children.Add(ActionButton(kind.ToString(), title, () => { Dismiss(); Model.SetStyle(kind); },
                        enabled: kind == Kind.Body || canFormatBlock && (kind != Kind.Code || !Model.Editor.Current.Content.HasObjects),
                        css: "slash-item", picked: Model.Editor.Current.Kind == kind));
                }
                box.Children.Add(ActionButton("Alerts", "알림 ›", () => ShowAlertMenu(Model.Editor.Row, anchor),
                    Model.Editor.CanSetAlert, "slash-item", Model.Editor.Current.Alert != null));
                break;
            case "Table": TableTools(box); break;
            case "PropertyMenu": PropertyMenu(box); break;
            case "ContextMenu": ContextMenu(box); break;
            case "AlertMenu": AlertMenu(box); break;
        }
        return box;
    }

    private void ShowLinkEditor()
    {
        address = Model.Editor.CurrentLink ?? "";
        insertLink = Model.Editor.CurrentLink == null && !Model.Editor.HasSelection;
        label = "";
        linkError = false;
        OpenPanel("Link", insertLink ? "LinkLabel" : "LinkAddress");
    }

    private void ApplyLink()
    {
        string url = address.Trim();
        if (LinkAddress.Parse(url) == null)
        {
            linkError = true;
            Refresh();
            Field("LinkAddress")?.Focus();
            return;
        }
        Model.SetLink(url, string.IsNullOrWhiteSpace(label) ? url : label);
        Dismiss();
    }

    private void PanelKey(KeyEvent e)
    {
        if (e.PhysicalKey == PhysicalKey.Escape) Dismiss();
        else if (panel == "ContextMenu" && ContextMenuKey(e)) { }
        else if (panel == "Languages" && e.PhysicalKey is PhysicalKey.Enter or PhysicalKey.NumpadEnter)
        {
            if (languages.Length > 0) ChooseLanguage(languages[languageIndex]);
        }
        else if (panel == "Languages" && e.PhysicalKey is PhysicalKey.ArrowUp or PhysicalKey.ArrowDown)
        {
            if (languages.Length > 0)
            {
                int delta = e.PhysicalKey == PhysicalKey.ArrowUp ? -1 : 1;
                languageIndex = (languageIndex + delta + languages.Length) % languages.Length;
                Refresh();
                RevealMenuItem("LanguageList", "LanguageOption" + languageIndex);
            }
        }
        else if (panel == "Link" && e.PhysicalKey == PhysicalKey.Enter && Field("LinkLabel")?.IsFocused == true)
            Field("LinkAddress")?.Focus();
        else if (panel == "Link" && e.PhysicalKey == PhysicalKey.Enter && Field("LinkAddress")?.IsFocused == true)
            ApplyLink();
        else if (panel == "Table" && !Model.InTable && e.Target?.Id is { } id && id.StartsWith("Size") &&
            int.TryParse(id.AsSpan(4), out int i))
        {
            int target = e.PhysicalKey switch
            {
                PhysicalKey.ArrowUp => i - 8, PhysicalKey.ArrowDown => i + 8,
                PhysicalKey.ArrowLeft when i % 8 > 0 => i - 1,
                PhysicalKey.ArrowRight when i % 8 < 7 => i + 1,
                _ => -1
            };
            if ((uint)target >= 48) return;
            Find($"Size{target}")?.Focus();
        }
        else return;
        Handled(e);
    }

    private void ShowTableTools() => Model.Edit(() =>
    {
        rows = columns = 1;
        OpenPanel("Table", Model.InTable ? "AddAbove" : "Size0");
    });

    private void TableTools(Div box)
    {
        void Run(Action<Editor> change)
        {
            Dismiss();
            Model.Edit(() => change(Model.Editor));
        }
        if (Model.Editor.Current.Cell is not { } cell)
        {
            box.Children.Add(Label("SizeLabel", $"{Insertion("Table").Hint}     {rows}행 × {columns}열"));
            for (int r = 0; r < 6; r++)
            {
                var strip = Box("row");
                for (int c = 0; c < 8; c++)
                {
                    int y = r + 1, x = c + 1;
                    void Highlight() { rows = y; columns = x; Refresh(); }
                    var button = ActionButton($"Size{r * 8 + c}", "", () => Run(ed => ed.InsertTable(y, x)),
                        css: "cell", picked: rows >= y && columns >= x);
                    button.AriaLabel = $"{y}행 {x}열";
                    button.OnPointerEnter = _ => Highlight();
                    button.OnFocus = _ => Highlight();
                    strip.Children.Add(button);
                }
                box.Children.Add(strip);
            }
            return;
        }
        var editor = Model.Editor;
        var table = TableRange.At(editor.Doc, editor.Row);
        box.Children.Add(Label("PositionLabel", $"표 편집    ·    {table.RowOf(editor.Row) + 1}행 {cell.Column + 1}열"));
        Button Change(string id, string label, TableAction action) =>
            ActionButton(id, label, () => Run(e => e.ChangeTable(action)), css: "grow");
        box.Children.Add(Box("row", Change("AddAbove", "위에 행 추가", TableAction.RowAbove),
            Change("AddBelow", "아래에 행 추가", TableAction.RowBelow), Change("DeleteRow", "행 삭제", TableAction.DeleteRow)));
        box.Children.Add(Box("row", Change("AddLeft", "왼쪽 열 추가", TableAction.ColumnLeft),
            Change("AddRight", "오른쪽 열 추가", TableAction.ColumnRight), Change("DeleteColumn", "열 삭제", TableAction.DeleteColumn)));
        var current = editor.CurrentAlignment == ColumnAlignment.Default ? ColumnAlignment.Left : editor.CurrentAlignment;
        Button Align(string title, ColumnAlignment alignment) => ActionButton(alignment + "Column", title,
            () => Run(e => e.AlignColumn(alignment)), css: "grow", picked: current == alignment);
        box.Children.Add(Box("small", "열 정렬"));
        box.Children.Add(Box("row", Align("왼쪽", ColumnAlignment.Left), Align("가운데", ColumnAlignment.Center),
            Align("오른쪽", ColumnAlignment.Right)));
        box.Children.Add(Box("row", Change("DeleteTable", "표 삭제", TableAction.DeleteTable),
            ActionButton("Leave", "표 아래로 이동", () => Run(e => e.Enter(after: true)))));
    }
}
