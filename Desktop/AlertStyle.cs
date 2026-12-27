using AwAUI.Svg;

namespace Oonmo;

// 본문과 두 메뉴에서 같은 제목, 색, 아이콘을 사용한다.
internal sealed class AlertStyle(AlertKind kind, string label, string color, string path)
{
    internal AlertKind Kind => kind;
    internal string Title => kind.ToString();
    internal string Label => label;
    internal Color Ink { get; } = Color.Parse(color);
    internal SvgDocument Icon { get; } = SvgDocument.Parse(
        $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'><path d='{path}' stroke='{color}' fill='none' stroke-width='1.5' stroke-linecap='round' stroke-linejoin='round'/></svg>");

    internal static readonly AlertStyle[] All =
    [
        new(AlertKind.Note, "참고", "#0969DA",
            "M15.2 8A7.2 7.2 0 1 1 .8 8A7.2 7.2 0 1 1 15.2 8 M8 4.5V4.7 M7 7.5H8V11H9"),
        new(AlertKind.Tip, "팁", "#1A7F37",
            "M6 11C6 9 3.5 8.8 3.5 5.5A4.5 4.5 0 1 1 12.5 5.5C12.5 8.8 10 9 10 11 M6 12H10 M7 14.6H9"),
        new(AlertKind.Important, "중요", "#8250DF",
            "M2 1H14Q15 1 15 2V11Q15 12 14 12H7L4 15V12H2Q1 12 1 11V2Q1 1 2 1Z M8 4V6.5 M8 9V9.1"),
        new(AlertKind.Warning, "경고", "#9A6700",
            "M7.2 2Q8 .6 8.8 2L15 13Q15.5 14.5 14 14.5H2Q.5 14.5 1 13Z M8 6V9 M8 11.5V11.6"),
        new(AlertKind.Caution, "주의", "#D1242F",
            "M5 1H11L15 5V11L11 15H5L1 11V5Z M8 4.5V8.5 M8 11.3V11.5")
    ];

    internal static AlertStyle For(AlertKind kind) => All.First(style => style.Kind == kind);
}
