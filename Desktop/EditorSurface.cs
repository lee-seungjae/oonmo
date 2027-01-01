namespace Oonmo;

public sealed partial class EditorSurface
{
    internal MainWindowViewModel Model { get; }
    public Editor Editor => Model.Editor;
    public int Length => Editor.Doc.Text.Length;
    private readonly ImeClient ime;
    private const string textCursor = "text", handCursor = "pointer";
    private bool dragging;
    private (int Start, int End)? dragOrigin;
    private bool dragByParagraph;
    private (int Index, int Level)? pressedTask;
    private int? pressedAlert;
    internal event Action<int, Rect>? AlertRequested;
    internal event Action? LabelRequested;
    private string? pressedLink;
    private string? hoveredLink;
    private long? pressedPointer;
    private Editor? displayedEditor;

    private readonly Ref<Element> target = new();
    internal DrawingSurfaceElement? Element => target.Current as DrawingSurfaceElement;
    internal Rect Bounds => Element?.GetBoundingClientRect() ?? default;
    internal bool IsFocused => Element?.IsFocused == true;
    internal void Focus() => Element?.Focus();
    private Point? HoverPoint
    {
        get;
        set { HoverDetails(field, value); field = value; }
    }
    private string cursor = textCursor;
    internal string Cursor
    {
        get => cursor;
        private set
        {
            if (cursor == value) return;
            cursor = value;
            Element?.SetStyleOverride("cursor", value);
        }
    }
    private void InvalidateVisual() => Element?.InvalidatePaint();
    private Point Local(Point window) => window - Bounds.TopLeft;
    internal event Action? ScrollChanged;
    internal event Action? SlashTyped;
    internal event Action<Point, string?>? ContextRequested;

    internal void CommitText(string text)
    {
        if (text.StartsWith('/')) SlashTyped?.Invoke();
        Editor.Insert(text);
    }

    internal EditorSurface(MainWindowViewModel model)
    {
        Model = model;
        ime = new(this);
    }

    internal DrawingSurface View() => new(Render)
    {
        Ref = target, Id = "Editor", TabIndex = 0, AriaLabel = Editor.SourceMode ? "마크다운 소스 편집" : "문서 편집",
        Style = "display:block;width:100%;height:100%;cursor:text;",
        ClipToBounds = true, TextInputClient = ime,
        OnPointerDown = OnPointerPressed, OnPointerUp = OnPointerReleased, OnPointerMove = OnPointerMoved,
        OnPointerCancel = _ => CancelPointer(),
        OnPointerLeave = _ => { ShowLinkHint(null); HoverCopy(null); HoverPoint = null; },
        OnKeyDown = OnKeyDown, OnDragOver = DragImages, OnDrop = DropImages,
        OnFocus = _ => InvalidateVisual(),
        OnBlur = _ =>
        {
            CancelPointer();
            ime.Finish();
            Editor.EndTyping();
            InvalidateVisual();
        },
        OnWheel = e =>
        {
            if (UiScale.ZoomModifier(e.Modifiers))
            {
                UiScale.Wheel(e.DeltaY);
                e.PreventDefault();
                e.StopPropagation();
                return;
            }
            EnsureRows();
            if (!WheelTable(e)) ScrollOffset += e.DeltaY;
            e.PreventDefault();
        }
    };

    internal void OnLayout()
    {
        if (Element == null || Bounds.Size == arrangedSize) return;
        if (resize != null) CancelPointer();
        Refresh(follow: false);
    }

    internal void ReleaseResources()
    {
        ClearCopyFeedback();
        foreach (var slot in figures.Values) slot.Dispose();
        figures.Clear();
        ReleaseImages();
        DiagramRenderer.Dispose();
        ClearLayoutCache();
    }

    internal void PrepareCommand()
    {
        CancelPointer();
        ime.Finish();
        Editor.EndTyping();
        ResetNavigation();
    }

    internal void ResetNavigation()
    {
        upstream = false;
        preferredX = null;
    }

    internal void OnEditorChanged()
    {
        if (resize != null || pressedCopy != null) CancelPointer();
        if (!ReferenceEquals(arranged, Editor.Doc)) ShowLinkHint(null);
        if (!ReferenceEquals(displayedEditor, Editor))
        {
            clickCount = 0;
            pans.Clear();
            ClearLayoutCache();
            ReleaseImages();
            scroll = 0;
        }
        if (!ReferenceEquals(arranged, Editor.Doc))
        {
            ClearCopyFeedback();
            PruneFigures();
            ResetNavigation();
        }
        // 속성만 바뀌었을 때 본문의 이전 캐럿으로 화면이 다시 내려가지 않게 한다.
        bool metadata = !Editor.SourceMode && arranged?.IsSource != true &&
            (arranged?.Frontmatter != null || Editor.Doc.Frontmatter != null) && arranged?.Preamble != Editor.Doc.Preamble;
        if (metadata) reveal = false;
        Refresh(follow: !metadata);
    }

    internal void UpdateSearch(float inset)
    {
        if (searchInset != inset)
        {
            searchInset = inset;
            arranged = null;
            Refresh();
        }
    }

    private void Refresh(bool follow = true)
    {
        displayedEditor = Editor;
        reveal |= follow;
        if (Element == null) return;
        EnsureRows();
        HoverCopy(null);
        ScrollChanged?.Invoke();
        InvalidateVisual();
        Element.NotifyTextInputStateChanged();
    }

    private (int Index, int Level)? TaskAt(Point point)
    {
        EnsureRows();
        if (!viewport.Contains(point)) return null;
        foreach (var (index, marker, x, _) in markers)
        {
            if (marker.Done != null && new Rect(x - 33, rows[index].MarkerY - 13, 26, 26).Contains(point))
                return (index, marker.Level);
        }
        return null;
    }

    private static bool CommandModifier(KeyModifiers modifiers) =>
        modifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control)
        && !modifiers.HasFlag(KeyModifiers.Alt);

    private string? LinkAt(Point point)
    {
        EnsureRows();
        if (!viewport.Contains(point)) return null;
        // 캐럿은 글자 사이에 놓이지만 링크는 글자의 오른쪽 절반을 눌러도 같은 주소를 가리킨다.
        foreach (var row in rows)
        {
            // 한 행에서 글자 시작 높이는 셀마다 달라도 행 위쪽 경계는 같다.
            if (row.OuterTop > point.Y) break;
            if (row.Bottom <= point.Y || row.Block.Cell != null && !row.CellBox.Contains(point)) continue;
            if (row.Figure != null || row.Clipped(point)) return null;
            if (row.ObjectAt(point) is int at) return row.Block.Content.Styles[at].DisplayLink;
            int index = row.CharacterAt(point, out bool inside);
            if (!inside || (uint)index >= (uint)row.Block.Length) return null;
            var ink = row.Block.Content.Styles[index];
            if (ink.IsObject) return null;
            if (ink.HasLinkSyntax) return ink.DisplayLink;
            foreach (var url in row.Entry.AutoLinks)
                if (index >= url.Start && index < url.End) return url.Destination;
            return null;
        }
        return null;
    }

    private void ShowLinkHint(string? url)
    {
        if (hoveredLink == url) return;
        hoveredLink = url;
        string modifier = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl";
        Model.ShowHint(url == null ? null : LinkAddress.Parse(url) switch
        {
            null => $"열 수 없는 주소   {url}",
            { Anchor: not null } => $"{modifier}+클릭으로 이동   {url}",
            { Mail: not null } => $"{modifier}+클릭으로 메일 쓰기   {url}",
            _ => $"{modifier}+클릭으로 열기   {url}"
        });
    }

    internal void RevealHeading(int index) =>
        ScrollOffset += GetBlockBounds(index).Top - searchInset - 16;

    internal void CancelPointer()
    {
        var pointer = pressedPointer;
        pressedPointer = null;
        if (slider != null) { slider = null; InvalidateVisual(); }
        pressedTask = null;
        pressedDetails = null;
        pressedAlert = null;
        pressedLink = null;
        pressedCopy = null;
        dragging = false;
        dragOrigin = null;
        EndResize(false);
        if (pointer is long id && Element?.HasPointerCapture(id) == true) Element.ReleasePointerCapture(id);
    }

    private StorageFile[] DroppedFiles(DragEvent e) => Model.Busy || Editor.SourceMode ? [] :
        e.Data.Files?.Where(file => ImageStore.Supported(file.Name)).ToArray() ?? [];

    private void DragImages(DragEvent e)
    {
        if (DroppedFiles(e).Length == 0) return;
        e.Effect = DragDropEffects.Copy;
        e.PreventDefault();
    }

    private void DropImages(DragEvent e)
    {
        var files = DroppedFiles(e);
        DragImages(e);
        if (files.Length == 0) return;
        Focus();
        ime.Finish();
        Model.DropImages(files, Hit(Local(e.Position), out _));
    }

    private TimeSpan lastDown;
    private Point lastPoint;
    private int clickCount;

    // AwAUI는 버튼을 놓을 때 ClickCount를 계산한다. 단어·문단 드래그에는 누르는 시점의 횟수가 필요하다.
    private void CountPress(PointerEvent e)
    {
        var settings = Element!.Root!.Host!.PlatformSettings;
        var distance = settings?.DoubleClickDistance ?? 4;
        var delta = e.Timestamp - lastDown;
        bool repeat = lastDown != default && delta >= TimeSpan.Zero &&
            delta <= (settings?.DoubleClickTime ?? TimeSpan.FromMilliseconds(500)) &&
            Math.Abs(e.Position.X - lastPoint.X) <= distance && Math.Abs(e.Position.Y - lastPoint.Y) <= distance;
        clickCount = repeat ? Math.Min(3, clickCount + 1) : 1;
        lastPoint = e.Position;
        lastDown = e.Timestamp;
    }

    private void OnPointerPressed(PointerEvent e)
    {
        if (Model.Busy) return;
        if (pressedPointer != null) CancelPointer();
        EnsureRows();
        if (e.Button is PointerButtons.Left or PointerButtons.Right && FrontPressed(e)) return;
        // 맥의 Control+클릭도 우클릭과 같은 메뉴를 연다.
        bool context = e.Button == PointerButtons.Right ||
            OperatingSystem.IsMacOS() && e.Button == PointerButtons.Left && e.Modifiers == KeyModifiers.Control;
        if (context)
        {
            var at = Local(e.Position);
            Focus();
            ime.Finish();
            preferredX = null;
            string? link = LinkAt(at);
            if (FigureAt(at) is int figure)
            {
                var row = rows[figure];
                Editor.Select(row.Start, row.Start + row.Block.Length);
            }
            else if (ObjectAt(at) is int obj)
            {
                if (!(Editor.HasSelection && obj >= Editor.Start && obj < Editor.End))
                    Editor.Select(obj, obj + 1);
            }
            else
            {
                int pos = Hit(at, out bool trailing);
                if (!(Editor.HasSelection && pos >= Editor.Start && pos <= Editor.End))
                    MoveVisualCaret(pos, extend: false, trailing, at);
            }
            ContextRequested?.Invoke(e.Position, link);
            // 연 메뉴가 같은 이벤트의 버블링으로 곧바로 닫히지 않게 한다.
            e.StopPropagation();
            e.PreventDefault();
            return;
        }
        if (e.Button != PointerButtons.Left) return;
        var point = Local(e.Position);
        if (BeginSlide(point, e.PointerId)) { e.PreventDefault(); return; }
        if (CopyButtonAt(point) is int code)
        {
            pressedCopy = code;
            pressedPointer = e.PointerId;
            Element!.SetPointerCapture(e.PointerId);
            e.PreventDefault();
            return;
        }
        // 포커스를 얻으면서 나타난 설정은 다음 클릭부터 동작한다.
        var details = DetailsOptionAt(point);
        CountPress(e);
        Focus();
        ime.Finish();
        preferredX = null;
        if (ReturnAt(point) is int target)
        {
            Editor.Move(target);
            e.PreventDefault();
            return;
        }
        if (CommandModifier(e.Modifiers) && ObjectAt(point) is int reference)
        {
            var (referenceRow, at) = Editor.Doc.Locate(reference);
            if (Editor.Doc.Blocks[referenceRow].Content.Styles[at].Label is { FootnoteNumber: > 0 } label &&
                rows.FirstOrDefault(row => row.Block.Note?.Number == label.FootnoteNumber) is { } definition)
            {
                Editor.Move(definition.Start);
                e.PreventDefault();
                return;
            }
        }
        if (e.Modifiers == KeyModifiers.None && BeginResize(point))
        {
            pressedPointer = e.PointerId;
            Element!.SetPointerCapture(e.PointerId);
            e.PreventDefault();
            return;
        }
        if (FigureAt(point) is int index)
        {
            var row = rows[index];
            Editor.Select(e.Modifiers.HasFlag(KeyModifiers.Shift) ? Editor.SelectionOrigin : row.Start, row.Start + row.Block.Length);
            e.PreventDefault();
            if (clickCount == 2) DiagramRequested?.Invoke();
            return;
        }
        pressedPointer = e.PointerId;
        pressedTask = TaskAt(point);
        pressedDetails = details;
        pressedAlert = AlertAt(point)?.Index;
        pressedLink = CommandModifier(e.Modifiers) ? LinkAt(point) : null;
        if (pressedTask == null && pressedDetails == null && pressedAlert == null && pressedLink == null)
        {
            dragging = true;
            if (clickCount < 3 && ObjectAt(point) is int at)
            {
                upstream = false;
                bool extend = e.Modifiers.HasFlag(KeyModifiers.Shift);
                int anchor = extend ? Editor.SelectionOrigin : at;
                SelectByPointer(anchor, anchor > at ? at : at + 1, point);
                if (clickCount == 2 && !extend)
                {
                    CancelPointer();
                    e.PreventDefault();
                    if (Editor.SelectedLabel != null) LabelRequested?.Invoke();
                    else Model.ImageCommand();
                    return;
                }
                if (!extend) dragOrigin = (at, at + 1);
                dragByParagraph = false;
            }
            else if (clickCount >= 2)
            {
                upstream = false;
                dragByParagraph = clickCount >= 3;
                var range = HitRange(point, dragByParagraph);
                dragOrigin = range;
                Editor.Select(range.Start, range.End);
            }
            else
            {
                int pos = Hit(point, out bool trailing);
                MoveVisualCaret(pos, e.Modifiers.HasFlag(KeyModifiers.Shift), trailing, point);
            }
        }
        Element!.SetPointerCapture(e.PointerId);
        e.PreventDefault();
    }

    private void OnPointerMoved(PointerEvent e)
    {
        var point = Local(e.Position);
        HoverPoint = point;
        if (slider is { } slide && pressedPointer == e.PointerId)
        {
            Slide(slide.Pan, slide.Offset + (point.X - slide.Start) * slide.Pan.Maximum / slide.Pan.Travel);
            e.PreventDefault();
            return;
        }
        if (resize != null && pressedPointer == e.PointerId)
        {
            PreviewResize(point);
            e.PreventDefault();
            return;
        }
        if (dragging && pressedPointer == e.PointerId && Editor.Composition == null)
        {
            if (dragOrigin is { } origin)
            {
                // 방향이 바뀌어도 처음 누른 단어나 문단은 온전히 선택한다.
                var range = HitRange(point, dragByParagraph);
                if (range.Start < origin.Start) SelectByPointer(origin.End, range.Start, point);
                else SelectByPointer(origin.Start, range.End, point);
                return;
            }
            int pos = Hit(point, out bool trailing);
            MoveVisualCaret(pos, true, trailing, point);
            return;
        }
        UpdateCursor(point, e.Modifiers);
    }

    internal void OnModifierChanged(KeyEvent e)
    {
        if (!PhysicalKeys.IsModifier(e.PhysicalKey) || HoverPoint is not { } point ||
            dragging || resize != null || slider != null) return;
        UpdateCursor(point, e.Modifiers);
    }

    private void UpdateCursor(Point point, KeyModifiers modifiers)
    {
        HoverCopy(CopyButtonAt(point));
        if (hoveredCopy != null)
        {
            ShowLinkHint(null);
            Cursor = handCursor;
            return;
        }
        if (modifiers == KeyModifiers.None && OnGrip(point))
        {
            ShowLinkHint(null);
            Cursor = resizeCursor;
            return;
        }
        if (FrontContains(point) || AlertAt(point) != null || pans.Values.Any(p => p.Track(scroll).Contains(point)))
        {
            ShowLinkHint(null);
            Cursor = handCursor;
            return;
        }
        var link = LinkAt(point);
        ShowLinkHint(link);
        bool hand = link != null && CommandModifier(modifiers) || TaskAt(point) != null || DetailsOptionAt(point) != null ||
            FigureAt(point) != null || ObjectAt(point) != null || ReturnAt(point) != null;
        Cursor = hand ? handCursor : textCursor;
    }

    private void OnPointerReleased(PointerEvent e)
    {
        if (e.PointerId != pressedPointer) return;
        if (resize != null)
        {
            PreviewResize(Local(e.Position));
            EndResize(!Model.Busy);
        }
        var task = pressedTask;
        var details = pressedDetails;
        var alert = pressedAlert;
        var link = pressedLink;
        var code = pressedCopy;
        CancelPointer();
        e.PreventDefault();
        if (Model.Busy) return;
        if (code is int index && CopyButtonAt(Local(e.Position)) == index)
        {
            ClearCopyFeedback();
            Model.CopyCode(index, () => ShowCopied(index));
        }
        else if (alert is int start && AlertAt(Local(e.Position)) is { } title && title.Index == start)
            AlertRequested?.Invoke(start, title.Box.Offset(Bounds.X, Bounds.Y));
        else if (details is int heading && DetailsOptionAt(Local(e.Position)) == heading)
            Editor.ToggleDetailsOpen(heading);
        else if (link != null && LinkAt(Local(e.Position)) == link)
        {
            ShowLinkHint(null);
            Model.OpenLink(link);
        }
        else if (task is { } hit && TaskAt(Local(e.Position)) == hit)
            Editor.Check(hit.Index, hit.Level);
    }

    internal void DeleteToLineEdge(bool end, bool kill = false)
    {
        if (Editor.HasSelection || Editor.Current.IsFigure)
        {
            Editor.Delete(!end);
            return;
        }
        int target = LineEdge(end, document: false).Target;
        if (target == Editor.Caret)
        {
            // ⌃K는 줄 끝에 있으면 줄바꿈까지 지워 다음 줄을 끌어올린다.
            if (kill && Editor.Caret < Length && Editor.Doc.Text[Editor.Caret] == '\n') Editor.Delete(false);
            return;
        }
        Editor.Select(Math.Min(Editor.Caret, target), Math.Max(Editor.Caret, target));
        Editor.Insert("");
    }

    internal void RunMacTextKey(MacTextKey action, bool extend)
    {
        void Step(bool right, bool byWord)
        {
            if (!extend && Editor.HasSelection) Editor.Move(right ? Editor.End : Editor.Start);
            else Editor.Move(Editor.Step(right, byWord), extend);
        }
        switch (action)
        {
            case MacTextKey.LineStart: MoveToEdge(end: false, document: false, extend); break;
            case MacTextKey.LineEnd: MoveToEdge(end: true, document: false, extend); break;
            case MacTextKey.DocumentStart: MoveToEdge(end: false, document: true, extend); break;
            case MacTextKey.DocumentEnd: MoveToEdge(end: true, document: true, extend); break;
            case MacTextKey.ParagraphStart:
                MoveVisualCaret(Editor.Doc.Start(Editor.Row), extend, trailing: false);
                break;
            case MacTextKey.ParagraphEnd:
                MoveVisualCaret(Editor.Doc.Start(Editor.Row) + Editor.Current.Length, extend, trailing: true);
                break;
            case MacTextKey.WordLeft: Step(right: false, byWord: true); break;
            case MacTextKey.WordRight: Step(right: true, byWord: true); break;
            case MacTextKey.CharLeft: Step(right: false, byWord: false); break;
            case MacTextKey.CharRight: Step(right: true, byWord: false); break;
            case MacTextKey.LineUp: MoveVertical(down: false, extend: false); break;
            case MacTextKey.LineDown: MoveVertical(down: true, extend: false); break;
            case MacTextKey.WordDeleteBackward: Editor.Delete(true, byWord: true); break;
            case MacTextKey.WordDeleteForward: Editor.Delete(false, byWord: true); break;
            case MacTextKey.LineDeleteBackward: DeleteToLineEdge(end: false); break;
            case MacTextKey.LineDeleteForward: DeleteToLineEdge(end: true); break;
            case MacTextKey.CharDeleteBackward: Editor.Delete(true); break;
            case MacTextKey.CharDeleteForward: Editor.Delete(false); break;
            case MacTextKey.KillLineEnd: DeleteToLineEdge(end: true, kill: true); break;
        }
    }

    private void OnKeyDown(KeyEvent e)
    {
        if (resize != null)
        {
            if (e.PhysicalKey == PhysicalKey.Escape) CancelPointer();
            e.PreventDefault();
            return;
        }
        if (Model.Busy || e.Modifiers.HasFlag(KeyModifiers.AltGraph)) return;
        bool shift = e.Modifiers.HasFlag(KeyModifiers.Shift);
        bool ctrl = CommandModifier(e.Modifiers);
        if (Editor.Composition != null || e.IsComposing)
        {
            if (e.PhysicalKey == PhysicalKey.Escape)
            {
                ime.SetComposition("", default);
                Element?.ResetTextInputComposition();
            }
            e.PreventDefault();
            return;
        }
        if (PhysicalKeys.IsModifier(e.PhysicalKey)) return;
        bool mac = OperatingSystem.IsMacOS();
        bool extend = false;
        var macKey = mac ? MacTextKeys.Classify(e.PhysicalKey, e.Modifiers, out extend) : MacTextKey.None;
        bool vertical = macKey is MacTextKey.LineUp or MacTextKey.LineDown ||
            macKey == MacTextKey.None &&
            e.PhysicalKey is PhysicalKey.ArrowUp or PhysicalKey.ArrowDown or PhysicalKey.PageUp or PhysicalKey.PageDown;
        if (!vertical) preferredX = null;
        bool lineEdge = macKey is MacTextKey.LineStart or MacTextKey.LineEnd or MacTextKey.LineDeleteBackward
            or MacTextKey.LineDeleteForward or MacTextKey.KillLineEnd;
        if (!vertical && !lineEdge && e.PhysicalKey is not (PhysicalKey.Home or PhysicalKey.End)) upstream = false;
        if (macKey != MacTextKey.None)
        {
            RunMacTextKey(macKey, extend);
            e.PreventDefault();
            return;
        }
        // ⌃+방향키는 Mission Control 같은 시스템 동작이라 건드리지 않는다.
        if (mac && e.Modifiers.HasFlag(KeyModifiers.Control) &&
            e.PhysicalKey is PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight or PhysicalKey.ArrowUp or PhysicalKey.ArrowDown)
            return;
        if (mac && e.Modifiers.HasFlag(KeyModifiers.Meta) && e.Modifiers.HasFlag(KeyModifiers.Alt) &&
            e.PhysicalKey is PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight or PhysicalKey.ArrowUp or PhysicalKey.ArrowDown
                or PhysicalKey.Backspace or PhysicalKey.Delete)
        {
            e.PreventDefault();
            return;
        }
        void Command(Action command)
        {
            e.PreventDefault();
            command();
        }
        if (Editor.SourceMode && ctrl && (e.PhysicalKey is PhysicalKey.KeyB or PhysicalKey.KeyI or
            PhysicalKey.KeyE or PhysicalKey.KeyK or PhysicalKey.KeyU || shift && e.PhysicalKey is PhysicalKey.KeyX or PhysicalKey.KeyH))
        {
            e.PreventDefault();
            return;
        }
        switch (e.PhysicalKey)
        {
            case PhysicalKey.KeyA when ctrl: Editor.Select(0, Length); break;
            case PhysicalKey.KeyZ when ctrl && !shift: Command(Model.Undo); return;
            case PhysicalKey.KeyZ or PhysicalKey.KeyY when ctrl: Command(Model.Redo); return;
            case PhysicalKey.KeyB when ctrl: Command(() => Model.Toggle(Mark.Bold)); return;
            case PhysicalKey.KeyI when ctrl: Command(() => Model.Toggle(Mark.Italic)); return;
            case PhysicalKey.KeyU when ctrl && !shift: Command(() => Model.Toggle(Mark.Underline)); return;
            case PhysicalKey.KeyH when ctrl && shift: Command(() => Model.Toggle(Mark.Highlight)); return;
            case PhysicalKey.KeyE when ctrl: Command(() => Model.Toggle(Mark.Code)); return;
            case PhysicalKey.KeyK when ctrl && !shift: Command(Model.EditLink); return;
            case PhysicalKey.KeyX when ctrl && shift: Command(() => Model.Toggle(Mark.Strike)); return;
            case PhysicalKey.KeyS when ctrl: Command(() => Model.SaveDocument(shift)); return;
            case PhysicalKey.Insert when ctrl && !shift:
            case PhysicalKey.KeyC or PhysicalKey.KeyX when ctrl: Command(() => Model.Copy(e.PhysicalKey == PhysicalKey.KeyX)); return;
            case PhysicalKey.Insert when e.Modifiers == KeyModifiers.Shift: Command(() => Model.Paste(false)); return;
            case PhysicalKey.KeyV when ctrl: Command(() => Model.Paste(shift)); return;
            case PhysicalKey.Backspace: Editor.Delete(true, byWord: ctrl); break;
            case PhysicalKey.Delete: Editor.Delete(false, byWord: ctrl); break;
            case PhysicalKey.F2 when Editor.SelectedLabel != null:
            case PhysicalKey.Enter or PhysicalKey.NumpadEnter when !ctrl && !shift && Editor.SelectedLabel != null:
                Command(() => LabelRequested?.Invoke()); return;
            case PhysicalKey.F2 when Editor.SelectedImage != null:
            case PhysicalKey.Enter or PhysicalKey.NumpadEnter when !ctrl && !shift && Editor.SelectedImage != null:
                Command(Model.ImageCommand); return;
            case PhysicalKey.F2 when Editor.Current.IsFigure:
                Command(() => DiagramRequested?.Invoke()); return;
            case PhysicalKey.Enter or PhysicalKey.NumpadEnter when !ctrl && !shift && Editor.SelectedFigure is { } figure:
                Editor.Select(figure.Start, figure.End);
                Command(() => DiagramRequested?.Invoke()); return;
            case PhysicalKey.Enter or PhysicalKey.NumpadEnter: Editor.Enter(after: ctrl, lineBreak: shift); break;
            case PhysicalKey.Tab when !ctrl && Editor.SourceMode:
                Editor.Insert("    ", false);
                break;
            case PhysicalKey.Tab when !ctrl && Editor.Current.Cell != null:
                Editor.TabCell(shift);
                break;
            case PhysicalKey.Tab when !ctrl && Editor.Current.InList:
                if (shift) Command(Model.Outdent);
                else Command(Model.Indent);
                return;
            case PhysicalKey.Tab when Editor.Current.Kind == Kind.Code && !Editor.Current.IsFigure: Editor.Insert("    "); break;
            case PhysicalKey.Escape: CancelPointer(); Editor.Move(Editor.Caret); break;
            case PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight:
                bool right = e.PhysicalKey == PhysicalKey.ArrowRight;
                if (!shift && Editor.HasSelection) Editor.Move(right ? Editor.End : Editor.Start);
                else Editor.Move(Editor.Step(right, byWord: ctrl), shift);
                break;
            case PhysicalKey.Home or PhysicalKey.End: MoveToEdge(e.PhysicalKey == PhysicalKey.End, ctrl, shift); break;
            case PhysicalKey.ArrowUp or PhysicalKey.ArrowDown: MoveVertical(e.PhysicalKey == PhysicalKey.ArrowDown, shift); break;
            case PhysicalKey.PageUp or PhysicalKey.PageDown when !e.Modifiers.HasFlag(KeyModifiers.Alt):
                MovePage(e.PhysicalKey == PhysicalKey.PageDown, shift);
                break;
            default: return;
        }
        e.PreventDefault();
    }
}
