using AwAUI.Desktop;
using Oonmo;
using static Checks;

internal static class TablePaste
{
    private const string Sample = "이름\t부서\t직급\r\n김철수\t개발팀\t대리\r\n이영희\t디자인팀\t과장\r\n";

    internal static void Model()
    {
        foreach (string other in new[] { "", "일반\n문단", "1\t2", "1\t2\r\n", "1\n2\t3", "1\t2\n3",
            "1\t2\n3\t4\t5", "\t\n\t", "\"1\n2\"\t3\n", "\"1\t2\"\n3\t4", "1\t2\n3\t\"열림", "\"A\"B\tC\nD\tE" })
            Eq(TsvTable.Parse(other) == null, true, "표 선택을 제안하지 않는 입력 " + other);

        foreach (string nl in new[] { "\n", "\r", "\r\n" })
        {
            const string rows = "열1\t열2\t열3\n\t\"첫 줄\n둘째\t줄\"\"끝\"\"\"\t\n\t\t";
            var data = TsvTable.Parse(rows.ReplaceLineEndings(nl) + nl)!;
            Eq((data.Rows, data.Columns, data[1, 1]), (3, 3, "첫 줄\n둘째\t줄\"끝\""), "따옴표 안의 개행과 탭, 겹따옴표 복원");
            Eq((data[1, 0], data[1, 2], data[2, 2]), ("", "", ""), "첫 셀과 마지막 셀 및 빈 행 보존");
            var editor = new Editor(Markdown.Read(""));
            editor.PasteTable(data, true);
            Eq(editor.Doc.NewLine, nl, "빈 문서는 첫 개행을 따름");
            Eq(Markdown.Read(Markdown.Write(editor.Doc)).Text, editor.Doc.Text, "셀 안의 줄바꿈과 빈칸 저장 후 재열기");
            var text = data.ToTextFragment();
            Eq(text.Text, rows, "텍스트에서는 따옴표와 셀 안의 개행, 빈 행의 탭까지 유지");
            Eq(Markdown.ReadFile(Markdown.WriteSource(text)).Text, rows, "텍스트로 저장 후 다시 열어도 빈 셀과 탭 유지");
        }

        const string raw = "**항목**\tA|B\r\n[글](a)\t\"한 줄\r\n두 줄\"";
        var table = TsvTable.Parse(raw)!;
        foreach (bool header in new[] { true, false })
        {
            var editor = new Editor(Markdown.Read("앞선택뒤"));
            editor.Select(3, 1);
            editor.PasteTable(table, header);
            var doc = editor.Doc;
            int first = header ? 1 : 3;
            Eq((doc.Blocks[0].Text, doc.Blocks[^1].Text, doc.NewLine), ("앞", "뒤", "\n"), "선택을 표로 교체하고 양옆 문단과 기존 개행 유지");
            Eq((doc.Blocks[first].Cell?.Header, doc.Blocks[first].Text), ((bool?)header, "**항목**"), "머리글을 해제해도 첫 데이터 행 유지");
            Eq(doc.Blocks[1].Text, header ? "**항목**" : "", "머리글 위치 확인");
            Eq(doc.Blocks[first + 3].Text, "한 줄\n두 줄", "셀 안 줄바꿈");
            var read = Markdown.ReadFile(Markdown.Write(doc));
            Eq(read.Text, doc.Text, "마크다운 기호와 파이프가 있는 표 재열기");
            Eq(read.Blocks.SelectMany(b => b.Content.Styles).All(s => s == default), true, "붙여넣은 셀 값은 평문");
            editor.Undo();
            Eq((editor.Doc.Text, editor.Anchor, editor.Caret), ("앞선택뒤", 3, 1), "한 번에 본문과 역방향 선택 복원");
            editor.Redo();
            Eq(editor.Doc.Text, doc.Text, "표 다시 붙여넣기");
        }
    }

    internal static void Window(DesktopApplicationLifetime lifetime, MainWindow window, Action<string> open)
    {
        var model = window.Model;
        var clipboard = (HeadlessClipboard)window.Clipboard;
        var ctrl = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        void Copy(string text)
        {
            clipboard.ClearAsync().GetAwaiter().GetResult();
            clipboard.SetTextAsync(text).GetAwaiter().GetResult();
        }
        void Paste(bool plain = false)
        {
            window.KeyDown(PhysicalKey.KeyV, plain ? ctrl | KeyModifiers.Shift : ctrl);
            window.KeyUp(PhysicalKey.KeyV);
            WaitForUi(() => !model.Busy || lifetime.Windows.Any(w => w.Content is TablePasteDialog));
        }
        TablePasteDialog Dialog() => lifetime.Windows.Select(w => w.Content).OfType<TablePasteDialog>().Single();
        void Capture(TablePasteDialog dialog, string name)
        {
            if (Environment.GetEnvironmentVariable("OONMO_TSV_PREVIEW") is not { } prefix) return;
            using var frame = dialog.Capture();
            PngCodec.Save(frame, prefix + name + ".png");
        }

        open("앞선택뒤");
        var editor = model.Editor;
        editor.Select(3, 1);
        Copy(Sample);
        using (var image = SampleImage(window.Surface, 16, 16))
            clipboard.SetImageAsync(image).GetAwaiter().GetResult();
        Eq((clipboard.Text, clipboard.ImageSize != null), (Sample, true), "엑셀처럼 텍스트와 그림을 함께 제공");
        int imageReads = clipboard.ImageReadCount;
        Paste();
        var dialog = Dialog();
        Eq(clipboard.ImageReadCount, imageReads, "표를 먼저 제안하고 그림을 읽지 않음");
        Capture(dialog, "header");
        Eq((editor.SelectedText, model.Dirty), ("선택", false), "대화상자에서는 문서를 바꾸지 않음");
        dialog.Click("FirstRowHeader");
        Capture(dialog, "blank");
        Eq(dialog.Visible("Preview-1_0"), true, "빈 머리글 미리보기");
        dialog.KeyDown(PhysicalKey.Escape);
        WaitForUi(() => !model.Busy);
        Eq((editor.SelectedText, editor.CanUndo, window.Surface.IsFocused), ("선택", false, true), "Esc로 취소하면 선택과 포커스 유지");
        Copy(Sample);
        Paste();
        Dialog().KeyDown(PhysicalKey.Enter);
        WaitForUi(() => !model.Busy);
        Eq((editor.Current.Cell?.Header, editor.Current.Text), ((bool?)true, "이름"), "Enter로 첫 행을 머리글로 붙여넣기");
        model.Undo();
        Eq(editor.SelectedText, "선택", "선택을 표로 교체한 뒤 실행 취소");
        Paste();
        dialog = Dialog();
        dialog.Click("FirstRowHeader");
        dialog.Click("PasteTable");
        WaitForUi(() => !model.Busy);
        Eq((editor.Current.Text, editor.Doc.Blocks[4].Text), ("", "이름"), "빈 머리글 다음에 첫 행 삽입");

        void PasteText(string value)
        {
            Copy(value);
            Paste();
            Dialog().Click("PasteText");
            WaitForUi(() => !model.Busy);
        }

        string rows = Sample.TrimEnd('\r', '\n').ReplaceLineEndings("\n");
        foreach (string nl in new[] { "\n", "\r\n", "\r" })
        {
            open("");
            PasteText(Sample.ReplaceLineEndings(nl));
            var doc = model.Editor.Doc;
            Eq(doc.Blocks.Count, 1, "텍스트로 붙여넣으면 빈 문단 없이 모든 행을 한 문단에 삽입");
            Eq((doc.Text, model.Editor.Caret), (rows, rows.Length), "마지막 행 구분자는 빼고 마지막 셀 뒤에 커서 배치");
            string saved = Markdown.WriteSource(doc);
            Eq(saved, rows.Replace("\n", "  " + nl), "행 사이에 빈 줄 없이 원래 개행으로 저장");
            var reopened = Markdown.ReadFile(saved);
            Eq((reopened.Blocks.Count, reopened.Text), (1, rows), "다시 열어도 문단 수와 탭, 줄바꿈 유지");
        }

        const string text = "**글**\t2\n3\t4";
        open("앞선택뒤");
        editor = model.Editor;
        editor.Select(3, 1);
        PasteText(text);
        Eq((editor.Current.Text, editor.Caret), ("앞" + text + "뒤", 1 + text.Length), "선택 영역에 탭과 서식 기호를 평문으로 삽입");
        Eq(Markdown.ReadFile(Markdown.WriteSource(editor.Doc)).Text, editor.Doc.Text, "다시 열어도 마크다운 기호 유지");
        model.Undo();
        Eq((editor.Doc.Text, editor.Anchor, editor.Caret), ("앞선택뒤", 3, 1), "한 번에 역방향 선택까지 복원");
        open("");
        Paste(plain: true);
        Eq((model.Busy, model.Editor.Doc.Text, model.Editor.Doc.Blocks.Count), (false, text, 2),
            "Ctrl+Shift+V는 대화상자 없이 줄마다 별도 문단으로 삽입");

        open("~~~\n코드\n~~~");
        Paste();
        Eq((model.Busy, model.Editor.Current.Text), (false, text + "코드"), "코드에는 평문 붙여넣기");
        open("| 열 |\n| --- |\n| 값 |");
        Paste();
        Eq((model.Busy, model.Editor.Doc.Blocks.Count), (false, 2), "기존 표에 다른 표를 삽입하지 않음");
        open("");
        model.SetSourceMode(true);
        Paste();
        Eq((model.Busy, model.Editor.Doc.Text), (false, text), "소스 모드에는 평문 붙여넣기");
        model.SetSourceMode(false);
        open("");
        Copy("**기존**\t2\n3");
        Paste();
        Eq((model.Busy, model.Editor.Current.Content.Styles[0].Marks), (false, Mark.Bold), "열 수가 맞지 않으면 기존 마크다운 붙여넣기");
        open("");
        string longName = new string('가', 127) + "😊";
        Copy(string.Join("\n", Enumerable.Range(0, 8).Select(i => $"{longName}\t둘\t셋\t넷\t{i}")));
        Paste();
        dialog = Dialog();
        dialog.Native.SetClientSizeAndScale(new(440, 270), dialog.Native.RenderScale);
        PumpUi();
        Capture(dialog, "small");
        Eq(dialog.Get("PasteTable").GetBoundingClientRect().Bottom < 270, true, "작은 창에서도 붙여넣기 버튼 유지");
        dialog.Click("PasteTable");
        WaitForUi(() => !model.Busy);
        Eq((model.Editor.Doc.Blocks.Count, model.Editor.Current.Text, model.Editor.Doc.Blocks[^1].Text), (40, longName, "7"),
            "미리보기에서 줄인 긴 셀과 표시하지 않은 행과 열까지 모두 붙여넣기");
        open("~~~\n1\t2\n3\t4\n~~~");
        model.Editor.Select(0, model.Editor.Doc.Text.Length);
        model.Copy(false);
        WaitForUi(() => !model.Busy);
        open("");
        Paste();
        Eq((model.Busy, model.Editor.Current.Kind), (false, Kind.Code), "내부 코드 복사는 표 후보보다 우선");
        clipboard.ClearAsync().GetAwaiter().GetResult();
    }
}
