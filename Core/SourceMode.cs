using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Oonmo;

public sealed partial class Editor
{
    // 한 시점의 두 표현을 연결한다. 실제 편집은 활성 문서에만 적용하고, 다른 표현은 필요할 때 만든다.
    // 실행 취소 기록에서 사라진 문서까지 붙잡지 않도록 문서 객체를 약한 키로 쓴다.
    private readonly ConditionalWeakTable<Document, SourceView> views = new();
    private (State Before, State After)? lastSwitch;
    public bool SourceMode => Doc.IsSource;
    public Document BodyDocument => SourceMode ? ViewOf(Doc).Body : Doc;
    public bool IsCurrent(Document? saved) => Doc == saved ||
        saved != null && views.TryGetValue(Doc, out var view) && (saved == view.Body || saved == view.Source);

    public void SetSourceMode(bool source)
    {
        if (source == SourceMode) return;
        using var batch = new ChangeBatch(this);
        FinishComposition();
        EndImeReplacement();
        CommitDefinition();
        EndTyping();
        var before = Snapshot;
        // 문법 기호나 빈 줄처럼 반대쪽에 정확한 위치가 없는 경우에도 왕복하면 선택을 복원한다.
        var after = lastSwitch is { } last && before == last.After ? last.Before : InMode(before, source);
        lastSwitch = (before, after);
        Snapshot = after;
    }

    public int MapPosition(Document previous, int offset) =>
        previous.IsSource == SourceMode ? offset : ViewOf(previous).Map(offset, SourceMode);

    private SourceView ViewOf(Document doc)
    {
        if (views.TryGetValue(doc, out var view)) return view;
        view = doc.IsSource ? new(ParseSource(doc), doc) : ShowSource(doc);
        views.Add(view.Body, view);
        views.Add(view.Source, view);
        return view;
    }

    private State InMode(State state, bool source)
    {
        if (source == state.Doc.IsSource) return state;
        var view = ViewOf(state.Doc);
        int Map(int pos) => view.Map(pos, source, state.Anchor != state.Caret && pos == Math.Max(state.Anchor, state.Caret));
        var target = source ? view.Source : view.Body;
        if (state.Anchor != state.Caret && !view.Body.SourceOrder.IsEmpty)
        {
            if (Math.Min(state.Anchor, state.Caret) == 0 && Math.Max(state.Anchor, state.Caret) == state.Doc.Text.Length)
                return state.Anchor == 0 ? Selection(target, 0, target.Text.Length) : Selection(target, target.Text.Length, 0);
            // 재배치된 정의를 건너뛴 선택은 다른 모드에서 한 구간으로 나타낼 수 없다.
            // 선택하지 않은 내용을 덮어쓰지 않도록 캐럿만 옮긴다. 바로 왕복하면 원래 선택을 복원한다.
            int anchor = Map(state.Anchor), caret = Map(state.Caret);
            if (!view.Contiguous(source ? state.Anchor : anchor, source ? state.Caret : caret))
                return Selection(target, caret, caret);
            return Selection(target, anchor, caret);
        }
        return Selection(target, Map(state.Anchor), Map(state.Caret));
    }

    // 화면의 UTF-16 위치는 개행 한 칸으로 통일하되 각 줄에 실제 줄 끝을 보관한다.
    private static SourceView ShowSource(Document body)
    {
        var images = new Dictionary<string, DocumentImage>(StringComparer.Ordinal);
        // 새 이미지가 먼저 나와도 기존 파일의 경로를 임시 이름으로 사용하지 않는다.
        foreach (var block in body.Blocks)
            foreach (var (_, image) in block.Content.Images())
                if (image.Data.IsEmpty) images.TryAdd(image.Target, image);
        var blocks = body.Blocks.ToBuilder();
        for (int i = 0; i < blocks.Count; i++)
        {
            foreach (var (offset, image) in blocks[i].Content.Images())
            {
                string target = image.Target;
                // 같은 이름으로 가져온 서로 다른 이미지도 원문을 편집한 뒤 구별할 수 있어야 한다.
                if (images.TryGetValue(target, out var previous) &&
                    (previous.Data != image.Data || previous.Directory != image.Directory))
                {
                    var ext = Path.GetExtension(target);
                    int n = 2;
                    do target = $"{image.Target[..^ext.Length]}-{n++}{ext}";
                    while (images.ContainsKey(target));
                    blocks[i] = blocks[i].WithImage(offset, image with { Target = target });
                }
                images[target] = image with { Target = target };
            }
        }
        var prepared = blocks.ToImmutable();
        // 실제로 저장한 글머리 폭에 따라 보충한 펜스를 위치 계산에서도 그대로 반영한다.
        var addedFences = new HashSet<int>();
        string raw = Markdown.WriteSource(ReferenceEquals(prepared, body.Blocks) ? body :
            body.WithBlocks(prepared), addedFences);
        return new(body, Document.SourceLines(SplitSource(raw, ""), body.NewLine, [.. images.Values]), addedFences);
    }

    private static ImmutableList<Block> SplitSource(string raw, string finalEol)
    {
        var lines = ImmutableList.CreateBuilder<Block>();
        int start = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i] is not ('\r' or '\n')) continue;
            int end = i;
            if (raw[i] == '\r' && i + 1 < raw.Length && raw[i + 1] == '\n') i++;
            lines.Add(new(Kind.Body, Rich.Plain(raw[start..end]), raw[end..(i + 1)]));
            start = i + 1;
        }
        lines.Add(new(Kind.Body, Rich.Plain(raw[start..]), finalEol));
        return lines.ToImmutable();
    }

    private static Document ParseSource(Document source)
    {
        var body = Markdown.ReadFile(Markdown.Write(source));
        if (source.SourceImages.IsEmpty) return body;
        var images = source.SourceImages.ToDictionary(image => image.Target, StringComparer.Ordinal);
        var blocks = body.Blocks.ToBuilder();
        for (int i = 0; i < blocks.Count; i++)
        {
            foreach (var (offset, image) in blocks[i].Content.Images())
                if (images.TryGetValue(image.Target, out var original))
                    blocks[i] = blocks[i].WithImage(offset, image with
                    {
                        Data = original.Data, Directory = original.Directory, DocumentName = original.DocumentName
                    });
        }
        return body.WithImageBindings(blocks.ToImmutable());
    }

    private State ReplaceSource(int from, int to, string text)
    {
        var (i, a) = Doc.Locate(from);
        var (j, b) = Doc.Locate(to);
        var first = Doc.Blocks[i];
        var last = Doc.Blocks[j];
        var lines = SplitSource(first.Text[..a] + text + last.Text[b..], last.Eol);
        var blocks = Doc.Blocks.ToBuilder();
        blocks.RemoveRange(i, j - i + 1);
        blocks.InsertRange(i, lines);
        string eol = Doc.Text.Length == 0 && lines.Count > 1 ? lines[0].Eol : Doc.NewLine;
        var next = Document.SourceLines(blocks.ToImmutable(), eol, Doc.SourceImages);
        int pos = next.Text.Length - (Doc.Text.Length - to);
        return new(next, pos, pos);
    }

    private sealed class SourceView(Document body, Document source, HashSet<int>? addedFences = null)
    {
        public Document Body => body;
        public Document Source => source;
        private int[]? positions;
        // 위치 배열은 항상 원문 순서로 유지한다. 이동한 블록의 시작 위치만 따로 대응시킨다.
        private int[]? bySource, byBody;

        public bool Contiguous(int anchor, int caret)
        {
            if (byBody == null) return true;
            int first = body.Locate(Math.Min(anchor, caret)).Index;
            int last = body.Locate(Math.Max(anchor, caret)).Index;
            for (int i = first; i < last; i++)
                if (byBody[i] + body.Blocks[i].Length + 1 != byBody[i + 1]) return false;
            return true;
        }

        public int Map(int offset, bool toSource, bool selectionEnd = false)
        {
            positions ??= Align();
            if (toSource)
            {
                bool trim = selectionEnd && offset > 0 && body.Text[offset - 1] is not ('\n' or '\uFFFC');
                if (byBody != null)
                {
                    var (row, column) = body.Locate(offset);
                    offset = byBody[row] + column;
                }
                if (trim) return Math.Min(positions[offset], positions[offset - 1] + 1);
                return positions[offset];
            }
            int found = Array.BinarySearch(positions, offset);
            int pos = found < 0 ? Math.Min(~found, body.Text.Length) : found;
            if (bySource != null)
            {
                int row = Array.BinarySearch(bySource, pos);
                if (row < 0) row = ~row - 1;
                pos = body.Start(body.SourceOrder[row]) + pos - bySource[row];
            }
            var (index, at) = body.Locate(pos);
            var block = body.Blocks[index];
            if (!block.IsFigure || at == 0 || at == block.Length) return pos;
            return pos - at + (at > block.Length / 2 ? block.Length : 0);
        }

        // 서식 구간을 원문 순서대로 대응시킨다. 접힌 공백이나 이스케이프 문자는 가까운 글자에 맞춘다.
        private int[] Align()
        {
            var map = new int[body.Text.Length + 1];
            string raw = source.Text;
            int pos = 0, at = Math.Min(raw.Length, body.Preamble.ReplaceLineEndings("\n").Length);
            if (!body.SourceOrder.IsEmpty)
            {
                byBody = new int[body.Blocks.Count];
                bySource = new int[body.Blocks.Count];
            }
            int sourceRow = 0, closingDetails = 0;
            foreach (int i in body.SourceIndices)
            {
                if (byBody != null) byBody[i] = bySource![sourceRow++] = pos;
                var block = body.Blocks[i];
                if (block.AlertStart is { } alert)
                {
                    string header = alert.Header(body.NewLine, block).ReplaceLineEndings("\n");
                    int marker = raw.IndexOf(header, at, StringComparison.Ordinal);
                    if (marker >= 0) at = marker + header.Length;
                }
                if (block.Details is { } details)
                {
                    string tag = details.SummaryOpening.ReplaceLineEndings("\n");
                    int label = raw.IndexOf(tag, at, StringComparison.Ordinal);
                    if (label >= 0) at = label + tag.Length;
                }
                // 문단 사이의 빈 줄 다음에 언어 이름이 있는 펜스가 와도 코드 본문부터 찾는다.
                while (at < raw.Length && raw[at] == '\n') at++;
                if (block.Note is { } note)
                {
                    int marker = raw.IndexOf($"[^{note.Id}]:", at, StringComparison.Ordinal);
                    if (marker >= 0) at = marker + note.Id.Length + 4;
                    while (at < raw.Length && raw[at] is ' ' or '\t') at++;
                }
                string margin = block.Margins.IsEmpty ? "" : block.Margins[0];
                // 글머리나 인용 기호만 쓰인 줄에는 본문의 캐럿 위치가 없다.
                if (margin.AsSpan().IndexOfAny('\r', '\n') >= 0)
                {
                    margin = margin.ReplaceLineEndings("\n");
                    int content = margin.LastIndexOf('\n') + 1;
                    if (raw.AsSpan(at).StartsWith(margin, StringComparison.Ordinal)) at += content;
                    margin = margin[content..];
                }
                if (block is { Kind: Kind.Code, IndentedCode: true, Source: not null } && addedFences?.Contains(i) != true)
                {
                    // 코드 안의 공백을 바깥 들여쓰기와 구분하려고 각 줄의 끝에서부터 맞춘다.
                    int first = block.Source.AsSpan().IndexOfAny('\r', '\n');
                    string line = first < 0 ? block.Source : block.Source[..first];
                    int match = raw.IndexOf(margin + line, at, StringComparison.Ordinal);
                    if (match >= 0) at = match;
                    foreach (var range in block.Text.AsSpan().Split('\n'))
                    {
                        int end = raw.IndexOf('\n', at);
                        if (end < 0) end = raw.Length;
                        for (int k = block.Text.AsSpan(range).Length; k >= 0; k--)
                            map[pos++] = Math.Max(at, end - k);
                        at = Math.Min(end + 1, raw.Length);
                    }
                    continue;
                }
                // $$가 식과 같은 줄에 붙어 있으면 그 줄의 식까지 건너뛰지 않는다.
                bool dollarMath = block.IsMath && block.Source.AsSpan().TrimStart(" \t").StartsWith("$$");
                if (dollarMath && raw.IndexOf("$$", at, StringComparison.Ordinal) is >= 0 and var open)
                {
                    at = open + 2;
                    if (raw.AsSpan(at).TrimStart(" \t").StartsWith("\n")) at = raw.IndexOf('\n', at) + 1;
                }
                else if (block.Kind == Kind.Code && raw.IndexOf('\n', at) is >= 0 and var start) at = start + 1;
                foreach (var (from, end, ink) in block.Content.Runs())
                {
                    // 속성값에도 본문과 같은 글자가 있을 수 있으므로 새로 열린 태그 뒤부터 대응시킨다.
                    if (ink.Tags is { } tags)
                    {
                        var previous = from == 0 ? null : block.Content.Styles[from - 1].Tags;
                        int before = at;
                        void SkipOpening(TagPair? tag, TagPair? prior)
                        {
                            if (tag == null || tag == prior) return;
                            string opening = tag.Opening.ReplaceLineEndings("\n");
                            int index = raw.IndexOf(opening, before, StringComparison.Ordinal);
                            if (index >= 0) at = Math.Max(at, index + opening.Length);
                        }
                        SkipOpening(tags.Underline, previous?.Underline);
                        SkipOpening(tags.Highlight, previous?.Highlight);
                    }
                    var part = block.Text.AsSpan(from, end - from);
                    // 다음 문단에 같은 문자열이 있어도 지금 줄의 공백·개행부터 대응시킨다.
                    int bound = Math.Min(raw.Length - at, part.Length + 128);
                    var area = raw.AsSpan(at, bound);
                    if (area.IndexOf('\n') is >= 0 and var split && !part.Contains('\n')) area = area[..split];
                    if (ink.Label is { } label)
                    {
                        // 인용과 목록의 여백은 원문 각 줄에 따로 붙는다.
                        string syntax = block.Source == null ? MathSyntax.Write(label, block.Content, from) : label.Raw;
                        if (block.Cell != null) syntax = syntax.Replace("|", @"\|");
                        bool firstLine = true;
                        foreach (var line in syntax.EnumerateLines())
                        {
                            int index = raw.AsSpan(at).IndexOf(line, StringComparison.Ordinal);
                            if (index >= 0) at += index;
                            if (firstLine) map[pos++] = at;
                            if (index >= 0) at += line.Length;
                            firstLine = false;
                        }
                        continue;
                    }
                    if (ink.Image is { } image)
                    {
                        if ((image.Reference ?? image.HtmlTag) is { } original)
                        {
                            string syntax = original.ReplaceLineEndings("\n");
                            if (block.Cell != null) syntax = syntax.Replace("|", @"\|");
                            int index = raw.IndexOf(syntax, at, StringComparison.Ordinal);
                            if (index >= 0)
                            {
                                map[pos++] = index;
                                at = index + syntax.Length;
                                continue;
                            }
                        }
                        int path = raw.AsSpan(at).IndexOf(image.Target);
                        if (path >= 0)
                        {
                            var prefix = raw.AsSpan(at, path);
                            int html = prefix.LastIndexOf("<img", StringComparison.OrdinalIgnoreCase);
                            int md = prefix.LastIndexOf("![");
                            map[pos++] = at + Math.Max(0, Math.Max(html, md));
                            at += path + image.Target.Length;
                            int close = raw.IndexOf(html > md ? '>' : ')', at);
                            if (close >= 0) at = close + 1;
                            continue;
                        }
                    }
                    int match = area.IndexOf(part);
                    if (match >= 0)
                    {
                        at += match;
                        for (int k = from; k < end; k++) map[pos++] = at++;
                        continue;
                    }
                    foreach (char c in part)
                    {
                        var window = raw.AsSpan(at, Math.Min(128, raw.Length - at));
                        int next = c == ' ' ? window.IndexOfAny(' ', '\n') : window.IndexOf(c);
                        if (next >= 0) at += next;
                        map[pos++] = at;
                        if (next >= 0) at++;
                    }
                }
                map[pos++] = at;
                var nextNote = sourceRow < body.SourceOrder.Length ? body.Blocks[body.SourceOrder[sourceRow]].Note : null;
                // 각주만 있던 인용·항목은 빈 블록과 정의가 원문 한 줄을 공유한다.
                // 정의는 자체 표식부터 찾으므로 빈 블록에서 그 줄을 넘기지 않는다.
                bool emptyContainer = block.Leaf == Kind.Body && block.Length == 0 && !block.Path.IsEmpty;
                if ((block.Cell == null || block.Eol.Length != 0) && !(emptyContainer && nextNote != null))
                {
                    if (dollarMath && raw.IndexOf("$$", at, StringComparison.Ordinal) is >= 0 and var endMarker)
                        at = endMarker + 2;
                    else if (block.Kind == Kind.Code && block.UnclosedFence == null && at < raw.Length)
                        at = raw.IndexOf('\n', at) is >= 0 and var close ? close + 1 : raw.Length;
                    if (at < raw.Length) at = raw.IndexOf('\n', at) is >= 0 and var line ? line + 1 : raw.Length;
                }
                int shared = i + 1 == body.Blocks.Count ? 0 : body.Blocks[i + 1].Path.Shared();
                for (int d = block.Path.Length - 1; d >= shared; d--)
                    if (block.Path[d].Kind == ContainerKind.Details) closingDetails++;
                // 화면에서 접기 끝으로 보이는 문단 뒤에도 원문에는 각주가 남아 있을 수 있다.
                if (closingDetails == 0) continue;
                int limit = nextNote == null ? raw.Length : raw.IndexOf($"[^{nextNote.Id}]:", at, StringComparison.Ordinal);
                while (closingDetails > 0 && at < limit)
                {
                    int end = raw.IndexOf("</details>", at, limit - at, StringComparison.OrdinalIgnoreCase);
                    if (end < 0) break;
                    at = end + "</details>".Length;
                    closingDetails--;
                }
            }
            return map;
        }
    }
}
