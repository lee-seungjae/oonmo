using AwAUI.Graphics.Text;

namespace Oonmo;

public sealed partial class EditorSurface
{
    private static Color C(string hex) => Color.Parse("#" + hex);
    private static readonly Color InkColor = C("202D31"), Accent = C("127669"),
        Border = C("E1E7E5"), Paper = C("FFFFFF"), MatchColor = C("FFE6A1"), SelectionColor = C("BCE6DA");
    // 운영체제에 따라 ↩가 컬러 이모지로 대체되지 않게 한다.
    private static readonly AwAUI.Svg.SvgDocument ReturnArrow = AwAUI.Svg.SvgDocument.Parse(
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16"><path d="M5.5 5L2 8.5L5.5 12M2 8.5H10Q14 8.5 14 4.5V3" stroke="#0969DA" fill="none" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>""");
    private DrawingContext dc = null!;
    private void Fill(Rect rect, Color color) => dc.FillRect(rect, color);
    private void Round(Rect box, float radius, Color color) => dc.FillRoundRect(new(box, radius), color);
    private void SelectionBorder(Rect box, float radius) => dc.StrokeRoundRect(new(box, radius), Accent, new(2));
    private void Line(float x1, float y1, float x2, float y2, Color color, float width = 1) =>
        dc.DrawLine(new(x1, y1), new(x2, y2), color, new(width));
    private void Bullet(float x, float y, int depth)
    {
        if (depth == 1) dc.FillCircle(new(x, y), 3, BodyInk);
        else if (depth == 2) dc.StrokeRoundRect(new(new Rect(x - 2.5f, y - 2.5f, 5, 5), 2.5f), BodyInk, new(1));
        else Fill(new(x - 3, y - 3, 6, 6), BodyInk);
    }
    private void CheckBox(Rect rect, bool done)
    {
        if (!done) dc.StrokeRoundRect(new(rect, 4), C("91A29F"), new(1.5f));
        else
        {
            Round(rect, 4, Accent);
            Line(rect.X + 4, rect.Y + 9, rect.X + 8, rect.Y + 13, Paper, 2);
            Line(rect.X + 7, rect.Y + 13, rect.X + 14, rect.Y + 5, Paper, 2);
        }
    }
    private TextLayout LabelLayout(string text, float size, Color color, bool bold = false) =>
        Engine.CreateLayout(text, new ParagraphStyle
        {
            TextStyle = new() { FontFamilies = Fonts, FontSize = size, Color = color,
                FontWeight = bold ? FontWeight.Bold : FontWeight.Normal },
            WhiteSpace = WhiteSpace.Pre
        }, 16384);

    private void Label(string text, float x, float y, float size, Color color, bool bold = false,
        float rightLimit = float.PositiveInfinity)
    {
        var label = LabelLayout(text, size, color, bold);
        x = Math.Min(x, rightLimit - label.Width);
        label.Paint(dc, new Point(MathF.Round(x), MathF.Round(y - label.Height / 2)));
    }

    private void DrawFootnoteName(Row row, Footnote note)
    {
        using var clip = Clip(new(row.X, row.Y - 21, row.Width, 21));
        float x = row.X, y = row.Y - 11;
        if (note.IsUnused)
        {
            var label = LabelLayout("미사용 각주", 13, LabelInk);
            var box = new Rect(x, y - 10, MathF.Ceiling(label.Width) + 16, 20);
            Round(box, 5, LabelFill);
            label.Paint(dc, new Point(MathF.Round(x + 8), MathF.Round(y - label.Height / 2)));
            x = box.Right + 6;
        }
        Label($"[^{note.Id}]:", x, y, 14, MutedInk);
    }

    private readonly struct SavedClip(DrawingContext context) : IDisposable
    {
        public void Dispose() => context.Restore();
    }

    private SavedClip Clip(Rect bounds)
    {
        dc.Save();
        dc.ClipRect(bounds);
        return new(dc);
    }

    private static Rect AlertTitle(Rect panel, float top, AlertStyle style) =>
        new(panel.X + 20, top + 8, 28 + 9 * style.Title.Length, 24);

    private (int Index, Rect Box)? AlertAt(Point point)
    {
        EnsureRows();
        if (!viewport.Contains(point)) return null;
        foreach (var (start, _, panel, alert) in quotes)
        {
            if (alert == null) continue;
            var title = AlertTitle(panel, rows[start].OuterTop - AlertHeading, alert);
            if (title.Top > point.Y) break;
            if (title.Contains(point)) return (start, title);
        }
        return null;
    }

    private float scale;
    private void Render(DrawingSurfacePaintContext context)
    {
        scale = context.Scale;
        dc = context.DrawingContext;
        dc.Save();
        dc.Translate(context.ContentBox.X, context.ContentBox.Y);
        try
        {
            var box = new Rect(default, Bounds.Size);
            Fill(box, Paper);
            EnsureRows();
            using (Clip(viewport))
            {
                DrawFront();
                DrawDetails();
                foreach (var (start, end, panel, alert) in quotes)
                {
                    float top = rows[start].OuterTop - (alert == null ? 0 : AlertHeading);
                    float bottom = rows[end - 1].OuterBottom + (alert == null ? 0 : AlertBottom);
                    if (bottom < viewport.Top || top > viewport.Bottom) continue;
                    Fill(new(panel.X, top, 4, bottom - top), alert?.Ink ?? RuleColor);
                    if (alert == null) continue;
                    var title = AlertTitle(panel, top, alert);
                    alert.Icon.Draw(dc, new Rect(title.X, title.Center.Y - 8, 16, 16));
                    Label(alert.Title, title.X + 24, title.Center.Y, 16, alert.Ink, bold: true);
                }
                foreach (var (index, marker, x, depth) in markers)
                {
                    var y = rows[index].MarkerY;
                    if (y + 15 < viewport.Top || y - 15 > viewport.Bottom) continue;
                    if (marker.Done is bool done) CheckBox(new(x - 29, y - 9, 18, 18), done);
                    else if (marker.Ordered) Label($"{marker.Number}{marker.Symbol}", x - 18, y, 16, BodyInk, rightLimit: x - 6);
                    else Bullet(x - 15, y, depth);
                }
                if (Editor.SourceMode)
                {
                    sourceCaretLine = Editor.Row;
                    Fill(new(rows[0].X - 13, 0, 1, viewport.Height), HeadingRule);
                }
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (row.Block.Note is { } note && row.OuterBottom > viewport.Top && row.Y - 46 < viewport.Bottom)
                    {
                        if (note.Number == 1)
                        {
                            Fill(new(row.X - 36, row.Y - 43, row.Width + 36, 1), HeadingRule);
                            Label("Footnotes", row.X - 36, row.Y - 21, 14, MutedInk, bold: true);
                        }
                        if (note.Number == 0) DrawFootnoteName(row, note);
                        else Label($"{note.Number}.", row.X - 18, row.MarkerY, 14, MutedInk, rightLimit: row.X - 6);
                    }
                    if (row.OuterBottom <= viewport.Top || row.OuterTop >= viewport.Bottom) continue;
                    if (Editor.SourceMode) DrawLineNumber(i, row);
                    if (row.TableClip is not { } bounds) DrawRow(row);
                    else using (Clip(bounds)) DrawRow(row);
                }
                for (int i = 0; i < noteReturns.Count; i++)
                {
                    var bounds = FootnoteReturnBounds(i);
                    if (!bounds.Intersects(viewport)) continue;
                    ReturnArrow.Draw(dc, new Rect(bounds.X + 2, bounds.Center.Y - 7, 15, 15));
                    int occurrence = noteReturns[i].Index + 1;
                    if (occurrence > 1) Label(occurrence.ToString(), bounds.X + 17, bounds.Center.Y - 4, 10, LinkInk);
                }
                foreach (int i in codePanels) DrawCopyButton(i);
                foreach (var (slot, width) in svgWidths) RedrawSvg(slot, width);
                svgWidths.Clear();
                PauseHiddenGifs();
                DrawTableBars();
                using var selectionClip = Clip(rows[Editor.Row].TableClip ?? viewport);
                if (Editor.Current.Cell != null && IsFocused && !TableSelected(rows[Editor.Row]))
                    dc.StrokeRect(rows[Editor.Row].CellBox, Accent, new(1.5f));
                DrawResizeHandle();
                if (!Editor.SourceMode && Editor.Doc.Text == "" && Editor.Current.Kind == Kind.Body)
                    Label("여기에 글을 써 보세요", rows[0].X + 3, rows[0].Y + 12, 16, C("A1ABA8"));
                if (IsFocused && !Editor.HasSelection)
                {
                    var caret = GetCaretRect();
                    Fill(new(caret.X, caret.Top + 2, 1.8f, Math.Max(14, caret.Height - 4)), Accent);
                }
            }
        }
        finally { dc.Restore(); dc = null!; }
    }

    private void DrawRow(Row r)
    {
        if (r.Figure is { } figure)
        {
            DrawFigure(r, figure);
            return;
        }
        var b = r.Block;
        bool selectedTable = TableSelected(r);
        float x = r.X, y = r.Y;
        switch (b.Kind)
        {
            case Kind.Cell:
                DrawCell(r, selectedTable);
                break;
            case Kind.Code:
                Round(new(x - CodePadding, r.OuterTop, r.Width + 2 * CodePadding, r.OuterBottom - r.OuterTop), 6, MutedFill);
                break;
            case Kind.H1:
            case Kind.H2:
                Fill(new(x, MathF.Round(r.OuterBottom - 1), r.Width, 1), HeadingRule);
                break;
            case Kind.Rule:
                Fill(new(x, MathF.Round(r.Box.Center.Y), r.Width, 1), RuleColor);
                break;
        }
        r.Entry.Inline?.DrawBackgrounds(dc, r.Layout, new Point(x, y));
        if (Model.Search.Results is { } results)
        {
            var matches = results.Matches;
            for (int i = results.FirstAtOrAfter(r.Start); i < matches.Length && matches[i].Start < r.Start + b.Length; i++)
                foreach (var box in r.Boxes(matches[i].Start, matches[i].End)) Fill(box, MatchColor);
        }
        if (Editor.HasSelection && !selectedTable)
        {
            // 글자는 기존 줄 배치대로 칠하고 인라인 수식 한 글자만 건너뛴다.
            int from = Editor.Start;
            foreach (var (run, _) in r.Entry.Objects)
            {
                int at = r.Start + run.Offset;
                if (at >= Editor.End) break;
                if (at < from || b.Content.Styles[run.Offset].Label?.Formula == null) continue;
                foreach (var box in r.Boxes(from, at)) Fill(box, SelectionColor);
                from = at + 1;
            }
            foreach (var box in r.Boxes(from, Editor.End)) Fill(box, SelectionColor);
            if (Editor.Start <= r.Start + b.Length && Editor.End > r.Start + b.Length)
            {
                var last = r.Caret(r.Start + b.Length);
                Fill(new(last.X, last.Y, 6, last.Height), SelectionColor);
            }
        }
        r.Layout.Paint(dc, new Point(x, y));
        DrawObjects(r, selectedTable);
        if (Editor.Composition is { } c)
            foreach (var box in r.Boxes(c.Start, c.End)) Line(box.Left, box.Bottom - 2, box.Right, box.Bottom - 2, Accent);
    }
}
