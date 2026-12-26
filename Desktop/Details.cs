namespace Oonmo;

public sealed partial class EditorSurface
{
    private const float SummaryPadding = 9;
    private readonly List<(int Start, int End)> sections = [];
    private int? pressedDetails;

    private static float DetailsOptionWidth(float width) => width >= 260 ? 148 : width >= 150 ? 88 : 28;

    private static Rect DetailsOption(Row row)
    {
        float width = DetailsOptionWidth(row.Width);
        return new(row.X + row.Width - width + 6, row.MarkerY - 15, width - 6, 30);
    }

    private int? DetailsOptionAt(Point point)
    {
        EnsureRows();
        if (!viewport.Contains(point)) return null;
        foreach (var (start, _) in sections)
            if (DetailsOption(rows[start]).Contains(point)) return start;
        return null;
    }

    private void DrawDetails()
    {
        foreach (var (start, end) in sections)
        {
            var row = rows[start];
            float x = row.X - SummaryPadding, bottom = rows[end - 1].OuterBottom;
            if (row.OuterTop > viewport.Bottom || bottom < viewport.Top) continue;
            if (end > start + 1)
                Fill(new(x + 7, row.OuterBottom, 2, bottom - row.OuterBottom), C("D9E8E5"));
            Round(new(x, row.OuterTop, row.Width + 2 * SummaryPadding, row.OuterBottom - row.OuterTop), 6, C("F1F7F6"));
            var box = DetailsOption(row);
            bool open = row.Block.Details!.Open;
            CheckBox(new(box.X, box.Center.Y - 9, 18, 18), open);
            if (box.Width > 30)
                Label(box.Width > 100 ? "GitHub 기본 펼침" : "기본 펼침", box.X + 25, box.Center.Y, 13, open ? Accent : MutedInk);
            if (row.Block.Length == 0)
            {
                using var clip = Clip(new(row.X, row.Y, box.X - row.X - 5, row.Height));
                Label("접기 제목", row.X + 3, row.MarkerY, 16, C("839B96"));
            }
        }
    }
}
