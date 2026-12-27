namespace Oonmo;

// 본문 파서와 입력 단축키가 같은 달러 경계를 사용한다.
internal static class MathSyntax
{
    public const string LiteralDollar = "<span>$</span>";

    public static bool Escaped(string text, int at)
    {
        int start = at;
        while (start > 0 && text[start - 1] == '\\') start--;
        return (at - start) % 2 != 0;
    }

    public static MarkdownLabel? Inline(string text, int start)
    {
        if (start + 2 >= text.Length || text[start] != '$' ||
            text[start + 1] == '$' || char.IsWhiteSpace(text[start + 1])) return null;
        int from = start + 1;
        while (from < text.Length && text[from] == '`') from++;
        int ticks = from - start - 1;
        bool inCode = false;
        for (int i = from; i < text.Length && text[i] is not ('\r' or '\n' or '\uFFFC'); i++)
        {
            if (ticks > 0)
            {
                if (text[i] != '`') continue;
                int end = i + 1;
                while (end < text.Length && text[end] == '`') end++;
                if (end - i != ticks) { i = end - 1; continue; }
                if (end >= text.Length || text[end] != '$' || i == from) return null;
                var body = text[from..i];
                if (body.Length >= 2 && body[0] == ' ' && body[^1] == ' ' && !string.IsNullOrWhiteSpace(body))
                    body = body[1..^1];
                return new(text[start..(end + 1)]) { Formula = body };
            }
            // 평문 달러를 감싼 span 안이나 그 너머에서 수식을 닫지 않는다.
            if (text[i] == '<' && text.AsSpan(i).StartsWith(LiteralDollar)) return null;
            if (text[i] == '`') inCode = !inCode;
            if (text[i] != '$' || Escaped(text, i)) continue;
            // 금액 뒤에 붙은 코드 예문의 달러를 닫는 기호로 가져오지 않는다.
            if (inCode) return null;
            // 금액 사이의 공백과 $10~$20의 두 번째 달러는 닫는 기호가 아니다.
            if (char.IsWhiteSpace(text[i - 1]) || i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])) return null;
            return new(text[start..(i + 1)]) { Formula = text[from..i] };
        }
        return null;
    }

    // 두 번째 금액의 첫 숫자를 아직 입력하지 않았을 때도 범위 표기를 수식으로 바꾸지 않는다.
    public static bool PriceRange(string body) =>
        body.Length > 1 && body[^1] is '-' or '~' or '–' or '—' && char.IsAsciiDigit(body[0]) &&
        !body.AsSpan(0, body.Length - 1).ContainsAnyExcept("0123456789,.");

    public static MarkdownLabel Create(string source, bool quoted = false)
    {
        if (string.IsNullOrWhiteSpace(source) || source.AsSpan().ContainsAny('\r', '\n'))
            throw new ArgumentException("인라인 수식은 한 줄로 입력하세요.");
        return new(Wrap(source, quoted)) { Formula = source };
    }

    // GitHub는 수식을 찾기 전에 일반 마크다운을 해석한다. 서식이나 역슬래시가
    // 소비될 수 있으면 공식 대체 문법으로 감싸 TeX 원문을 그대로 전달한다.
    private static string Quoted(string source)
    {
        string ticks = new('`', Markdown.LongestRun(source, '`') + 1);
        string pad = source[0] == '`' || source[^1] == '`' || source[0] == ' ' && source[^1] == ' ' ? " " : "";
        return "$" + ticks + pad + source + pad + ticks + "$";
    }

    private static string Wrap(string source, bool quoted)
    {
        if (quoted || source.Contains('`') || char.IsWhiteSpace(source[0]) || char.IsWhiteSpace(source[^1]) ||
            source.AsSpan().ContainsAny("$*[]<>&~") || source.Contains("__", StringComparison.Ordinal))
            return Quoted(source);
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == '_' && (i == 0 || Markdown.EmphasisBoundary(source, i - 1)) ||
                source[i] == '\\' && (i + 1 == source.Length || !char.IsAsciiLetter(source[i + 1])))
                return Quoted(source);
        }
        return "$" + source + "$";
    }

    public static string Write(MarkdownLabel label, Rich rich, int at)
    {
        if (label.Formula is not { } tex) return label.Raw;
        return Wrap(tex, label.Raw[1] == '`' ||
            at > 0 && (char.IsLetterOrDigit(rich.Text[at - 1]) || rich.Styles[at - 1].Label?.Formula != null) ||
            at + 1 < rich.Length && (char.IsAsciiDigit(rich.Text[at + 1]) || rich.Styles[at + 1].Label?.Formula != null));
    }

    public static bool NeedsProtection(Rich rich, int at)
    {
        string text = rich.Text;
        if (at + 1 >= text.Length || char.IsWhiteSpace(text[at + 1])) return false;
        if (text[at + 1] == '$' || Inline(text, at) != null) return true;
        // 서식 기호나 다음 수식의 여는 달러가 글자와 맞붙는 경우도 보호한다.
        int next = text.AsSpan(at + 1).IndexOfAny('\n', '\uFFFC', '$');
        return next >= 0 && text[at + 1 + next] != '\n' &&
            (next == 0 || !char.IsWhiteSpace(text[at + next]));
    }

    // 문단이나 표 안에서 닫히지 않은 $$금액 같은 줄까지 새 블록으로 나누지 않는다.
    public static bool DisplayStart(string line)
    {
        var text = line.AsSpan().Trim(" \t");
        return text.StartsWith("$$") && (text.Length == 2 || text.Length > 4 && text.EndsWith("$$"));
    }

    public static string? Display(Func<int, string> raw, int start, int end, out int last)
    {
        last = start;
        var first = raw(start).AsSpan().TrimStart(" \t");
        if (!first.StartsWith("$$")) return null;
        var head = first[2..].TrimEnd(" \t");
        if (head.EndsWith("$$")) return head.Length > 2 ? head[..^2].ToString() : null;

        // 여는 줄과 닫는 줄에 식이 붙어 있는지를 각각 판정한다.
        // 기호만 있는 줄은 빼고 식 안의 들여쓰기와 줄 끝 공백은 보존한다.
        var parts = new List<string>();
        if (!head.IsEmpty) parts.Add(first[2..].ToString());
        for (int i = start + 1; i < end; i++)
        {
            string line = raw(i);
            var text = line.AsSpan().Trim(" \t");
            if (text.IsEmpty || text.StartsWith("```") || text.StartsWith("~~~") ||
                text.Length > 2 && text.StartsWith("$$")) break;
            if (text.EndsWith("$$"))
            {
                if (text.Length > 2) parts.Add(line.AsSpan().TrimEnd(" \t")[..^2].ToString());
                last = i;
                return string.Join('\n', parts);
            }
            parts.Add(line);
        }
        return null;
    }
}
