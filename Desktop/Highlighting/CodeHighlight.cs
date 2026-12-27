using System.Text.RegularExpressions;
using ColorCode;
using ColorCode.Common;
using ColorCode.Parsing;

namespace Oonmo;

internal sealed class CodeHighlight(int length) : CodeColorizerBase(null, null)
{
    static CodeHighlight()
    {
        Languages.Load(new Yaml());
        Languages.Load(new Bash());
    }

    internal static LanguageRule Rule(string pattern, string scope, int group = 0) =>
        new(pattern, new Dictionary<int, string> { [group] = scope });

    internal enum Tone : byte { Plain, Comment, Keyword, String, Constant, Function, Tag }

    private static Tone Classify(string scope) => scope switch
    {
        ScopeName.Comment or ScopeName.HtmlComment or ScopeName.XmlComment or ScopeName.XmlDocComment => Tone.Comment,
        ScopeName.Keyword or ScopeName.ControlKeyword or ScopeName.PreprocessorKeyword or ScopeName.PseudoKeyword
            or ScopeName.Operator or ScopeName.PowerShellOperator => Tone.Keyword,
        ScopeName.String or ScopeName.StringCSharpVerbatim or ScopeName.JsonString or ScopeName.HtmlAttributeValue
            or ScopeName.XmlAttributeValue or ScopeName.XmlAttributeQuotes or ScopeName.MarkdownCode => Tone.String,
        ScopeName.HtmlElementName or ScopeName.XmlName or ScopeName.XmlDocTag or ScopeName.CssSelector => Tone.Tag,
        ScopeName.ClassName or ScopeName.Constructor or ScopeName.BuiltinFunction or ScopeName.Intrinsic
            or ScopeName.SqlSystemFunction or ScopeName.PowerShellCommand or ScopeName.Type => Tone.Function,
        ScopeName.PlainText or ScopeName.Delimiter or ScopeName.Brackets => Tone.Plain,
        _ => Tone.Constant
    };

    internal static ILanguage? Resolve(string info)
    {
        if (string.IsNullOrWhiteSpace(info)) return null;
        // 언어 뒤에 붙은 파일 이름 등의 정보는 저장을 위해 원문에 그대로 둔다.
        string id = info.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0];
        return Languages.FindById(id.ToLowerInvariant());
    }

    internal static Tone[] Analyze(Block block)
    {
        if (block.Text.Length == 0 || Resolve(block.Language) is not { } language) return [];
        var highlight = new CodeHighlight(block.Text.Length);
        try
        {
            highlight.languageParser.Parse(block.Text, language, highlight.Write);
            return highlight.colors;
        }
        catch (Exception ex) when (ex is RegexMatchTimeoutException or InvalidOperationException or ArgumentException)
        {
            // 분석에 실패해도 원문은 그대로 읽고 편집할 수 있다.
            return [];
        }
    }

    private readonly Tone[] colors = new Tone[length];
    private int offset;

    protected override void Write(string text, IList<Scope> scopes)
    {
        // 중첩된 범위도 현재 조각의 시작점 기준이다. 같은 글자의 안쪽 색상이 우선한다.
        void Paint(IList<Scope> ranges)
        {
            foreach (var scope in ranges)
            {
                if (scope.Index < 0 || scope.Length <= 0 || scope.Index > text.Length - scope.Length) continue;
                colors.AsSpan(offset + scope.Index, scope.Length).Fill(Classify(scope.Name));
                if (scope.Children is { Count: > 0 }) Paint(scope.Children);
            }
        }

        Paint(scopes);
        offset += text.Length;
    }

    private static Color Foreground(Tone tone) => tone switch
    {
        Tone.Comment => Color.FromRgb(0x6e, 0x77, 0x81),
        Tone.Keyword => Color.FromRgb(0xcf, 0x22, 0x2e),
        Tone.String => Color.FromRgb(0x0a, 0x30, 0x69),
        Tone.Function => Color.FromRgb(0x82, 0x50, 0xdf),
        Tone.Tag => Color.FromRgb(0x11, 0x63, 0x29),
        _ => Color.FromRgb(0x05, 0x50, 0xae)
    };

    internal static void Add(ParagraphBuilder builder, Block block, TextStyle style)
    {
        var colors = Analyze(block);
        if (colors.Length == 0)
        {
            builder.AddText(block.Text);
            return;
        }
        for (int start = 0; start < colors.Length;)
        {
            var tone = colors[start];
            int end = start + 1;
            while (end < colors.Length && colors[end] == tone) end++;
            if (tone != Tone.Plain)
                builder.PushStyle(new TextStyle
                {
                    FontFamilies = style.FontFamilies, FontSize = style.FontSize, Color = Foreground(tone)
                });
            builder.AddText(block.Text.AsSpan(start, end - start));
            if (tone != Tone.Plain) builder.Pop();
            start = end;
        }
    }
}
