using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;

namespace Oonmo;

// 링크 문구의 글자와 서식이 모두 같을 때만 원래 참조 문법을 다시 쓴다.
// 파일을 열고 나서 연결하는 이미지 디렉터리나 메모리 버퍼는 비교하지 않는다.
internal sealed record ReferenceUse(string Raw, string Text, Mark Outer, bool OuterKey, ImmutableArray<ReferenceUse.Span> Spans)
{
    internal record struct Span(int Length, Mark Marks, bool Key, string? Alt, string? Path, int? Width, string? Comment = null);

    private static IEnumerable<Span> Describe(Rich label)
    {
        foreach (var (a, z, ink) in label.Runs())
            yield return new(z - a, ink.Marks, ink.IsKeycap, ink.Image?.Alt, ink.Image?.Target, ink.Image?.Width, ink.Label?.Raw);
    }

    internal static ReferenceUse Capture(string raw, Rich label, Ink parent) =>
        new(raw, label.Text, parent.Marks, parent.IsKeycap, [.. Describe(label)]);

    internal bool Matches(Rich label) => Text == label.Text && Spans.SequenceEqual(Describe(label));
}

public static partial class Markdown
{
    private sealed class ReferenceTable
    {
        public readonly Dictionary<string, LinkTarget> Targets = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<int, int> LastLine = [];
    }

    private static readonly Regex LabelSpace = new(@"[ \t\r\n\f]+");
    private static string LabelKey(string name) =>
        LabelSpace.Replace(name, " ").Trim(' ').Replace("ẞ", "ss").Replace("ß", "ss");

    // 대괄호는 이스케이프된 경우만 이름에 들어갈 수 있다. 비교 전에 역슬래시를 풀지 않는다.
    private static int LabelEnd(string text, int open)
    {
        for (int i = open + 1; i < text.Length && i - open <= 1000; i++)
        {
            if (text[i] == ']') return i;
            if (text[i] == '[') break;
            if (EscapedPunctuation(text, i)) i++;
        }
        return -1;
    }

    private static Destination? ReadReference(string text, int start, int close, ReferenceTable? table)
    {
        if (table == null) return null;
        int open = text[start] == '!' ? start + 1 : start;
        int end = close + 1;
        string name;
        int last = end < text.Length && text[end] == '[' ? LabelEnd(text, end) : -1;
        if (last >= 0)
        {
            name = text[(end + 1)..last];
            end = last + 1;
            if (name.Length == 0)
            {
                if (LabelEnd(text, open) != close) return null;
                name = text[(open + 1)..close];
            }
        }
        else
        {
            if (LabelEnd(text, open) != close) return null;
            name = text[(open + 1)..close];
        }
        return table.Targets.TryGetValue(LabelKey(name), out var target)
            ? new(close, 0, 0, target.Angled, 0, end, target) : null;
    }

    // 블록을 여는 위치에서만 호출한다. 인용과 목록의 바깥 기호는 이미 제거된 상태다.
    private static bool CollectDefinition(InputLine[] lines, int start, int end, ReferenceTable table, bool whole = false)
    {
        string line = lines[start].Text.TrimStart(' ', '\t');
        // GitHub 각주를 링크 정의로 오인하면 본문에서 각주 내용이 사라진다.
        if (!line.StartsWith('[') || line.StartsWith("[^", StringComparison.Ordinal)) return false;
        int row = start;
        int close;
        while ((close = LabelEnd(line, 0)) < 0)
        {
            if (line.Length > 1000 || row + 1 >= end || lines[row + 1].Blank ||
                line.AsSpan(1).Contains('[') && !line.Contains('\\')) return false;
            line += "\n" + lines[++row].Text;
        }
        if (close + 1 >= line.Length || line[close + 1] != ':') return false;
        string name = LabelKey(line[1..close]);
        if (name.Length == 0) return false;
        line = line[(close + 2)..].TrimStart(' ', '\t');
        if (line.Length == 0 && row + 1 < end) line = lines[++row].Text.TrimStart(' ', '\t');
        if (line.Length == 0) return false;

        bool angled = line[0] == '<';
        int at = 0;
        if (angled)
        {
            at++;
            while (at < line.Length && line[at] != '>')
            {
                if (line[at] == '<') return false;
                at += EscapedPunctuation(line, at) ? 2 : 1;
            }
            if (at == line.Length) return false;
        }
        else if ((at = BareEnd(line, 0)) <= 0) return false;
        string path = line[(angled ? 1 : 0)..at];
        if (angled) at++;
        if (at < line.Length && line[at] is not (' ' or '\t')) return false;

        string rest = line[at..].TrimStart(' ', '\t');
        bool sameLine = rest.Length > 0;
        int titleRow = row;
        if (!sameLine && row + 1 < end) rest = lines[++titleRow].Text.TrimStart(' ', '\t');
        string? title = null;
        if (rest is ['"' or '\'' or '(', ..])
        {
            char terminator = rest[0] == '(' ? ')' : rest[0];
            var value = new StringBuilder(" ");
            int p = 1;
            while (true)
            {
                while (p < rest.Length && rest[p] != terminator && !(terminator == ')' && rest[p] == '('))
                    p += EscapedPunctuation(rest, p) ? 2 : 1;
                value.Append(rest);
                if (p < rest.Length)
                {
                    if (rest[p] == terminator && rest.AsSpan(p + 1).Trim(" \t").IsEmpty)
                    {
                        value.Length -= rest.Length - p - 1;
                        title = value.ToString();
                        row = titleRow;
                    }
                    break;
                }
                if (titleRow + 1 >= end || lines[titleRow + 1].Blank) break;
                value.Append(lines[titleRow].Eol);
                rest = lines[++titleRow].Text;
                p = 0;
            }
        }
        if (sameLine && title == null || whole && row + 1 != end) return false;
        table.Targets.TryAdd(name, ReadLinkTarget(path, title, angled));
        if (!whole) table.LastLine.Add(start, row);
        return true;
    }

    // 검증이 끝난 원문에서 표시용 이름만 꺼낸다. 대소문자와 철자는 원문을 따른다.
    internal static MarkdownLabel DefinitionLabel(string raw)
    {
        string line = raw.ReplaceLineEndings("\n").TrimStart(' ', '\t');
        return new(raw, LabelSpace.Replace(line[1..LabelEnd(line, 0)], " ").Trim());
    }

    // 본문에서 직접 고친 정의도 파일을 읽을 때와 같은 규칙으로 검증한다.
    internal static bool IsDefinition(string text) => AddDefinition(text, new());

    private static bool AddDefinition(string text, ReferenceTable table)
    {
        if (!text.Contains("]:", StringComparison.Ordinal) || text.EndsWith('\n')) return false;
        var lines = Lines.Matches(text).Where(m => m.Length > 0).Select(m => new InputLine(m)).ToArray();
        return !lines[0].Indented && CollectDefinition(lines, 0, lines.Length, table, whole: true);
    }

    private static ReferenceTable DefinitionsIn(IEnumerable<Block> blocks)
    {
        var table = new ReferenceTable();
        foreach (var b in blocks)
            if (b.Leaf == Kind.Definition) AddDefinition(b.DefinitionText, table);
        return table;
    }

    // [^a][r]은 r의 정의가 있으면 ^a를 문구로 쓰는 링크 하나가 된다.
    // 표시 문구가 정의 이름과 같은 일반 링크도 있으므로 실제로 쓸 표기로 판정한다.
    private static bool NeedsFootnoteSpace(Document doc, Block block, int at, int link, ref ReferenceTable? table)
    {
        var rich = block.Content;
        if (link >= rich.Length || rich.Styles[at].Label is not { FootnoteId: not null } note ||
            !rich.Styles[link].HasLinkSyntax) return false;
        table ??= DefinitionsIn(doc.Blocks);
        if (table.Targets.Count == 0) return false;

        int end = link + 1;
        while (end < rich.Length && rich.ContinuesLink(end)) end++;
        string raw = Inline(rich.Slice(at, 1) + rich.Slice(link, end - link), block.Leaf);
        int open = raw.IndexOf(note.Raw, StringComparison.Ordinal);
        return open >= 0 && ReadReference(raw, open, open + note.Raw.Length - 1, table) != null;
    }

    internal static bool IsFootnoteSeparator(Document doc, Block block, int offset)
    {
        ReferenceTable? table = null;
        return offset > 0 && offset < block.Length && block.Text[offset] == ' ' &&
            NeedsFootnoteSpace(doc, block, offset - 1, offset + 1, ref table);
    }

    internal static Document SeparateFootnoteLinks(Document doc, Document? previous, out List<int>? spaces)
    {
        spaces = null;
        if (doc.IsSource || doc.Verbatim != null || !doc.Text.Contains('\uFFFC')) return doc;
        ReferenceTable? table = null;
        var blocks = doc.Blocks.ToBuilder();
        int position = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            int start = position;
            position += block.Length + 1;
            // 정의가 달라지면 같은 문구도 참조 이름이 될 수 있어 이전 문서를 넘기지 않는다.
            if (!block.Text.Contains('\uFFFC') || previous != null && i < previous.Blocks.Count &&
                ReferenceEquals(block.Content, previous.Blocks[i].Content)) continue;
            StringBuilder? text = null;
            ImmutableArray<Ink>.Builder? styles = null;
            int from = 0;
            foreach (var (at, _) in Footnotes.References(block))
            {
                if (!NeedsFootnoteSpace(doc, block, at, at + 1, ref table)) continue;
                (spaces ??= []).Add(start + at + 1);
                int length = at + 1 - from;
                (text ??= new()).Append(block.Text, from, length).Append(' ');
                (styles ??= ImmutableArray.CreateBuilder<Ink>()).AddRange(block.Content.Styles.AsSpan(from, length));
                styles.Add(default);
                from = at + 1;
            }
            if (text == null) continue;
            text.Append(block.Text.AsSpan(from));
            styles!.AddRange(block.Content.Styles.AsSpan(from..));
            blocks[i] = block.Edit(new(text.ToString(), styles.ToImmutable()));
        }
        return spaces == null ? doc : doc.WithBlocks(blocks.ToImmutable());
    }

    // 선택 안에 해당 정의가 들어 있을 때만 클립보드에도 참조 표기를 유지한다.
    internal static Func<string, string, bool> CopiedReferences(IEnumerable<Block> blocks)
    {
        var table = DefinitionsIn(blocks);
        var targets = new Dictionary<string, string?>(ReferenceEqualityComparer.Instance);
        return (raw, url) =>
        {
            if (table.Targets.Count == 0 || raw.Length == 0) return false;
            if (!targets.TryGetValue(raw, out var target))
                targets[raw] = target = new InlineScanner(raw, references: table).DestinationAt(0)?.Reference?.Url;
            return target == url;
        };
    }

    // 사용처와 정의를 따로 붙여넣으면 사용처만 있는 동안에는 일반 글자다.
    // 앞뒤의 평문이나 별표, 직접 지정한 서식은 마크다운으로 다시 해석하지 않는다.
    private static Rich ResolvePlainReferences(Block block, ReferenceTable table)
    {
        var content = block.Content;
        var context = block.Note == null ? InlineContext.Body : InlineContext.Footnote;
        var scanner = new InlineScanner(content.Text, context, table);
        var text = new StringBuilder();
        var styles = ImmutableArray.CreateBuilder<Ink>();
        int start = 0;
        for (int i = 0; i < content.Length; i++)
        {
            if (content.Text[i] is not ('[' or '!') ||
                scanner.DestinationAt(i) is not { Reference: not null } match) continue;
            int end = match.End;
            // 잘라 붙인 정의 조각의 [이름]: 부분을 단축 링크로 만들면 저장할 때
            // 뒤의 공백 엔티티가 주소로 읽혀 의도하지 않은 정의가 생긴다.
            if (end < content.Length && content.Text[end] == ':' && content.Text[i] == '[' &&
                content.Text.AsSpan(0, i).Trim(" \t").IsEmpty && LabelEnd(content.Text, i) == end - 1) continue;
            if (content.Styles.AsSpan(i, end - i).ContainsAnyExcept(default(Ink))) continue;
            var part = Parse(content.Text[i..end], default, 0, default, references: table, context: context);
            text.Append(content.Text, start, i - start).Append(part.Text);
            styles.AddRange(content.Styles.AsSpan(start, i - start));
            styles.AddRange(part.Styles);
            start = end;
            i = end - 1;
        }
        if (start == 0) return content;
        text.Append(content.Text, start, content.Length - start);
        styles.AddRange(content.Styles.AsSpan(start, content.Length - start));
        return new(text.ToString(), styles.ToImmutable());
    }

    // 정의를 확정할 때만 사용처를 다시 읽는다. 문서 전체를 소스 모드로 왕복하면
    // 다른 문단의 편집 상태와 아직 파일에 저장하지 않은 이미지까지 바뀔 수 있다.
    internal static Document RefreshReferences(Document doc)
    {
        var blocks = doc.Blocks.ToBuilder();
        var table = new ReferenceTable();
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (b.Leaf != Kind.Definition) continue;
            string raw = b.Source ?? b.DefinitionText.ReplaceLineEndings(doc.NewLine);
            if (!AddDefinition(raw, table))
            {
                // 불완전한 정의의 이름을 중복 정의에 연결된 단축 링크로 바꾸지 않는다.
                var plain = b.As(Kind.Body);
                blocks[i] = plain with { Source = Serialize(plain, doc.NewLine) };
            }
            else if (!b.IsDefinitionLabel || b.Source == null)
                blocks[i] = b with { Source = raw, Content = DefinitionLabel(raw).AsRich() };
        }
        ReferenceTable? references = table.Targets.Count == 0 ? null : table;
        string[]? fields = null;
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (b.Leaf is Kind.Definition or Kind.Code or Kind.Rule or Kind.Summary) continue;
            Block updated;
            if (b.Cell is { } cell)
            {
                if (cell.Column == 0) fields = b.Source == null ? null : TableFields(b.Source);
                string field = b.Source != null && fields != null && cell.Column < fields.Length
                    ? fields[cell.Column] : CellMarkdown(b.Content);
                if (!field.Contains('[')) continue;
                updated = b with { Content = ParseCell(field, references) };
            }
            else
            {
                if (b.Source == null)
                {
                    if (references != null && b.Text.Contains('['))
                        b = b.Edit(ResolvePlainReferences(b, references));
                    if (!b.Content.HasReferences) continue;
                }
                string raw = Serialize(b, doc.NewLine);
                if (!raw.Contains('[')) continue;
                if (b.Note != null && Footnotes.Definition(raw, out int prefix) != null)
                    updated = b with { Content = ReadFootnote(raw, prefix, default, references), Source = raw };
                else
                {
                    int column = b.Leaf == Kind.Body ? 0 : Prefix.Match(raw).Length;
                    var parsed = ReadParagraph(raw, b.Leaf, column, true, true, default, references);
                    updated = b with { Content = parsed.Content, Lines = parsed.Lines, Source = raw };
                }
            }
            if (!b.Content.HasReferences && !updated.Content.HasReferences) continue;
            // 같은 문단의 독립된 그림은 메모리의 원본과 상대 경로 기준을 유지한다.
            if (b.Content.HasImages)
            {
                var originals = b.Content.Images().Select(pair => pair.Image)
                    .GroupBy(image => (image.Target, image.Reference)).ToDictionary(g => g.Key, g => new Queue<DocumentImage>(g));
                var styles = updated.Content.Styles.ToBuilder();
                foreach (var (at, image) in updated.Content.Images())
                {
                    if (!originals.TryGetValue((image.Target, image.Reference), out var matches) ||
                        !matches.TryDequeue(out var original)) continue;
                    styles[at] = styles[at] with { Image = image with
                    {
                        Directory = original.Directory, DocumentName = original.DocumentName, Data = original.Data
                    } };
                }
                updated = updated with { Content = updated.Content with { Styles = styles.ToImmutable() } };
            }
            blocks[i] = updated;
        }
        return doc.WithBlocks(blocks.ToImmutable());
    }
}
