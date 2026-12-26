namespace Oonmo;

public sealed partial class EditorSurface
{
    private const float SummaryMarkerWidth = 16;
    private static readonly VectorPath SummaryMarker = new PathBuilder()
        .MoveTo(0, -4).LineTo(11, -4).LineTo(5.5f, 5).Close().ToPath();
    private readonly List<(int Start, int End, float PageLeft)> summaries = [];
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
        foreach (var (i, _, _) in summaries)
        {
            if (OverSummary(rows[i], previous) == OverSummary(rows[i], point)) continue;
            InvalidateVisual();
            break;
        }
    }

    private bool ContainsCaret(Row first, Row last) => IsFocused && !Editor.HasSelection &&
        Editor.Caret >= first.Start && Editor.Caret <= last.Start + last.Block.Length;

    private bool ShowDetailsOption(Row row) => OverSummary(row, detailsPointer) || ContainsCaret(row, row);

    private int? DetailsOptionAt(Point point)
    {
        EnsureRows();
        if (!viewport.Contains(point)) return null;
        foreach (var (i, _, _) in summaries)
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
        (int Start, int End, float PageLeft)? hovered = null, current = null;
        foreach (var section in summaries)
        {
            var row = rows[section.Start];
            if (row.Y > viewport.Bottom) break;
            // 제목이 화면 밖에 있어도 본문을 편집하는 동안에는 범위가 보여야 한다.
            if (ContainsCaret(row, rows[section.End - 1])) current = section;
            if (row.Bottom < viewport.Top) continue;
            if (OverSummary(row, detailsPointer)) hovered = section;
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

        // 중첩된 경우 가장 안쪽 범위를 표시하고, 제목을 가리키면 해당 범위를 우선한다.
        if ((hovered ?? current) is { } active)
            DrawDetailsGuide(active.Start, active.End, active.PageLeft);
    }

    private void DrawDetailsGuide(int start, int end, float pageLeft)
    {
        var last = rows[end - 1];
        float bottom = last.Table is { } table && pans.TryGetValue(table.Start, out var pan)
            ? pan.Track(scroll).Bottom : last.OuterBottom;
        float gap = end < rows.Count ? rows[end].OuterTop - bottom : 16;
        float foot = MathF.Round(bottom + Math.Clamp(gap / 2, 0, 6));
        if (foot < viewport.Top) return;

        // 문서 여백에만 그려 인용선이나 목록의 글머리표와 겹치지 않게 한다.
        float x = pageLeft - 14, top = MathF.Round(rows[start].MarkerY);
        var color = C("74ACA3");
        Round(new(x, top, 2, foot - top + 1), 1, color);
        Round(new(x, foot - 1, 10, 2), 1, color);
    }
}
