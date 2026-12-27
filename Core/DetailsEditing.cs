namespace Oonmo;

public sealed partial class Editor
{
    public bool CanWrapInDetails => !SourceMode && Current is { Leaf: Kind.Body, Kind: not Kind.Task };
    public bool CanInsertDetails => CanWrapInDetails && !HasSelection && Caret == Doc.Start(Row);
    public bool CanExitDetails => !SourceMode && !HasSelection &&
        Current is { Kind: Kind.Summary or Kind.Body, Path: [.., { Kind: ContainerKind.Details }] };

    public void InsertDetails()
    {
        if (!CanInsertDetails || Composition != null) return;
        var body = Current;
        var heading = new Block(Kind.Summary, Rich.Plain(""), body.Length == 0 ? body.Eol : ParagraphGap)
        {
            Path = body.Path.Add(PathStep.DetailsStart(new(false)))
        };
        // 기존 문단은 서식과 함께 제목 아래로 옮긴다.
        var doc = body.Length == 0 ? Doc.Change(Row, 1, heading) :
            Doc.Change(Row, 1, heading, body with { Path = heading.Path.Continued(), Margins = [], OriginalPrefix = null });
        Apply(new(doc, Caret, Caret));
    }

    public void ToggleDetailsOpen(int index)
    {
        if (Composition != null || SourceMode || (uint)index >= Doc.Blocks.Count) return;
        var b = Doc.Blocks[index];
        if (b.Details is not { } info) return;
        var step = PathStep.DetailsStart(Markdown.ToggleOpen(info));
        Apply(Snapshot with { Doc = Doc.Change(index, 1, b with { Path = b.Path.SetItem(b.Path.Length - 1, step) }) });
    }

    // 제목만 편집하거나 빈 제목 뒤의 줄바꿈부터 선택한 경우는 기존 제목을 남긴다.
    private bool SelectsWholeDetails(int first, int from, int last, int to) =>
        first < last && from == 0 && Doc.Blocks[first] is { Leaf: Kind.Summary, Length: > 0 } title &&
        to == Doc.Blocks[last].Length && Doc.ContainerEnd(first, title.Path.Length - 1) == last + 1;

    private void UnwrapDetails()
    {
        int first = Row, level = Current.Path.Length - 1;
        var blocks = Doc.Blocks.GetRange(first, Doc.ContainerEnd(first, level) - first).ToBuilder();
        blocks[0] = blocks[0].As(Kind.Body);
        for (int i = 1; i < blocks.Count; i++)
            blocks[i] = blocks[i] with { Path = blocks[i].Path.RemoveAt(level) };
        Apply(new(Doc.Change(first, blocks.Count, blocks), Caret, Caret));
    }

    private bool EnterDetails(bool after, bool lineBreak)
    {
        if (!CanExitDetails) return false;
        var b = Current;
        int level = b.Path.Length - 1, row = Row;
        bool last = row + 1 == Doc.Blocks.Count || Doc.Blocks[row + 1].Path.Shared() <= level;
        if (after)
        {
            int tail = Doc.ContainerEnd(row, level) - 1;
            var end = Doc.Blocks[tail];
            var outside = new Block(Kind.Body, Rich.Plain(""), end.Eol) { Path = b.Path[..level].Continued() };
            int at = Doc.Start(tail) + end.Length + 1;
            Apply(new(Doc.Change(tail, 1, end with { Eol = ParagraphGap }, outside), at, at));
            return true;
        }
        if (b.Kind == Kind.Summary)
        {
            if (!last && Caret == Doc.Start(row) + b.Length) Move(Doc.Start(row + 1));
            else Apply(Replace("\n"));
            return true;
        }
        // 마지막 빈 문단에서 한 번 더 Enter를 누르면 한 단계 밖에서 계속 쓴다.
        if (!lineBreak && last && b is { Leaf: Kind.Body, Length: 0 })
        {
            Apply(new(Doc.Change(row, 1, b with { Path = b.Path[..level] }), Caret, Caret));
            return true;
        }
        return false;
    }
}
