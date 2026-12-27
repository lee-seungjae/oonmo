namespace Oonmo;

// 붙여넣기 미리보기와 표 삽입에 같은 셀 값을 사용한다.
public sealed class TsvTable
{
    private readonly List<string> cells;
    public int Rows => cells.Count / Columns;
    public int Columns { get; }
    public string this[int row, int column] => cells[row * Columns + column];
    internal string NewLine { get; }

    private TsvTable(List<string> cells, int columns, string newLine)
    {
        this.cells = cells;
        Columns = columns;
        NewLine = newLine;
    }

    public static TsvTable? Parse(string text)
    {
        if (!text.Contains('\t') || !text.AsSpan().ContainsAny('\r', '\n') || string.IsNullOrWhiteSpace(text)) return null;
        var cells = new List<string>();
        int columns = 0, rowStart = 0, i = 0;
        while (true)
        {
            if (i < text.Length && text[i] == '"')
            {
                // 엑셀은 탭이나 줄바꿈을 포함한 셀을 따옴표로 감싸고 내부 따옴표를 두 번 쓴다.
                int start = ++i;
                while (true)
                {
                    i = text.IndexOf('"', i);
                    if (i < 0) return null;
                    if (i + 1 == text.Length || text[i + 1] != '"') break;
                    i += 2;
                }
                cells.Add(text[start..i].Replace("\"\"", "\"").ReplaceLineEndings("\n"));
                i++;
                if (i < text.Length && text[i] is not ('\t' or '\r' or '\n')) return null;
            }
            else
            {
                int start = i;
                while (i < text.Length && text[i] is not ('\t' or '\r' or '\n')) i++;
                cells.Add(text[start..i]);
            }

            if (i < text.Length && text[i] == '\t') { i++; continue; }
            int count = cells.Count - rowStart;
            if (columns == 0) columns = count;
            if (columns < 2 || count != columns) return null;
            rowStart = cells.Count;
            if (i == text.Length) break;
            // 마지막 개행은 행 구분자다. 마지막 탭으로 생긴 빈 셀은 그대로 남긴다.
            if (text[i++] == '\r' && i < text.Length && text[i] == '\n') i++;
            if (i == text.Length) break;
        }
        return cells.Count > columns ? new(cells, columns, Markdown.FirstNewLine(text)) : null;
    }
}
