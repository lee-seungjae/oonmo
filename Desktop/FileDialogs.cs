namespace Oonmo;

internal sealed partial class RelativeLinkDialog(int count) : WindowView("다른 이름으로 저장", 500, 190, 480, 190)
{
    protected override void Opened() => Find("CancelButton")?.Focus();
    protected override Node Build() => new Div
    {
        Class = "root dialog",
        OnKeyDownCapture = e => { if (e.PhysicalKey == PhysicalKey.Escape) { Handled(e); Window.Close(false); } },
        Children =
        {
            Box("title", "다른 폴더에 저장할까요?"),
            Label("LinkWarning", $"상대 링크 {count:N0}개가 끊기거나 다른 문서로 연결될 수 있습니다."),
            Box("small", "링크 주소는 그대로 유지됩니다."),
            Box("grow"),
            Box("row", Box("grow"), ActionButton("CancelButton", "취소", () => Window.Close(false)),
                ActionButton("SaveButton", "저장", () => Window.Close(true), css: "primary"))
        }
    };
}

internal sealed partial class DiscardDialog() : WindowView("저장하지 않은 변경 사항", 380, 144, 350, 144)
{
    protected override void Opened() => Find("CancelButton")?.Focus();
    protected override Node Build() => new Div
    {
        Class = "root dialog",
        OnKeyDownCapture = e => { if (e.PhysicalKey == PhysicalKey.Escape) { Handled(e); Window.Close(false); } },
        Children =
        {
            Box("title", "저장하지 않은 변경 사항을 버릴까요?"),
            Box("grow"),
            Box("row", Box("grow"), ActionButton("CancelButton", "취소", () => Window.Close(false)),
                ActionButton("DiscardButton", "버리기", () => Window.Close(true)))
        }
    };
}

internal sealed partial class RecoveryDialog(IReadOnlyList<RecoveryItem> items) : WindowView("문서 복구", 530, 425, 480, 290)
{
    private readonly List<RecoveryItem> drafts = [.. items];
    private int selected;
    private bool deleting;
    private string notice = "";

    protected override void Opened() => Find("OpenButton")?.Focus();

    private void Select(int index)
    {
        selected = index;
        notice = "";
        deleting = false;
        Refresh();
    }

    private void Remove()
    {
        if (!deleting)
        {
            deleting = true;
            notice = "선택한 복구본을 삭제하면 되돌릴 수 없습니다.";
            Find("LaterButton")?.Focus();
            Refresh();
            return;
        }
        try
        {
            using var file = new RecoveryFile(drafts[selected].Path);
            file.Discard();
            drafts.RemoveAt(selected);
            if (drafts.Count == 0) Window.Close();
            else Select(0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            notice = "복구본을 삭제할 수 없습니다. 다른 창에서 사용 중인지 확인해 주세요.";
            Refresh();
        }
    }

    protected override Node Build()
    {
        var list = new Div { Id = "Drafts", Class = "grow column", Style = "overflow-y:auto;" };
        for (int i = 0; i < drafts.Count; i++)
        {
            int index = i;
            var draft = drafts[i];
            var item = ActionButton("Draft" + i, "", () => Select(index), picked: selected == i);
            item.Style = "height:54px;flex:none;flex-direction:column;align-items:stretch;";
            item.Children.Add(Box("ellipsis", draft.Name));
            item.Children.Add(Box("small ellipsis", draft.Details));
            list.Children.Add(item);
        }
        return new Div
        {
            Class = "root dialog",
            OnKeyDownCapture = e => { if (e.PhysicalKey == PhysicalKey.Escape) { Handled(e); Window.Close(); } },
            Children =
            {
                Box("title", "저장하지 못한 문서가 있습니다"),
                Box("small", "선택한 문서를 복구본으로 엽니다. 원본 파일은 그대로 유지됩니다."), list,
                Label("Notice", notice, "error"),
                Box("row", ActionButton("RemoveButton", deleting ? "삭제 확인" : "복구본 삭제", Remove), Box("grow"),
                    ActionButton("LaterButton", "나중에", () => Window.Close()),
                    ActionButton("OpenButton", "복구본 열기", () => Window.Close(drafts[selected]), css: "primary"))
            }
        };
    }
}
