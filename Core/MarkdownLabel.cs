namespace Oonmo;

// 화면에서는 한 글자로 이동하고, 저장과 클립보드에는 레이블 대신 원문을 쓴다.
public sealed record MarkdownLabel(string Raw, string? Name = null)
{
    public string? Formula { get; internal init; }
    public string? FootnoteId { get; init; }
    public int FootnoteNumber { get; internal init; }
    public bool IsDefinition => Name != null;
    public string Caption => Formula != null ? "수식" : FootnoteId != null ? FootnoteNumber > 0 ? FootnoteNumber.ToString() : Raw :
        IsDefinition ? $"참조 · {Name}" : "주석";
    public string EditText => Formula ?? FootnoteId ?? (IsDefinition ? Raw : Raw[4..^3]);

    internal Rich AsRich(Ink parent = default) => new("\uFFFC", [parent with { Label = this }]);

    internal MarkdownLabel Edit(string text, string newLine, bool singleLine)
    {
        if (text.ReplaceLineEndings("\n") == EditText.ReplaceLineEndings("\n")) return this;
        text = text.ReplaceLineEndings(newLine);
        if (Formula != null) return MathSyntax.Create(text, Raw[1] == '`');
        if (FootnoteId != null)
            return Footnotes.Reference(text) ?? throw new ArgumentException("공백과 대괄호 없이 각주 이름을 입력하세요.");
        if (IsDefinition)
        {
            if (!Markdown.IsDefinition(text))
                throw new ArgumentException("[이름]: 주소 형식의 참조 정의 하나를 입력하세요.");
            return Markdown.DefinitionLabel(text);
        }
        if (text.Contains("-->", StringComparison.Ordinal))
            throw new ArgumentException("주석 내용에는 닫는 기호 -->를 넣을 수 없습니다.");
        if (singleLine && text.AsSpan().ContainsAny('\r', '\n'))
            throw new ArgumentException("제목과 표 안의 주석은 한 줄로 입력하세요.");
        return new("<!--" + text + "-->");
    }
}
