using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;

namespace Oonmo;

public static partial class Markdown
{
    private const RegexOptions TagOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex DetailsOpening = new(
        @"^(?<tag> {0,3}<details" + HtmlAttributes + @">[ \t]*)(?<inline><summary(?=[ \t\r\n>])[\s\S]*)?\z", TagOptions);
    private static readonly Regex DetailsTitle = new(
        @"^(?<prefix> {0,3}<summary" + HtmlAttributes + @">)(?<text>[^\r\n]*?)(?<suffix></summary[ \t]*>[ \t]*)\z", TagOptions);
    private static readonly Regex DetailsTag = new(@"</?(?:details|summary)(?=[ \t\r\n/>])", TagOptions);

    // open은 값이 false여도 속성이 있으면 펼쳐진다. 다른 속성의 값에 들어간 open은 건드리지 않는다.
    private static IEnumerable<Capture> OpenAttributes(Match tag)
    {
        var keys = tag.Groups["key"].Captures;
        for (int i = 0; i < keys.Count; i++)
            if (keys[i].ValueSpan.Equals("open", StringComparison.OrdinalIgnoreCase))
                yield return tag.Groups["attribute"].Captures[i];
    }

    internal static DetailsInfo ToggleOpen(DetailsInfo info)
    {
        string? tag = info.Opening;
        if (tag != null)
        {
            if (info.Open)
            {
                foreach (var attr in OpenAttributes(DetailsOpening.Match(tag)).Reverse())
                    tag = tag.Remove(attr.Index, attr.Length);
            }
            else tag = tag.Insert(tag.LastIndexOf('>'), " open");
        }
        return info with { Open = !info.Open, Opening = tag };
    }

    private static bool DetailsEnd(string text) =>
        text.AsSpan().Trim(" \t").Equals("</details>", StringComparison.OrdinalIgnoreCase);

    // 블록을 먼저 판별해야 코드 펜스나 표 안의 태그가 바깥 영역을 닫지 않는다.
    // 안쪽부터 묶으면 기존 경로와 본문의 원문을 다시 파싱하지 않고 그대로 쓸 수 있다.
    private static void ReadDetails(ImmutableList<Block>.Builder blocks, ImageOffsets images)
    {
        var starts = new Stack<int>();
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            while (starts.TryPeek(out int top) && b.Path.Shared() < blocks[top].Path.Length) starts.Pop();
            if (b.Leaf != Kind.Body || b.Source is not { } raw) continue;
            if (DetailsOpening.IsMatch(raw) && b.Path is not [.., { Done: not null }])
            {
                starts.Push(i);
                continue;
            }
            if (!DetailsEnd(raw) || !starts.TryPeek(out int first) ||
                b.Path.Length != blocks[first].Path.Length || b.Path.Shared() != b.Path.Length) continue;
            starts.Pop();
            var opening = blocks[first];
            var match = DetailsOpening.Match(opening.Source!);
            bool inline = match.Groups["inline"].Success;
            int heading = inline ? first : first + 1;
            var title = blocks[heading];
            if (heading == i || title.Leaf != Kind.Body || !inline && title.Path.Shared() != b.Path.Length ||
                title.Path.Length != b.Path.Length) continue;
            string source = inline ? match.Groups["inline"].Value : title.Source ?? "";
            var summary = DetailsTitle.Match(source);
            // 빈 줄이 없으면 GitHub가 본문까지 HTML로 읽어 마크다운 서식을 적용하지 않는다.
            if (!summary.Success || heading + 1 < i && title.Eol is "\n" or "\r" or "\r\n") continue;
            // 제목 뒤에 같은 줄로 이어지는 다른 접기 구조까지 제목 글자로 흡수하지 않는다.
            if (DetailsTag.IsMatch(summary.Groups["text"].Value)) continue;
            string text = References.Replace(summary.Groups["text"].Value, m =>
                m.Value == SpaceEntity ? " " : DecodeReference(m));
            if (text.AsSpan().ContainsAny('\r', '\n')) continue;
            // 제목을 평문으로 확정하면 앞서 마크다운으로 읽은 이미지 위치도 함께 제외한다.
            if (images.Paths != null && title.Content.HasImages)
            {
                int before = blocks.Take(heading).Sum(part => part.Content.Images().Count());
                images.Paths.RemoveRange(before, title.Content.Images().Count());
            }
            var info = new DetailsInfo(OpenAttributes(match).Any(), match.Groups["tag"].Value,
                inline ? "" : opening.Eol + title.Margins.FirstOrDefault(),
                blocks[i - 1].Eol + b.Margins.FirstOrDefault() + raw,
                summary.Groups["prefix"].Value, summary.Groups["suffix"].Value);
            blocks[first] = new Block(Kind.Summary, Rich.Plain(text), title.Eol, source)
            {
                Path = opening.Path.Add(PathStep.DetailsStart(info)), Margins = opening.Margins
            };
            int level = opening.Path.Length;
            for (int k = heading + 1; k < i; k++)
            {
                var part = blocks[k];
                blocks[k] = part with { Path = part.Path.Insert(level, new(ContainerKind.Details)) };
            }
            blocks.RemoveAt(i);
            if (!inline) blocks.RemoveAt(heading);
            i = i - (inline ? 1 : 2);
            blocks[i] = blocks[i] with { Eol = b.Eol };
        }
    }

    // 외부 조각에서 접기로 묶이지 않은 태그는 붙여넣을 문서의 태그와 짝을 이루면 안 된다.
    // 해당 문단만 원문 재사용을 끄고 일반 글자와 같은 방식으로 이스케이프한다.
    private static void ProtectLiteralDetails(ImmutableList<Block>.Builder blocks)
    {
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (b.Leaf != Kind.Body || b.Source == null) continue;
            foreach (var match in DetailsTag.EnumerateMatches(b.Text))
            {
                if (b.Content.Styles[match.Index].Has(Mark.Code)) continue;
                blocks[i] = b with { Source = null, Lines = [] };
                break;
            }
        }
    }

    private static string SummaryHtml(string text, DetailsInfo info)
    {
        var html = new StringBuilder(info.SummaryOpening);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '&') html.Append("&amp;");
            else if (c == '<') html.Append("&lt;");
            else if (c == '>') html.Append("&gt;");
            else if (c == '\t') html.Append(TabEntity);
            else if (c == ' ' && (i == 0 || i == text.Length - 1 || text[i - 1] == ' ')) html.Append(SpaceEntity);
            else html.Append(c);
        }
        return html.Append(info.SummaryClosing).ToString();
    }

    private static void CloseDetails(StringBuilder output, Document doc, int last, int shared, List<int> widths)
    {
        var path = doc.Blocks[last].Path;
        for (int d = path.Length - 1; d >= shared; d--)
        {
            if (path[d].Kind != ContainerKind.Details) continue;
            var heading = doc.Blocks[doc.ContainerStart(last, d)];
            if (heading.Details!.Closing is { } end && heading.OriginalPrefix == Prefixes(heading).First)
                output.Append(end);
            else
            {
                string margin = Prefixes(heading, d, widths).Following;
                output.Append(doc.NewLine).Append(margin.TrimEnd()).Append(doc.NewLine).Append(margin).Append("</details>");
            }
        }
    }
}
