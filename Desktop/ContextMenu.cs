namespace Oonmo;

internal sealed partial class MainWindow
{
    private Rect contextAnchor;
    private string? contextLink;

    private sealed record ContextItem(string Id, string Text, Action Run,
        bool Enabled = true, bool Picked = false, bool SeparatorBefore = false);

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
            new("ContextCut", $"잘라내기   {ShortcutLabel.Primary("X")}",
                () => Run(() => Model.Copy(cut: true)), selection),
            new("ContextCopy", $"복사   {ShortcutLabel.Primary("C")}",
                () => Run(() => Model.Copy(cut: false)), selection),
            new("ContextPaste", $"붙여넣기   {ShortcutLabel.Primary("V")}",
                () => Run(() => Model.Paste(false))),
            new("ContextSelectAll", $"전체 선택   {ShortcutLabel.Primary("A")}",
                () => Run(() => editor.Select(0, Surface.Length))),
            new("ContextBold", $"굵게   {ShortcutLabel.Primary("B")}",
                () => Run(() => Model.Toggle(Mark.Bold)), Model.CanFormatInline, Model.Bold,
                SeparatorBefore: true),
            new("ContextItalic", $"기울임   {ShortcutLabel.Primary("I")}",
                () => Run(() => Model.Toggle(Mark.Italic)), Model.CanFormatInline, Model.Italic),
        };
        if (contextLink != null)
        {
            string link = contextLink;
            items.Add(new("ContextOpenLink", "링크 열기", () => Run(() => Model.OpenLink(link)),
                SeparatorBefore: true));
            items.Add(new("ContextEditLink", $"링크 편집   {ShortcutLabel.Primary("K")}",
                () => Run(Model.EditLink), Model.CanEditLink));
        }
        else
            items.Add(new("ContextEditLink", $"{Model.LinkAction ?? "링크 삽입"}   {ShortcutLabel.Primary("K")}",
                () => Run(Model.EditLink), Model.CanEditLink, SeparatorBefore: true));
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
            box.Children.Add(ActionButton(item.Id, item.Text, item.Run, item.Enabled,
                "slash-item", item.Picked));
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
