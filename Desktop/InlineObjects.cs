using AwAUI.Graphics.Text;

namespace Oonmo;

public sealed partial class EditorSurface
{
    // GitHub에서 보이지 않는 주석과 참조 정의를 인라인 코드와 구분한다.
    private static readonly Color LabelFill = C("DEE7E3"), SelectedLabelFill = C("A4B9B0");
    private static readonly Color LabelInk = C("546A61"), SelectedLabelInk = C("33483F");

    private sealed record ObjectRun(int Offset, FigureSlot? Slot = null, TextLayout? Caption = null);
    private sealed record PlacedObject(ObjectRun Run, Rect Bounds);

    // 자리표시자 하나가 본문의 이미지 한 글자에 대응한다.
    private ObjectRun AddImage(ParagraphBuilder builder, Block block, int at, DocumentImage image, float width)
    {
        var key = ImageKey(image);
        if (!images.TryGetValue(key, out var slot))
        {
            images.Add(key, slot = new());
            if (!Model.LoadRemoteImages && ImageStore.RemoteUri(image) != null)
                slot.Error = ImageStore.FailureMessage(image, Model.RemoteImages);
        }
        float w = Math.Min(width, DisplayWidth(block, at, image, slot));
        var size = slot.Ratio > 0 ? new Size(w, MathF.Ceiling(w * slot.Ratio))
            : block.IsImageParagraph ? new Size(width, slot.Error == null ? 62 : 72)
            : new Size(Math.Min(width, Math.Clamp(34 + image.Alt.Length * 13, 90, 240)), 24);
        builder.AddPlaceholder(new PlaceholderStyle(size.Width, size.Height, PlaceholderAlignment.Baseline, size.Height));
        return new(at, slot);
    }

    private ObjectRun AddLabel(ParagraphBuilder builder, int at, MarkdownLabel label, float width, float em)
    {
        if (label.Formula is { } tex)
        {
            var slot = FormulaSlot(tex, false);
            var size = new Size(Math.Min(width, slot.Error == null ? 42 : 82), 20);
            float offset = 16;
            if (slot.Formula is { } math) (size, offset, _) = math.Inline(width, em);
            builder.AddPlaceholder(new PlaceholderStyle(size.Width, size.Height, PlaceholderAlignment.Baseline, offset));
            return new(at, slot);
        }
        bool note = label.FootnoteId != null;
        bool numbered = label.FootnoteNumber > 0;
        var caption = Engine.CreateLayout(label.Caption, new ParagraphStyle
        {
            TextStyle = new() { FontFamilies = Fonts, FontSize = numbered ? 12 : note ? 16 : 13,
                Color = numbered ? LinkInk : note ? BodyInk : LabelInk },
            WhiteSpace = WhiteSpace.Pre
        }, 16384);
        float w = Math.Min(width, MathF.Ceiling(caption.Width) + (note ? 2 : 16));
        builder.AddPlaceholder(new PlaceholderStyle(w, 20, PlaceholderAlignment.Baseline, numbered ? 19 : 16));
        return new(at, Caption: caption);
    }

    private int? ObjectAt(Point point)
    {
        EnsureRows();
        if (!viewport.Contains(point)) return null;
        var row = NearestRow(point);
        return row.Start + row.ObjectAt(point);
    }

    private void DrawObjects(Row row, bool selectedTable)
    {
        foreach (var (run, bounds) in row.Entry.Objects)
        {
            var rect = bounds.Offset(row.X, row.Y);
            if (!rect.Intersects(viewport) || row.TableClip is { } clip && !rect.Intersects(clip)) continue;
            int at = row.Start + run.Offset;
            bool selected = Editor.Start <= at && at < Editor.End;
            if (run.Caption is { } caption)
            {
                if (row.Block.Content.Styles[run.Offset].Label?.FootnoteId != null)
                {
                    if (selected) Fill(rect, SelectionColor);
                    using (Clip(rect))
                        caption.Paint(dc, new Point(rect.X + 1, MathF.Round(rect.Center.Y - caption.Height / 2)));
                    continue;
                }
                Round(rect, 5, selected ? SelectedLabelFill : LabelFill);
                using (Clip(rect))
                    caption.Paint(dc, new Point(rect.X + 8, MathF.Round(rect.Center.Y - caption.Height / 2)),
                        colorOverride: selected ? SelectedLabelInk : null);
                if (selected) dc.StrokeRoundRect(new(rect, 5), SelectionColor, new(2));
                continue;
            }
            var slot = run.Slot!;
            var ink = row.Block.Content.Styles[run.Offset];
            if (ink.Label?.Formula is { } tex)
            {
                LoadFormula(tex, false, slot);
                if (slot.Formula is { } math)
                {
                    float top = math.Inline(rect.Width, SizeFor(row.Block)).Top;
                    var size = math.Fit(rect.Width - 4, SizeFor(row.Block));
                    var glyphs = new Rect(rect.X + 2, rect.Y + top, size.Width, size.Height);
                    // 글자에 테두리가 닿지 않게 그릴 때만 위아래 여백을 확보한다.
                    rect = new Rect(rect.X, glyphs.Top - 2, rect.Width, glyphs.Height + 4);
                    if (selectedTable) Round(rect, 4, row.StripeRow ? MutedFill : Paper);
                    math.Svg.Draw(dc, glyphs);
                }
                else using (Clip(rect))
                {
                    Round(rect, 4, LabelFill);
                    Label(slot.Error == null ? "수식" : "수식 오류", rect.Left + 6, rect.Center.Y, 13, CodeInk);
                }
                if (selected) SelectionBorder(rect, 4);
                continue;
            }
            var image = ink.Image!;
            if (slot.Gif is { } gif) ShowGif(slot, image, gif);
            if (slot.Svg != null && resize == null)
            {
                // 여러 위치에 같은 SVG가 있으면 가장 큰 표시 크기 한 번만 그린다.
                int pixels = (int)MathF.Ceiling(rect.Width * scale);
                svgWidths[slot] = Math.Max(pixels, svgWidths.GetValueOrDefault(slot));
            }
            if (slot.Image == null)
            {
                if (slot.Pending == null && slot.Error == null) LoadFigure(row.Block, slot, image);
                using (Clip(rect))
                {
                    Round(rect, 5, C("F0F5F3"));
                    if (row.Block.IsImageParagraph)
                    {
                        Label(slot.Error ?? "이미지를 불러오는 중…", rect.X + 12, rect.Y + 19, 13, CodeInk, true);
                        Label(image.Alt, rect.X + 12, rect.Y + 46, 15, BodyInk);
                    }
                    else Label(image.Alt.Length > 0 ? image.Alt : "이미지", rect.X + 8, rect.Center.Y, 13, CodeInk);
                }
            }
            else dc.DrawImage(slot.Image, rect);
            if (selected) SelectionBorder(rect, 4);
            else if (slot.Image == null) dc.StrokeRoundRect(new(rect, 4), Border, new(1));
            if (ink.DisplayLink != null) Line(rect.Left, rect.Bottom + 1, rect.Right, rect.Bottom + 1, Accent);
        }
    }
}
