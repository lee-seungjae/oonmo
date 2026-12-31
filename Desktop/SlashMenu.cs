namespace Oonmo;

internal sealed partial class MainWindow
{
    private sealed record SlashItem(string Id, string Title, string Shortcut, string Aliases, Kind? Style = null,
        AlertStyle? Alert = null)
    {
        public string CompactShortcut { get; } = Shortcut.Replace(" ", "");

        public bool Matches(string query) =>
            Title.Replace(" ", "").Contains(query, StringComparison.OrdinalIgnoreCase) ||
            Aliases.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            CompactShortcut.StartsWith(query, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly SlashItem AlertGroup = new("Alerts", "알림", "", "");
    private static readonly SlashItem[] AlertCommands = AlertStyle.All.Select(a =>
        new SlashItem(a.Title, $"알림 · {a.Label}", a.Title, $"alert {a.Title}", Alert: a)).ToArray();

    private static readonly SlashItem[] BlockCommands =
    [
        .. Enumerable.Range(1, 6).Select(n => new SlashItem($"H{n}", $"제목 {n}", new string('#', n),
            $"h{n} heading{n}", Kind.H1 + n - 1)),
        new("Bullet", "글머리 목록", "-", "bullet list 순서없는목록", Kind.Bullet),
        new("Number", "번호 목록", "1.", "number ordered list", Kind.Number),
        new("Task", "체크리스트", "[ ]", "task todo checklist 할일", Kind.Task),
        new("Quote", "인용문", ">", "quote", Kind.Quote),
        AlertGroup,
        .. AlertCommands,
        new("Code", "코드 블록", "``` + Enter/스페이스", "code", Kind.Code),
        new("Rule", "구분선", "---", "divider rule hr", Kind.Rule),
        new("Table", "표", "", "table 테이블"),
        new("Details", "접기", "", "details summary toggle 접기 블록"),
        new("Image", "이미지", "", "image picture 그림 사진"),
        new("DisplayMath", "독립 수식", "$$", "math formula 수학"),
        new("InlineMath", "인라인 수식", "$", "inline math formula 수학"),
        new("Mermaid", "Mermaid 다이어그램", "", "diagram 머메이드")
    ];

    private Editor.BlockShortcut? slash;
    private SlashItem[] choices = [];
    private int highlighted;

    // 같은 다섯 항목이 보이는 /알림 검색과 직접 펼친 하위 메뉴를 구분한다.
    private bool InAlertSubmenu => ReferenceEquals(choices, AlertCommands);

    private void BeginSlash()
    {
        if (slash == null && panel == null && property == null && !Model.Busy)
            slash = Model.Editor.BeginBlockShortcut();
    }

    private void CloseSlash()
    {
        if (slash == null) return;
        slash = null;
        choices = [];
        Refresh();
    }

    private void FilterSlash()
    {
        if (slash == null) return;
        var editor = Model.Editor;
        if (slash.Query is not { } text) { CloseSlash(); return; }
        string query = text.Replace(" ", "");
        var matches = BlockCommands.Where(item => item.Matches(query) && (item.Style switch
        {
            Kind.Bullet or Kind.Number or Kind.Task => editor.Current.Kind != item.Style,
            Kind.Code => editor.CanFormatBlock && !editor.Current.Content.HasObjects,
            Kind.Quote => editor.CanFormatBlock && !editor.Current.Quoted,
            // 기본 목록에서는 한 행으로 묶고 검색할 때는 종류를 바로 선택하게 한다.
            null when item == AlertGroup => query.Length == 0 && editor.CanSetAlert,
            null when item.Alert != null => query.Length != 0 && editor.CanSetAlert,
            // 검색 중인 캐럿은 문단 맨 앞에서 입력한 슬래시와 검색어 뒤에 있다.
            null when item.Id == "Details" => editor.CanWrapInDetails,
            Kind.Rule => editor.CanInsertRule,
            not null => editor.CanFormatBlock && editor.Current.Kind != item.Style,
            // 메뉴가 열리는 위치에서는 표도 삽입할 수 있다. '표'를 조합하는 중에도 항목을 유지한다.
            null => true
        }))
        // /$에서는 인라인 수식을 먼저 보여 주되, /수식이나 빈 검색은 기존 순서를 유지한다.
        .OrderByDescending(item => query.Length != 0 && item.CompactShortcut.Equals(query, StringComparison.OrdinalIgnoreCase))
        .ToArray();
        // '제목'을 입력하는 중간의 '제모'처럼 아직 완성되지 않은 글자로 메뉴를 닫지 않는다.
        if (matches.Length == 0)
        {
            if (editor.Composition == null) CloseSlash();
            return;
        }
        int index = InAlertSubmenu ? Array.IndexOf(matches, AlertGroup) : 0;
        choices = matches;
        HighlightSlash(Math.Max(0, index));
    }

    private void HighlightSlash(int index)
    {
        highlighted = (index + choices.Length) % choices.Length;
        Refresh();
        RevealMenuItem("SlashMenu", "Slash" + choices[highlighted].Id);
    }

    private void RevealMenuItem(string menu, string option)
    {
        Root!.RequestAfterLayout(() =>
        {
            if (Find(menu) is not { ScrollController: { } scroll } box || Find(option) is not { } item) return;
            var view = box.GetBoundingClientRect();
            var row = item.GetBoundingClientRect();
            float delta = Math.Min(0, row.Top - view.Top - 7) + Math.Max(0, row.Bottom - view.Bottom + 7);
            if (delta != 0) scroll.JumpTo(0, scroll.OffsetY + delta);
        });
    }

    private bool SlashKey(KeyEvent e)
    {
        if (choices.Length == 0) return false;
        if (e.Modifiers == KeyModifiers.None)
        {
            switch (e.PhysicalKey)
            {
                case PhysicalKey.ArrowDown: HighlightSlash(highlighted + 1); return true;
                case PhysicalKey.ArrowUp: HighlightSlash(highlighted - 1); return true;
                case PhysicalKey.ArrowLeft when InAlertSubmenu: FilterSlash(); return true;
                case PhysicalKey.ArrowRight when choices[highlighted] == AlertGroup:
                case PhysicalKey.Enter or PhysicalKey.NumpadEnter: ChooseSlash(choices[highlighted]); return true;
                case PhysicalKey.Escape: CloseSlash(); return true;
            }
        }
        if (e.HasPrimaryModifier || e.PhysicalKey is PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight or
            PhysicalKey.Home or PhysicalKey.End or PhysicalKey.PageDown or PhysicalKey.PageUp or PhysicalKey.Tab or
            PhysicalKey.Delete or PhysicalKey.Enter or PhysicalKey.NumpadEnter) CloseSlash();
        return false;
    }

    private void ChooseSlash(SlashItem item)
    {
        if (slash is not { } input || Model.Busy) return;
        if (item == AlertGroup)
        {
            // 종류를 고를 때까지 본문과 슬래시 입력 기록을 그대로 둔다.
            choices = AlertCommands;
            HighlightSlash(0);
            return;
        }
        CloseSlash();
        Model.Edit(() =>
        {
            if (!input.Complete(item.Style)) return;
            if (item.Alert != null) Model.Editor.SetAlert(Model.Editor.Row, item.Alert.Kind);
            else if (item.Style == null)
            {
                // 검색어와 한글 조합을 정리한 실제 삽입 위치에서 도구 모음과 같은 명령을 실행한다.
                var command = Insertion(item.Id);
                if (command.Enabled) command.Run();
            }
        });
    }

    private Node SlashMenu()
    {
        // 검색어 길이에 따라 메뉴가 따라 움직이지 않도록 처음 입력한 슬래시를 기준으로 배치한다.
        var caret = Surface.GetTextBounds(Model.Editor.Doc.Start(Model.Editor.Row)).Offset(Surface.Bounds.X, Surface.Bounds.Y);
        var size = Root!.ViewportSize;
        const float width = 264, gap = 6, rowHeight = 32;
        float above = caret.Top - gap - 4, below = size.Height - caret.Bottom - gap - 4;
        float visible = MathF.Floor((Math.Max(above, below) - 14) / rowHeight);
        float height = Math.Min(choices.Length, visible) * rowHeight + 14;
        float x = Math.Clamp(caret.Left, 8, size.Width - width - 8);
        float y = below >= height ? caret.Bottom + gap : caret.Top - height - gap;
        var menu = new Div
        {
            Id = "SlashMenu", Key = "SlashMenu", Ref = RefFor("SlashMenu"), Class = "popup slash-menu",
            AriaLabel = InAlertSubmenu ? "알림 종류" : "블록 삽입",
            Style = FormattableString.Invariant($"left:{x}px;top:{y}px;width:{width}px;height:{height}px;")
        };
        for (int i = 0; i < choices.Length; i++)
        {
            var item = choices[i];
            string id = "Slash" + item.Id;
            var button = new Button
            {
                Id = id, Key = id, Ref = RefFor(id), TabIndex = -1, AriaLabel = item.Title,
                Class = i == highlighted ? "slash-item linked" : "slash-item",
                OnPointerDown = e => e.PreventDefault(),
                OnClick = _ => ChooseSlash(item)
            };
            var icon = Box("slash-icon");
            if (item.Alert != null) icon.Children.Add(new AwAUI.UI.Svg(item.Alert.Icon) { Width = 16, Height = 16 });
            else if (Icons.TryGetValue(item.Id + "Button", out var glyph))
                icon.Children.Add(new AwAUI.UI.Svg(glyph) { Width = 19, Height = 19 });
            else icon.Children.Add(item.Id);
            button.Children.Add(icon);
            button.Children.Add(Box("grow", item == AlertGroup ? $"{item.Title} ›" : item.Title));
            if (item.Shortcut.Length != 0) button.Children.Add(Box("small", item.Shortcut));
            menu.Children.Add(button);
        }
        return menu;
    }
}
