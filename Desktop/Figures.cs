namespace Oonmo;

public sealed partial class EditorSurface
{
    private sealed class FigureSlot : IDisposable
    {
        public CancellationTokenSource? Pending;
        public Bitmap? Image;
        public FormulaPicture? Formula;
        public byte[]? Svg;
        public GifPlayback? Gif;
        public GifPlayback.Position? Resume;
        public int RenderWidth;
        public string? Error;
        public float Ratio;
        public float NaturalWidth = float.PositiveInfinity;
        public void Dispose()
        {
            Pending?.Cancel();
            Pending = null;
            // 화면에서 멀어져 버퍼를 해제할 때도 재생 위치만은 남긴다.
            if (Gif != null) Resume = Gif.Pause();
            Gif = null;
            Image?.Dispose();
            Image = null;
            Svg = null;
        }
    }

    private readonly Dictionary<Block, FigureSlot> figures = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(string Source, bool Display), FigureSlot> formulas = [];
    private readonly Dictionary<DocumentImage, FigureSlot> images = [];
    private readonly Dictionary<FigureSlot, int> svgWidths = [];

    private HashSet<GifPlayback> playingGifs = [], visibleGifs = [];

    // 설명과 표시 너비가 달라도 같은 파일의 그림과 재생 위치는 공유한다.
    private static DocumentImage ImageKey(DocumentImage image) =>
        new("", image.Target) { Directory = image.Directory, Data = image.Data };
    internal IDiagramRenderer DiagramRenderer { get; set; } = new DiagramRenderer();
    internal event Action? DiagramRequested;
    internal bool DarkDiagrams { get; private set; }

    internal void SetDiagramTheme(bool dark)
    {
        if (DarkDiagrams == dark)
        {
            // 미리보기에서 다시 시도한 뒤 원문 변경 없이 적용해도 본문 오류를 복구한다.
            if (!figures.TryGetValue(Editor.Current, out var current) || current.Error == null) return;
            current.Dispose();
            figures.Remove(Editor.Current);
        }
        else
        {
            DarkDiagrams = dark;
            foreach (var slot in figures.Values) slot.Dispose();
            figures.Clear();
        }
        ClearLayoutCache();
        Refresh(false);
    }

    private void ReleaseImages()
    {
        foreach (var slot in formulas.Values) slot.Dispose();
        formulas.Clear();
        foreach (var slot in images.Values) slot.Dispose();
        images.Clear();
        playingGifs.Clear();
        visibleGifs.Clear();
    }

    internal void ResetRemoteImages()
    {
        foreach (var image in images.Keys.Where(key => ImageStore.RemoteUri(key) != null).ToArray())
        {
            images[image].Dispose();
            images.Remove(image);
        }
        ClearLayoutCache();
        Refresh(false);
    }

    private void PruneFigures()
    {
        if (images.Count > 0)
        {
            var used = Editor.Doc.Blocks.SelectMany(b => b.Content.Images()).Select(pair => ImageKey(pair.Image)).ToHashSet();
            foreach (var key in images.Keys.Where(image => !used.Contains(image)).ToArray())
            {
                var slot = images[key];
                slot.Dispose();
                images.Remove(key);
                InvalidateImage(slot);
            }
        }
        if (formulas.Count > 0)
        {
            var used = new HashSet<(string, bool)>();
            foreach (var block in Editor.Doc.Blocks)
            {
                if (block.IsMath) used.Add((block.Text, true));
                if (!block.Content.HasObjects) continue;
                foreach (var (_, _, ink) in block.Content.Runs())
                    if (ink.Label?.Formula is { } tex) used.Add((tex, false));
            }
            var removed = formulas.Keys.Where(key => !used.Contains(key)).ToArray();
            foreach (var key in removed)
            {
                formulas[key].Dispose();
                formulas.Remove(key);
            }
            // 실행 취소로 같은 블록이 돌아오면 새 수식 슬롯을 연결한다.
            if (removed.Length > 0) ClearLayoutCache();
        }
        if (figures.Count == 0) return;
        var current = new HashSet<Block>(Editor.Doc.Blocks.Where(b => b.IsMermaid), ReferenceEqualityComparer.Instance);
        foreach (var key in figures.Keys.Where(b => !current.Contains(b)).ToArray())
        {
            figures[key].Dispose();
            figures.Remove(key);
        }
    }

    private FigureSlot FormulaSlot(string source, bool display)
    {
        if (!formulas.TryGetValue((source, display), out var slot)) formulas[(source, display)] = slot = new();
        return slot;
    }

    private FigureSlot? SlotFor(Block b)
    {
        if (b.IsMath) return FormulaSlot(b.Text, true);
        if (!b.IsMermaid) return null;
        if (!figures.TryGetValue(b, out var slot)) figures[b] = slot = new FigureSlot();
        return slot;
    }

    private void InvalidateImage(FigureSlot slot)
    {
        // 복사한 같은 그림이 여러 문단에 있거나 실행 취소로 다시 나타날 수 있다.
        foreach (var (block, entry) in cache.Where(pair => pair.Value.Objects.Any(item => item.Run.Slot == slot)).ToArray())
        {
            cache.Remove(block);
        }
        arranged = null;
    }

    // 실제로 그릴 때만 요청한다. 같은 원문을 가진 모든 위치가 진행 중인 작업과 결과를 공유한다.
    private async void LoadFormula(string source, bool display, FigureSlot slot)
    {
        if (slot.Pending != null || slot.Formula != null || slot.Error != null) return;
        using var pending = new CancellationTokenSource();
        slot.Pending = pending;
        try
        {
            await Task.Yield();
            if (pending.IsCancellationRequested) return;
            var result = await DiagramRenderer.GetAsync(new(source, DisplayMath: display), false, pending.Token);
            if (pending.IsCancellationRequested) return;
            if (result.MathJson is { } data)
            {
                var picture = await Task.Run(() => FormulaPicture.Read(data), pending.Token);
                if (!pending.IsCancellationRequested) slot.Formula = picture;
            }
            else slot.Error = result.Error ?? "수식을 표시할 수 없습니다.";
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { return; }
        catch (Exception) { if (!pending.IsCancellationRequested) slot.Error = "수식을 표시할 수 없습니다."; }
        finally { if (slot.Pending == pending) slot.Pending = null; }
        if (pending.IsCancellationRequested) return;
        InvalidateFormula(source, display, slot);
    }

    internal void UseFormula(string source, bool display, FormulaPicture picture)
    {
        var slot = FormulaSlot(source, display);
        slot.Pending?.Cancel();
        slot.Formula = picture;
        slot.Error = null;
        InvalidateFormula(source, display, slot);
    }

    private void InvalidateFormula(string source, bool display, FigureSlot slot)
    {
        if (display)
        {
            foreach (var block in cache.Keys.Where(b => b.IsMath && b.Text == source).ToArray()) cache.Remove(block);
            arranged = null;
        }
        else InvalidateImage(slot);
        Refresh(follow: false);
    }

    private async void LoadFigure(Block block, FigureSlot slot, DocumentImage? image = null)
    {
        using var pending = new CancellationTokenSource();
        slot.Pending = pending;
        try
        {
            // 빈 블록이나 캐시 적중 시에도 그리는 중에 레이아웃을 바꾸지 않는다.
            await Task.Yield();
            if (pending.IsCancellationRequested) return;
            if (image != null)
            {
                var (bitmap, svg, gif) = await ImageStore.LoadForDisplay(image, Model.ImageDirectory,
                    pending.Token, Model.RemoteImages, resume: slot.Resume);
                if (pending.IsCancellationRequested) { bitmap.Dispose(); return; }
                slot.Image = bitmap;
                slot.Svg = svg;
                slot.Gif = gif;
                slot.Resume = null;
                slot.RenderWidth = bitmap.Size.Width;
                slot.NaturalWidth = bitmap.Size.Width;
                slot.Ratio = (float)bitmap.Size.Height / bitmap.Size.Width;
            }
            else
            {
                var result = await DiagramRenderer.GetAsync(new(block.Text, DarkDiagrams), false, pending.Token);
                if (pending.IsCancellationRequested) return;
                if (result.Png is { } bytes)
                {
                    slot.Image = AwAUI.Imaging.PngCodec.Decode(bytes);
                    slot.Ratio = (float)slot.Image.Height / slot.Image.Width;
                }
                else slot.Error = result.Error;
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception)
        {
            if (pending.IsCancellationRequested) return;
            slot.Error = image != null ? ImageStore.FailureMessage(image, Model.RemoteImages) : "이미지를 표시하지 못했습니다.";
            slot.NaturalWidth = float.PositiveInfinity;
            slot.Ratio = 0;
        }
        finally
        {
            if (slot.Pending == pending) slot.Pending = null;
        }
        if (pending.IsCancellationRequested) return;
        bool follow = image != null && rows.Count > Editor.Row && viewport.Contains(rows[Editor.Row].Caret(Editor.Caret).Center);
        if (image != null) InvalidateImage(slot);
        else cache.Remove(block);
        arranged = null;
        Refresh(follow);
    }

    private void ShowGif(FigureSlot slot, DocumentImage image, GifPlayback gif)
    {
        if (!visibleGifs.Add(gif) || playingGifs.Contains(gif)) return;
        _ = gif.Play(bitmap =>
        {
            slot.Image?.Dispose();
            slot.Image = bitmap;
            if (bitmap != null) InvalidateVisual();
            else
            {
                slot.Gif = null;
                slot.Error = ImageStore.FailureMessage(image, Model.RemoteImages);
                slot.Ratio = 0;
                slot.NaturalWidth = float.PositiveInfinity;
                InvalidateImage(slot);
                Refresh(false);
            }
        });
    }

    private void PauseHiddenGifs()
    {
        foreach (var gif in playingGifs)
            if (!visibleGifs.Contains(gif)) gif.Pause();
        (playingGifs, visibleGifs) = (visibleGifs, playingGifs);
        visibleGifs.Clear();
    }

    private async void RedrawSvg(FigureSlot slot, int width)
    {
        if (slot.Pending != null || slot.RenderWidth == width || slot.Svg is not { } svg) return;
        using var pending = new CancellationTokenSource();
        slot.Pending = pending;
        try
        {
            await Task.Yield();
            var bitmap = await Task.Run(() => StaticSvg.Resize(svg, width), pending.Token);
            if (pending.IsCancellationRequested) { bitmap.Dispose(); return; }
            slot.Image?.Dispose();
            slot.Image = bitmap;
            slot.RenderWidth = width;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception)
        {
            // 더 큰 비트맵을 만들지 못해도 기존 그림은 유지하고 같은 요청을 반복하지 않는다.
            if (!pending.IsCancellationRequested) slot.RenderWidth = width;
        }
        finally
        {
            if (slot.Pending == pending) slot.Pending = null;
        }
        InvalidateVisual();
    }

    private int? FigureAt(Point point)
    {
        EnsureRows();
        if (figures.Count == 0 && formulas.Count == 0) return null;
        int index = rows.FindIndex(r => r.Figure != null && r.Box.Contains(point));
        return index >= 0 ? index : null;
    }

    private void DrawFigure(Row row, FigureSlot slot)
    {
        var b = row.Block;
        var rect = row.Box;
        var empty = string.IsNullOrWhiteSpace(b.Text);
        bool selected = Editor.HasSelection && Editor.Start <= row.Start && Editor.End >= row.Start + b.Length;
        if (b.IsMath)
        {
            if (!empty) LoadFormula(b.Text, true, slot);
            if (slot.Formula is { } math)
            {
                var size = math.Fit(rect.Width);
                math.Svg.Draw(dc, new Rect(rect.Center.X - size.Width / 2, rect.Center.Y - size.Height / 2, size.Width, size.Height));
            }
            else using (Clip(rect))
            {
                if (slot.Error != null)
                {
                    Label("수식 오류  ·  " + slot.Error.Split('\n')[0], rect.Left + 12, rect.Top + 18, 13, CodeInk);
                    row.Layout.Paint(dc, new Point(rect.Left + 12, rect.Top + 38));
                }
                else Label(empty ? "빈 수식  ·  더블클릭하여 편집" : "수식 조판 중…", rect.Left + 12, rect.Center.Y, 14, Accent);
            }
            if (selected) SelectionBorder(rect, 5);
            return;
        }
        if (!empty && slot.Pending == null && slot.Image == null && slot.Error == null) LoadFigure(b, slot);
        using (Clip(rect))
        {
            if (slot.Image is { } img) dc.DrawImage(img, rect);
            else
            {
                Round(rect, 6, C("F4F7F6"));
                if (slot.Error is { } error)
                {
                    Label("Mermaid  ·  " + error.Split('\n')[0], rect.X + 12, rect.Y + 18, 13, CodeInk, true);
                    row.Layout.Paint(dc, new Point(rect.X + 12, rect.Y + 38));
                }
                else Label(empty ? "빈 Mermaid 블록  ·  더블클릭하여 편집" : "Mermaid 도표를 그리는 중…",
                    rect.X + 16, rect.Center.Y, 14, Accent);
            }
        }
        if (selected) SelectionBorder(rect, 5);
        else dc.StrokeRoundRect(new(rect, 5), Border, new(1));
    }
}
