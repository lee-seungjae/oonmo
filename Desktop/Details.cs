namespace Oonmo;

public sealed partial class EditorSurface
{
    private const float SummaryMarkerWidth = 16;
    private static readonly VectorPath SummaryMarker = new PathBuilder()
        .MoveTo(0, -4).LineTo(11, -4).LineTo(5.5f, 5).Close().ToPath();
    private readonly List<int> summaries = [];
    private Point? detailsPointer;
    private int? pressedDetails;

    private static float DetailsOptionWidth(float width) => width >= 260 ? 148 : width >= 150 ? 88 : 28;

    private static Rect DetailsOption(Row row)
    {
        float width = DetailsOptionWidth(row.Width);
        return new(row.X + row.Width - width + 6, row.Y, width - 6, row.Layout.GetLine(0).Height);
    }

    private static bool OverSummary(Row row, Point? point) => point is { } p &&
        new Rect(row.X - SummaryMarkerWidth, row.Y, row.Width + SummaryMarkerWidth, row.Height).Contains(p);

    private void HoverDetails(Point? point)
    {
        // 스크롤하거나 문서를 편집해도 현재 포인터 아래의 제목에만 설정을 표시한다.
        var previous = detailsPointer;
        detailsPointer = point;
        if (summaries.Count == 0) return;
        EnsureRows();
        foreach (int i in summaries)
        {
            if (OverSummary(rows[i], previous) == OverSummary(rows[i], point)) continue;
            InvalidateVisual();
            break;
        }
    }

    private bool ShowDetailsOption(Row row) => OverSummary(row, detailsPointer) ||
        IsFocused && !Editor.HasSelection && Editor.Caret >= row.Start && Editor.Caret <= row.Start + row.Block.Length;

    private int? DetailsOptionAt(Point point)
    {
        EnsureRows();
        if (!viewport.Contains(point)) return null;
        foreach (int i in summaries)
        {
            var row = rows[i];
            if (row.Y > point.Y) break;
            if (row.Bottom < point.Y) continue;
            if (DetailsOption(row).Contains(point) && ShowDetailsOption(row)) return i;
        }
        return null;
    }

    private void DrawDetails()
    {
        foreach (int i in summaries)
        {
            var row = rows[i];
            if (row.Y > viewport.Bottom) break;
            if (row.Bottom < viewport.Top) continue;
            dc.Save();
            dc.Translate(row.X - SummaryMarkerWidth, row.MarkerY);
            dc.FillPath(SummaryMarker, row.Block.Quoted ? MutedInk : BodyInk);
            dc.Restore();
            var box = DetailsOption(row);
            if (row.Block.Length == 0)
            {
                using var clip = Clip(new(row.X, row.Y, box.X - row.X - 5, row.Height));
                Label("접기 제목", row.X + 3, row.MarkerY, 16, C("839B96"));
            }
            if (!ShowDetailsOption(row)) continue;
            bool open = row.Block.Details!.Open;
            CheckBox(new(box.X, box.Center.Y - 9, 18, 18), open);
            if (box.Width > 30)
                Label(box.Width > 100 ? "GitHub 기본 펼침" : "기본 펼침", box.X + 25, box.Center.Y, 13, open ? Accent : MutedInk);
        }
    }
}
