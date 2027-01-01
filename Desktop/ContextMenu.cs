namespace Oonmo;

internal sealed partial class MainWindow
{
    private Rect contextAnchor;
    private string? contextLink;

    private sealed record ContextItem(string Id, string Text, Action Run,
        bool Enabled = true, bool Picked = false, bool SeparatorBefore = false, string? Shortcut = null);

    private void ShowContextMenu(Point point, string? link)
    {
        contextAnchor = new Rect(point.X, point.Y, 0, 0);
        contextLink = link;
        OpenPanel("ContextMenu", Model.Editor.HasSelection ? "ContextCut" : "ContextPaste");
    }

    private List<ContextItem> ContextItems()
    {
        var editor = Model.Editor;
        bool selection = editor.HasSelection;
        void Run(Action action) { Dismiss(); action(); }
        var items = new List<ContextItem>
        {
            new("ContextCut", "잘라내기", () => Run(() => Model.Copy(cut: true)), selection,
                Shortcut: ShortcutLabel.Primary("X")),
            new("ContextCopy", "복사", () => Run(() => Model.Copy(cut: false)), selection,
                Shortcut: ShortcutLabel.Primary("C")),
            new("ContextPaste", "붙여넣기", () => Run(() => Model.Paste(false)),
                Shortcut: ShortcutLabel.Primary("V")),
            new("ContextSelectAll", "전체 선택", () => Run(() => editor.Select(0, Surface.Length)),
                Shortcut: ShortcutLabel.Primary("A")),
            new("ContextBold", "굵게", () => Run(() => Model.Toggle(Mark.Bold)), Model.CanFormatInline,
                Model.Bold, SeparatorBefore: true, Shortcut: ShortcutLabel.Primary("B")),
            new("ContextItalic", "기울임", () => Run(() => Model.Toggle(Mark.Italic)),
                Model.CanFormatInline, Model.Italic, Shortcut: ShortcutLabel.Primary("I")),
        };
        if (contextLink != null)
        {
            string link = contextLink;
            items.Add(new("ContextOpenLink", "링크 열기", () => Run(() => Model.OpenLink(link)),
                SeparatorBefore: true));
            items.Add(new("ContextEditLink", "링크 편집", () => Run(Model.EditLink), Model.CanEditLink,
                Shortcut: ShortcutLabel.Primary("K")));
        }
        else
            items.Add(new("ContextEditLink", Model.LinkAction ?? "링크 삽입", () => Run(Model.EditLink),
                Model.CanEditLink, SeparatorBefore: true, Shortcut: ShortcutLabel.Primary("K")));
        if (Model.InTable)
            items.Add(new("ContextTable", "표 편집", ShowTableTools));
        if (editor.SelectedImage != null)
            items.Add(new("ContextImage", "이미지 편집", () => Run(Model.ImageCommand)));
        if (editor.SelectedLabel != null)
            items.Add(new("ContextLabel", "라벨 편집", () => Run(() =>
            {
                if (editor.SelectedLabel?.Formula != null) ShowFormula(false);
                else Model.EditLabel((label, apply) => Dialog<bool>(new LabelDialog(label, apply)));
            })));
        if (editor.Current.IsFigure)
            items.Add(new("ContextFigure", editor.Current.IsMath ? "수식 편집" : "다이어그램 편집",
                () => Run(() =>
                {
                    if (editor.Current.IsMath) ShowFormula(true);
                    else ShowDiagram();
                })));
        return items;
    }

    private void ContextMenu(Div box)
    {
        box.Class = "popup menu";
        foreach (var item in ContextItems())
        {
            if (item.SeparatorBefore) box.Children.Add(Box("menu-rule"));
            var button = ActionButton(item.Id, "", item.Run, item.Enabled, "slash-item", item.Picked);
            button.AriaLabel = item.Shortcut == null ? item.Text : $"{item.Text} {item.Shortcut}";
            button.Children.Add(Box("menu-label", item.Text));
            if (item.Shortcut != null) button.Children.Add(Box("menu-shortcut", item.Shortcut));
            box.Children.Add(button);
        }
    }

    private bool ContextMenuKey(KeyEvent e)
    {
        if (e.PhysicalKey is not (PhysicalKey.ArrowUp or PhysicalKey.ArrowDown)) return false;
        var ids = ContextItems().Where(item => item.Enabled).Select(item => item.Id).ToList();
        if (ids.Count == 0) return false;
        int current = ids.FindIndex(id => Find(id)?.IsFocused == true);
        int delta = e.PhysicalKey == PhysicalKey.ArrowUp ? -1 : 1;
        int next = current < 0 ? 0 : (current + delta + ids.Count) % ids.Count;
        Find(ids[next])?.Focus();
        return true;
    }
}
