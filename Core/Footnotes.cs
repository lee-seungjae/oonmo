using System.Collections.Immutable;
using System.Text;

namespace Oonmo;

// 저장하는 값은 이름뿐이다. 번호와 복귀 위치는 현재 본문의 참조 순서로 계산한다.
public sealed record Footnote(string Id)
{
    public int Number { get; internal init; }
    public bool IsUnused { get; internal init; } = true;
    public ImmutableArray<int> Returns { get; internal init; } = [];
}

internal static class Footnotes
{
    // 본문에서 복사한 수식이나 이전 복구본의 레이블도 각주에서는 원문으로 편집한다.
    internal static Rich ExpandFormulas(Rich content)
    {
        if (!content.HasObjects || !content.Styles.Any(s => s.Label?.Formula != null)) return content;
        var text = new StringBuilder();
        var styles = ImmutableArray.CreateBuilder<Ink>();
        foreach (var (start, end, ink) in content.Runs())
        {
            if (ink.Label is { Formula: not null } formula)
            {
                text.Append(formula.Raw);
                styles.AddRange(Enumerable.Repeat(ink with { Label = null }, formula.Raw.Length));
            }
            else
            {
                text.Append(content.Text, start, end - start);
                styles.AddRange(content.Styles.AsSpan(start, end - start));
            }
        }
        return new(text.ToString(), styles.ToImmutable());
    }

    internal static MarkdownLabel? Reference(string name) =>
        name.Length is > 0 and <= 999 && !name.Any(c => char.IsWhiteSpace(c) || c is '[' or ']' or '\\' || char.IsControl(c))
            ? new($"[^{name}]") { FootnoteId = name } : null;

    internal static MarkdownLabel? At(string text, int start)
    {
        if (!text.AsSpan(start).StartsWith("[^")) return null;
        int end = text.IndexOf(']', start + 2, Math.Min(1000, text.Length - start - 2));
        return end < 0 ? null : Reference(text[(start + 2)..end]);
    }

    internal static string? Definition(string text, out int prefix)
    {
        int start = text.Length - text.AsSpan().TrimStart(' ').Length;
        prefix = 0;
        if (start > 3 || At(text, start) is not { } label) return null;
        int end = start + label.Raw.Length;
        if (end >= text.Length || text[end] != ':') return null;
        prefix = text.Length - text.AsSpan(end + 1).TrimStart(" \t").Length;
        return label.FootnoteId;
    }

    internal static IEnumerable<(int Offset, MarkdownLabel Label)> References(Block block)
    {
        for (int i = block.Text.IndexOf('\uFFFC'); i >= 0; i = block.Text.IndexOf('\uFFFC', i + 1))
            if (block.Content.Styles[i].Label is { FootnoteId: not null } label) yield return (i, label);
    }

    // 같은 이름의 정의가 여럿이면 위치에 관계없이 연결하지 않는다.
    // 정의를 못 찾은 참조도 원래 이름을 보이고 그대로 저장한다.
    internal static Document Arrange(Document doc, out ImmutableArray<int> moved, bool sourceOrder = false)
    {
        moved = [];
        if (doc.IsSource || !doc.Text.Contains('\uFFFC') && !doc.Blocks.Any(b => b.Note is { IsUnused: false })) return doc;
        var definitions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < doc.Blocks.Count; i++)
        {
            var block = doc.Blocks[i];
            if (block.Note is not { } note) continue;
            if (!definitions.TryAdd(note.Id, i)) definitions[note.Id] = -1;
        }
        var blocks = doc.Blocks.ToBuilder();
        var numbers = new Dictionary<int, int>();
        var ordered = new List<int>();
        HashSet<string>? unresolved = null;
        for (int i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (!block.Text.Contains('\uFFFC')) continue;
            ImmutableArray<Ink>.Builder? styles = null;
            foreach (var (at, label) in References(block))
            {
                int number = 0;
                if (block.Note == null && definitions.TryGetValue(label.FootnoteId!, out int index) && index >= 0)
                {
                    if (numbers.TryAdd(index, ordered.Count + 1)) ordered.Add(index);
                    number = numbers[index];
                }
                // 중복 정의로 번호를 매기지 못해도 본문에 참조가 있으면 미사용이 아니다.
                else if (block.Note == null)
                    (unresolved ??= new(StringComparer.OrdinalIgnoreCase)).Add(label.FootnoteId!);
                if (number == label.FootnoteNumber) continue;
                styles ??= block.Content.Styles.ToBuilder();
                styles[at] = styles[at] with { Label = label with { FootnoteNumber = number } };
            }
            if (styles != null) blocks[i] = block with { Content = block.Content with { Styles = styles.ToImmutable() } };
        }

        int first = blocks.Count - ordered.Count;
        if (ordered.Where((index, n) => index != first + n || !blocks[index].Path.IsEmpty).Any())
        {
            blocks = MoveToEnd(blocks, numbers, ordered, doc.NewLine, sourceOrder, out moved);
            first = blocks.Count - ordered.Count;
        }

        int pos = 0;
        var returns = ordered.Select(_ => ImmutableArray.CreateBuilder<int>()).ToArray();
        for (int i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (block.Note is { } note)
            {
                int number = i < first ? 0 : i - first + 1;
                bool unused = number == 0 && unresolved?.Contains(note.Id) != true;
                var targets = number == 0 ? ImmutableArray<int>.Empty : returns[number - 1].ToImmutable();
                if (number != note.Number || unused != note.IsUnused || !targets.AsSpan().SequenceEqual(note.Returns.AsSpan()))
                    blocks[i] = block with { Note = note with { Number = number, IsUnused = unused, Returns = targets } };
            }
            else if (block.Text.Contains('\uFFFC'))
                foreach (var (at, label) in References(block))
                    if (label.FootnoteNumber > 0) returns[label.FootnoteNumber - 1].Add(pos + at);
            pos += block.Length + 1;
        }
        var result = moved.IsEmpty ? blocks.ToImmutable() : ContainerPaths.ResolveListBoundaries(blocks, join: false);
        return ReferenceEquals(result, doc.Blocks) ? doc : doc.WithBlocks(result);
    }

    private static ImmutableList<Block>.Builder MoveToEnd(ImmutableList<Block>.Builder blocks,
        Dictionary<int, int> numbers, List<int> ordered, string newline, bool sourceOrder, out ImmutableArray<int> moved)
    {
        var body = ImmutableList.CreateBuilder<Block>();
        var map = ImmutableArray.CreateBuilder<int>(blocks.Count);
        var noteRows = new int[ordered.Count];
        string gap = newline + newline;
        string trailing = blocks[^1].Eol[Markdown.OuterGapStart(blocks[^1], 0)..];
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (!numbers.TryGetValue(i, out int number))
            {
                map.Add(body.Count);
                body.Add(b);
                continue;
            }

            // 첫 블록을 꺼내면 남은 첫 문단이 인용 기호나 글머리를 이어받는다.
            // 함께 끝나는 인용과 항목은 비워 두어 다음 항목의 번호도 유지한다.
            var path = b.Path;
            if (!path.IsEmpty && path[^1].IsStart)
            {
                if (i + 1 < blocks.Count && blocks[i + 1].Path.Shared() >= path.Length)
                {
                    blocks[i + 1] = InheritStart(blocks[i + 1], path);
                }
                else
                {
                    // 소스 모드에는 빈 블록도 필요하지만 편집 중 선택은 원래 정의를 따라간다.
                    if (sourceOrder) map.Add(body.Count);
                    body.Add(new Block(Kind.Body, Rich.Plain(""), b.Eol, "")
                    {
                        Path = path, OriginalPrefix = b.OriginalPrefix,
                        Margins = b.Margins.IsEmpty ? [] : [b.Margins[0].TrimEnd(' ', '\t')]
                    });
                }
            }
            else if (body.Count > 0)
                body[^1] = body[^1] with { Eol = path.IsEmpty ? gap : b.Eol };
            noteRows[number - 1] = map.Count;
            map.Add(0);
        }

        body[^1] = body[^1] with { Eol = gap };
        for (int n = 0; n < ordered.Count; n++)
        {
            int i = ordered[n];
            var note = blocks[i];
            map[noteRows[n]] = body.Count;
            string eol = n + 1 == ordered.Count ? trailing :
                note.Path.IsEmpty && ordered[n + 1] == i + 1 && blocks[i + 1].Path.IsEmpty ? note.Eol : gap;
            // 첫 줄에 남은 추가 들여쓰기가 앞 목록의 연속 문단으로 읽히지 않게 한다.
            body.Add(note.Path.IsEmpty ? note with { Eol = eol } : note with
            {
                Path = [], Margins = [], OriginalPrefix = null, Eol = eol, Source = note.Source?.TrimStart(' ')
            });
        }
        moved = map.ToImmutable();
        return body;
    }

    private static Block InheritStart(Block next, ImmutableArray<PathStep> path)
    {
        // 문단이 첫 줄로 올라가면서 평문이 체크박스나 알림 표식으로 바뀌지 않게 한다.
        if (next.Leaf == Kind.Body && next.Path.Length == path.Length &&
            (path[^1].Kind == ContainerKind.Item && next.Text is ['[', ' ' or 'x' or 'X', ']', ..] ||
             path is [{ Kind: ContainerKind.Quote }] && next.Text.StartsWith("[!", StringComparison.Ordinal)))
            next = next with { Source = null, Lines = [] };
        return next with { Path = [.. path, .. next.Path[path.Length..]] };
    }
}
