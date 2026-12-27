namespace Oonmo;

// 구문 강조와 같은 언어 목록과 별칭을 쓴다. C와 C++는 강조 규칙만 공유한다.
internal sealed record CodeLanguage(string Id, string Name, bool Custom = false)
{
    internal static readonly CodeLanguage Plain = new("", "일반 텍스트");
    private static readonly CodeLanguage C = new("c", "C");
    private static readonly Dictionary<string, CodeLanguage> Known = CodeHighlight.Supported.ToDictionary(
        lang => lang.Id, lang => lang.Id switch
        {
            "c#" => new CodeLanguage("csharp", lang.Name),
            "f#" => new CodeLanguage("fsharp", lang.Name),
            "typescript" => new CodeLanguage(lang.Id, "TypeScript"),
            _ => new CodeLanguage(lang.Id, lang.Name)
        });
    private static readonly CodeLanguage[] Ordered = Known.Values.Append(C)
        .OrderBy(lang => lang.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    internal static CodeLanguage From(string id) => id.ToLowerInvariant() switch
    {
        "" or "text" or "plaintext" or "txt" => Plain,
        "c" => C,
        _ => CodeHighlight.Resolve(id) is { } lang ? Known[lang.Id] : new(id, id, Custom: true)
    };

    internal static IEnumerable<CodeLanguage> Search(string input, CodeLanguage current)
    {
        string query = input.Trim();
        if (query.Length == 0)
        {
            yield return Plain;
            if (current != Plain) yield return current;
            foreach (var lang in Ordered)
                if (lang != current) yield return lang;
            yield break;
        }

        var match = From(query);
        if (!match.Custom) yield return match;
        foreach (var lang in Ordered.Prepend(Plain))
        {
            if (lang == match) continue;
            if (lang.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                lang.Id.Contains(query, StringComparison.OrdinalIgnoreCase)) yield return lang;
        }
        if (match.Custom && !query.Contains('`') && !query.Any(char.IsWhiteSpace) &&
            query.ToLowerInvariant() is not ("math" or "mermaid")) yield return match;
    }
}
