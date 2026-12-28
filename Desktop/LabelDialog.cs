namespace Oonmo;

internal sealed partial class LabelDialog(MarkdownLabel label, Action<string> apply)
    : WindowView(label.FootnoteId != null ? "각주 참조 편집" : label.IsDefinition ? "참조 정의 편집" : "주석 편집", 560, 320, 400, 240)
{
    private string text = label.EditText.ReplaceLineEndings("\n");
    private string error = "";

    protected override void Opened() => Field("SourceBox")?.Focus();

    private void Apply()
    {
        if (Composing) return;
        try { apply(text); }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            Refresh();
            Field("SourceBox")?.Focus();
            return;
        }
        Window.Close(true);
    }

    private void Shortcut(KeyEvent e)
    {
        if (Composing) return;
        if (e.PhysicalKey == PhysicalKey.Escape) { Handled(e); Window.Close(); }
        else if (e.HasPrimaryModifier && e.PhysicalKey == PhysicalKey.Enter) { Handled(e); Apply(); }
    }

    protected override Node Build()
    {
        var panel = new Div { Class = "root dialog", OnKeyDownCapture = Shortcut };
        panel.Children.Add(Box("small", label.FootnoteId != null ? "연결할 각주 이름을 입력하세요. 예를 들어 [^a]의 이름은 a입니다." : label.IsDefinition
            ? "[이름]: 주소 형식으로 입력하세요. 이름을 바꾸면 기존 참조가 끊길 수 있습니다."
            : "주석 내용만 입력하세요. <!-- 와 -->는 자동으로 붙습니다."));
        var input = Edit("SourceBox", text, label.FootnoteId != null ? "각주 이름" : label.IsDefinition ? "참조 정의" : "주석 내용", value =>
        {
            text = value;
            if (error.Length > 0) { error = ""; Refresh(); }
        }, multiline: label.FootnoteId == null);
        input.Class = "grow";
        input.Style = "font:15px Consolas,Menlo,monospace;line-height:1.55;white-space:pre-wrap;";
        panel.Children.Add(input);
        if (error.Length > 0) panel.Children.Add(Label("LabelError", error, "error"));
        panel.Children.Add(Box("row", Box("grow"), ActionButton("Cancel", "취소", () => Window.Close()),
            ActionButton("ApplyButton", "적용", Apply, true, "primary")));
        return panel;
    }
}
