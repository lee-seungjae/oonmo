using System.Collections.Immutable;

namespace Oonmo;

// 저장하는 값은 이름뿐이다. 번호와 복귀 위치는 현재 본문의 참조 순서로 계산한다.
public sealed record Footnote(string Id)
{
    public int Number { get; internal init; }
    public ImmutableArray<int> Returns { get; internal init; } = [];
}

internal static class Footnotes
{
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

    // 본문과 선택 영역은 같은 블록 순서를 사용한다. 연결이 모호한 정의나 컨테이너 안의
    // 정의는 이동하지 않는다. 정의를 못 찾은 참조도 원래 이름을 보이고 그대로 저장한다.
    internal static Document Arrange(Document doc, out ImmutableArray<int> moved)
    {
        moved = [];
        if (doc.IsSource || !doc.Text.Contains('\uFFFC') && !doc.Blocks.Any(b => b.Note?.Number > 0)) return doc;
        var definitions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < doc.Blocks.Count; i++)
        {
            var block = doc.Blocks[i];
            if (block.Note is not { } note) continue;
            if (!block.Path.IsEmpty || !definitions.TryAdd(note.Id, i)) definitions[note.Id] = -1;
        }
        var blocks = doc.Blocks.ToBuilder();
        var numbers = new Dictionary<int, int>();
        var ordered = new List<int>();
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
                if (number == label.FootnoteNumber) continue;
                styles ??= block.Content.Styles.ToBuilder();
                styles[at] = styles[at] with { Label = label with { FootnoteNumber = number } };
            }
            if (styles != null) blocks[i] = block with { Content = block.Content with { Styles = styles.ToImmutable() } };
        }

        int first = blocks.Count - ordered.Count;
        if (ordered.Where((index, n) => index != first + n).Any())
        {
            var order = Enumerable.Range(0, blocks.Count).Where(i => !numbers.ContainsKey(i)).Concat(ordered).ToArray();
            var map = new int[blocks.Count];
            for (int i = 0; i < order.Length; i++) map[order[i]] = i;
            moved = [.. map];
            string trailing = blocks[^1].Eol;
            blocks = order.Select(i => blocks[i]).ToImmutableList().ToBuilder();
            // 파일 끝의 개행 유무를 유지하고 이동으로 새로 맞닿은 문단만 분리한다.
            for (int i = 0; i < blocks.Count; i++)
            {
                if (i == blocks.Count - 1) blocks[i] = blocks[i] with { Eol = trailing };
                else if (order[i] + 1 != order[i + 1])
                    blocks[i] = blocks[i] with { Eol = doc.NewLine + doc.NewLine };
            }
        }

        int pos = 0;
        var returns = ordered.Select(_ => ImmutableArray.CreateBuilder<int>()).ToArray();
        for (int i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (block.Note is { } note)
            {
                int number = i < first ? 0 : i - first + 1;
                var targets = number == 0 ? ImmutableArray<int>.Empty : returns[number - 1].ToImmutable();
                if (number != note.Number || !targets.AsSpan().SequenceEqual(note.Returns.AsSpan()))
                    blocks[i] = block with { Note = note with { Number = number, Returns = targets } };
            }
            else if (block.Text.Contains('\uFFFC'))
                foreach (var (at, label) in References(block))
                    if (label.FootnoteNumber > 0) returns[label.FootnoteNumber - 1].Add(pos + at);
            pos += block.Length + 1;
        }
        var result = blocks.ToImmutable();
        return ReferenceEquals(result, doc.Blocks) ? doc : doc.WithBlocks(result);
    }
}
