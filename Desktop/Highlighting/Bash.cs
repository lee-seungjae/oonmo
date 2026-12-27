using ColorCode;
using ColorCode.Common;
using static Oonmo.CodeHighlight;

namespace Oonmo;

internal sealed class Bash : ILanguage
{
    public string Id => "bash";
    public string Name => "Bash";
    public string CssClassName => Id;
    public string? FirstLinePattern => null;
    public bool HasAlias(string lang) => lang is "sh" or "shell";

    private const string Variable = @"\$(?:\{[^}\r\n]+\}|[A-Za-z_]\w*|[\d@*#?$!-])";

    public IList<LanguageRule> Rules { get; } = [
        Rule(@"(?<![^\s;|&\(\)])#[^\r\n]*", ScopeName.Comment),
        Rule(@"\\.", ScopeName.StringEscape),
        Rule(@"'[^']*'", ScopeName.String),
        // 큰따옴표 안에서만 이스케이프되지 않은 변수 참조를 별도로 강조한다.
        new(@"""(?:\\[\s\S]|(" + Variable + @")|[^""\\$]|\$(?![\w{@*#?$!-]))*""",
            new Dictionary<int, string> { [0] = ScopeName.String, [1] = ScopeName.PowerShellVariable }),
        Rule(Variable + @"|\b[A-Za-z_]\w*(?==)", ScopeName.PowerShellVariable),
        Rule(@"(?<![^\s;|&\(\)])(?:if|then|else|elif|fi|for|in|do|done|while|until|case|esac|function|select|" +
            @"break|continue|return|exit|export|local|declare|readonly|unset)(?=[\s;|&\(\)]|$)", ScopeName.Keyword),
        Rule(@"(?<![^\s;|&\(\)])(?=[\w./-])(?<=^[ \t]*|[;|&\(][ \t]*|\b(?:if|then|else|elif|do|while|until)[ \t]+)" +
            @"[\w./-]+(?=[\s;|&\(\)]|$)", ScopeName.PowerShellCommand),
        Rule(@"&&|\|\||[|<>]", ScopeName.Operator),
        Rule(@"\b\d+\b", ScopeName.Number)
    ];
}
