using ColorCode;
using ColorCode.Common;
using static Oonmo.CodeHighlight;

namespace Oonmo;

internal sealed class Yaml : ILanguage
{
    public string Id => "yaml";
    public string Name => "YAML";
    public string CssClassName => Id;
    public string? FirstLinePattern => null;
    public bool HasAlias(string lang) => lang == "yml";

    private const string Quoted = """(?:"(?:\\.|[^"\\\r\n])*"|'(?:''|[^'\r\n])*')""";

    public IList<LanguageRule> Rules { get; } = [
        Rule(@"(?<!\S)#[^\r\n]*", ScopeName.Comment),
        // 들여쓰기와 목록 기호를 제외한 키만 표시한다. 값 안의 URL은 키로 읽지 않는다.
        Rule(@"(?:^[ \t]*(?:-[ \t]+)?|(?<=[{,])[ \t]*)(" + Quoted +
            @"[ \t]*|[^\s:#,\[\]{}][^:#,\[\]{}\r\n]*)(?=:(?:\s|$))", ScopeName.JsonKey, 1),
        Rule(Quoted, ScopeName.String),
        Rule(@"(?i:true|false|null|~)(?=[\s,\]}]|$)", ScopeName.JsonConst),
        Rule(@"[-+]?(?:0x[\da-fA-F]+|0o[0-7]+|\d+(?:\.\d*)?(?:[Ee][-+]?\d+)?)(?=[\s,\]}]|$)", ScopeName.Number),
        Rule(@"(?:---|\.\.\.|[-:])(?=\s|$)|[,\[\]{}]", ScopeName.Delimiter),
        Rule(@"[^\s,\[\]{}]+", ScopeName.String)
    ];
}
