namespace Oonmo;

internal enum TablePasteChoice { Cancel, Text, FirstRowHeader, BlankHeader }

internal sealed partial class TablePasteDialog(TsvTable table)
    : WindowView("붙여넣기", 528, 211 + Math.Min(table.Rows, 5) * 34, 440, 270)
{
    private bool firstRowHeader = true;

    protected override void Opened() => Find("PasteTable")?.Focus();

    private void PasteTable() => Window.Close(firstRowHeader ? TablePasteChoice.FirstRowHeader : TablePasteChoice.BlankHeader);

    private void Shortcut(KeyEvent e)
    {
        if (e.PhysicalKey == PhysicalKey.Escape) { Handled(e); Window.Close(); }
        else if (e.PhysicalKey is PhysicalKey.Enter or PhysicalKey.NumpadEnter &&
            Find("Cancel")?.IsFocused != true && Find("PasteText")?.IsFocused != true)
        {
            Handled(e);
            PasteTable();
        }
    }

    protected override Node Build()
    {
        int rows = Math.Min(table.Rows, 5), columns = Math.Min(table.Columns, 4);
        var preview = Box("column paste-preview");
        int first = firstRowHeader ? 0 : -1;
        for (int r = first; r < rows; r++)
        {
            var row = Box(r == first ? "row paste-row paste-head" : "row paste-row");
            for (int c = 0; c < columns; c++)
            {
                string value = r < 0 ? "" : table[r, c];
                // 미리보기 길이만 제한한다. 실제 셀에는 개행과 탭을 포함한 값을 모두 넣는다.
                if (value.Length > 128) value = value[..(char.IsHighSurrogate(value[127]) ? 127 : 128)] + "…";
                row.Children.Add(Label($"Preview{r}_{c}", value.Replace("\n", " ↵ ").Replace("\t", " ⇥ "), "grow ellipsis paste-value"));
            }
            preview.Children.Add(row);
        }
        var headerOption = new AwAUI.Controls.CheckBox
        {
            Id = "FirstRowHeader", AriaLabel = "첫 행을 머리글로 사용", IsChecked = firstRowHeader,
            IsCheckedChanged = value => { firstRowHeader = value == true; Refresh(); },
            Children = new() { "첫 행을 머리글로 사용" }
        };
        string size = $"{table.Rows:N0}행 × {table.Columns:N0}열";
        if (rows < table.Rows || columns < table.Columns) size += " · 일부만 표시";
        return new Div
        {
            Class = "root dialog", OnKeyDownCapture = Shortcut,
            Children =
            {
                Box("row", Box("title", "표 데이터를 붙여넣을까요?"), Box("grow"), Label("TableSize", size, "small")),
                Box("grow paste-scroll", preview),
                Box("row", headerOption, Box("grow"), Box("small", firstRowHeader ? "" : "빈 머리글 한 행을 추가합니다.")),
                Box("row", ActionButton("Cancel", "취소", () => Window.Close()), Box("grow"),
                    ActionButton("PasteText", "텍스트로 붙여넣기", () => Window.Close(TablePasteChoice.Text)),
                    ActionButton("PasteTable", "표로 붙여넣기", PasteTable, css: "primary"))
            }
        };
    }
}
