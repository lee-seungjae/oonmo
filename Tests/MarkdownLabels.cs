using System.IO.Compression;
using AwAUI.Desktop;
using Oonmo;
using static Checks;

static class MarkdownLabels
{
    public static void Model()
    {
        CommentBreaks();
        const string memo = "<!-- 작성 중 -->";
        const string hidden = "<!--\r\n**작성 메모**\r\n\r\n# 제목\r\n- ![그림](https://example.org/test.png)\r\n[r]: /hidden\r\n-->";
        const string source = "앞" + memo + "뒤\r\n\r\n" + hidden + "\r\n다음 [r]";
        var e = new Editor(Markdown.ReadFile(source));
        Eq(e.Doc.Text, "앞\uFFFC뒤\n\uFFFC\n다음 [r]", "한 줄과 여러 줄 주석을 각각 한 글자로 읽음");
        Eq(e.Doc.Blocks.Any(b => b.Content.HasImages), false, "주석 안의 이미지 요청 방지");
        Eq(new SearchResults(e.Doc, "작성").Matches.Length, 0, "본문 찾기에서 주석 제외");
        e.Move(3);
        e.Insert("끝", false);
        Eq(Markdown.Write(e.Doc), source.Replace("뒤", "뒤끝"), "주석과 같은 줄 편집 후 원문과 줄 끝 보존");
        e.Move(1);
        Eq(e.Step(true), 2, "주석을 한 글자로 건너뜀");
        e.Delete(false);
        Eq(e.Current.Text, "앞뒤끝", "Delete로 주석 전체 삭제");
        e.Undo();
        e.Select(1, 2);
        Eq(e.SelectedLabel?.Caption, "주석", "레이블 이름");
        Eq(e.SelectedText, memo, "클립보드 평문에는 주석 원문 보존");
        var clip = e.CopySelection();
        e.EditLabel(" 수정\n한글 ");
        Eq(Markdown.Write(e.Doc), source.Replace(memo, "<!-- 수정\r\n한글 -->").Replace("뒤", "뒤끝"), "여러 줄로 편집");
        Eq(Markdown.ReadFile(Markdown.Write(e.Doc)).Text, e.Doc.Text, "인라인 여러 줄 주석 다시 열기");
        e.Undo();
        e.SetSourceMode(true);
        Eq(e.SelectedText, memo, "소스 모드에서 선택한 주석에 대응");
        e.Insert("<!-- 수정 -->", false);
        e.SetSourceMode(false);
        Eq(e.Doc.PlainText.StartsWith("앞<!-- 수정 -->뒤끝"), true, "소스에서 바꾼 주석 반영");
        e.Move(2);
        e.Paste(clip);
        Eq(e.Current.Text, "앞\uFFFC\uFFFC뒤끝", "이웃한 주석도 따로 붙여넣음");
        Eq(Markdown.Write(e.Doc).StartsWith("앞<!-- 수정 -->" + memo + "뒤끝"), true, "주석 순서 보존");
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, e.Doc);
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        Eq(Markdown.Write(RecoveryFormat.Read(archive)), Markdown.Write(e.Doc), "임시 복구본의 주석 보존");

        foreach (string input in new[] { "`<!-- 메모 -->`", "    <!-- 메모 -->", "~~~\n<!-- 메모 -->\n~~~", @"\<!-- 메모 -->" })
            Eq(Markdown.Read(input).Text, "<!-- 메모 -->", "코드와 이스케이프한 주석은 글자 " + input);
        foreach (string input in new[] { "> <!--\n> - 숨김\n> -->", "- <!--\n  # 숨김\n  -->", "<!--a--><!--b-->" })
        {
            var doc = Markdown.Read(input);
            Eq(doc.Blocks.Single().Content.Styles.All(s => s.Label != null), true, "컨테이너와 연속 주석");
            Eq(Markdown.Write(doc), input, "주석 원문 보존");
        }

        var inline = new Editor(Markdown.ReadFile("앞" + hidden + "뒤"));
        Eq(inline.Doc.Text, "앞\uFFFC뒤", "문장 중간의 여러 줄 주석 안에서도 블록과 이미지 무시");
        inline.ReplaceMatches(new SearchResults(inline.Doc, "뒤"), "끝");
        Eq(Markdown.Write(inline.Doc), "앞" + hidden + "끝", "인라인 여러 줄 주석 옆만 바꾸기");
        inline.Select(1, 2);
        inline.SetSourceMode(true);
        Eq(inline.SelectedText, hidden.ReplaceLineEndings("\n"), "여러 줄 주석과 소스 선택 대응");

        const string lines = "<!--첫 줄\n**둘째**-->";
        var heading = new Editor(Markdown.Read("# 앞뒤"));
        heading.Move(1);
        heading.Paste(lines);
        Eq(heading.Doc.Text, "앞\n\uFFFC\n뒤", "여러 줄 주석은 제목과 분리");
        Eq(Markdown.Read(Markdown.Write(heading.Doc)).Text, heading.Doc.Text, "제목에 붙여넣은 주석의 경계 유지");
        var cell = new Editor(Markdown.Read("| 제목 |\n| --- |\n| 앞뒤 |"));
        cell.Move(cell.Doc.Start(1) + 1);
        cell.Paste(lines);
        Eq(cell.Current.Text, "앞" + lines + "뒤", "여러 줄 주석을 셀 안에 글자로 붙여넣음");
        Eq(Markdown.Read(Markdown.Write(cell.Doc)).Text, cell.Doc.Text, "셀과 주석 원문 보존");
        cell.Undo();
        cell.Paste("<!--한 줄-->");
        Eq(cell.Current.Text, "앞\uFFFC뒤", "한 줄 주석은 셀 안에서도 레이블로 표시");
        Eq(Markdown.Read(Markdown.Write(cell.Doc)).Text, cell.Doc.Text, "셀 주석 저장 후 재열기");

        cell.Select(cell.Doc.Start(1) + 1, cell.Doc.Start(1) + 2);
        cell.EditLabel("가|나");
        cell.SetSourceMode(true);
        Eq(cell.SelectedText, @"<!--가\|나-->", "표에서 이스케이프한 주석의 소스 범위");

        var adjacent = new Editor(Markdown.ReadFile("첫째\n\n[r]: /q\n\n끝"));
        adjacent.Select(0, adjacent.Doc.Start(1));
        adjacent.Insert("교체", false);
        Eq(Markdown.Write(adjacent.Doc), "교체\n\n[r]: /q\n\n끝", "정의 직전까지 선택을 바꿔도 정의 유지");
        adjacent.Move(adjacent.Doc.Start(1) + 1);
        adjacent.Insert("다음", false);
        Eq(Markdown.Write(adjacent.Doc), "교체\n\n[r]: /q\n\n다음\n\n끝", "정의 뒤 글자 입력은 별도 문단");
        var typed = new Editor(Markdown.Read("[안내][문서]\n\n끝"));
        typed.Move(typed.Doc.Text.Length);
        typed.Enter();
        typed.Insert("[문서]: /guide");
        typed.CommitDefinition();
        Eq(typed.Current.Content.Styles.Single().Label?.Caption, "참조 · 문서", "직접 입력 후 저장하면 레이블로 확정");
        Eq(typed.Caret, typed.Doc.Text.Length, "정의 확정으로 본문 길이가 바뀌어도 캐럿 유지");

        const string refs = "[안내][문서] 문서 [나][자료] ![그림][문서]\n\n[문서]: guide.md \"문서 제목\"\n[자료]: /b";
        var links = new Editor(Markdown.ReadFile(refs));
        Eq(links.ReplaceMatches(new SearchResults(links.Doc, "문서"), "자료"), 1, "모두 바꾸기는 본문에 보이는 글자만 교체");
        Eq(Markdown.Write(links.Doc), refs.Replace(" 문서 ", " 자료 "), "참조 라벨과 제목은 그대로 보존");
        var body = Markdown.Read(Markdown.Write(links.Doc)).Blocks[0];
        Eq(body.Content.Styles[0].Link, "guide.md", "첫 참조 사용처 유지");
        Eq(body.Content.Styles[6].Link, "/b", "다른 참조 이름과 충돌 방지");
        Eq(body.Content.Images().Single().Image.Target, "guide.md", "참조 이미지 유지");
        links.SetSourceMode(true);
        Eq(new SearchResults(links.Doc, "문서").Matches.Length, 4, "소스 모드에서는 사용처와 정의를 모두 검색");
    }

    private static void CommentBreaks()
    {
        const string memo = "<!-- 주석 -->";
        foreach (var (first, rest) in new[] { ("", ""), ("- ", "  "), ("5. ", "   "), ("> ", "> "), ("> - ", ">   ") })
        {
            var editor = new Editor(Markdown.ReadFile(first + memo));
            editor.Move(1);
            editor.Enter(lineBreak: true);
            editor.Insert("본문");
            editor.Select(2, 4);
            editor.Toggle(Mark.Bold);
            string saved = Markdown.Write(editor.Doc);
            Eq(saved, first + memo + "\n" + rest + "<br>**본문**", "주석 다음 줄에 강제 개행과 서식 기록");
            var block = Markdown.ReadFile(saved).Blocks.Single();
            Eq(block.Text, "\uFFFC\n본문", "주석과 본문을 한 문단으로 복원");
            Eq(block.Path.SequenceEqual(editor.Current.Path), true, "주석이 있는 목록과 인용의 경로 유지");
            Eq(block.Content.Styles[0].Label?.Raw, memo, "주석 레이블 원문 유지");
            Eq(block.Content.Styles[2].Marks, Mark.Bold, "주석 다음 줄의 굵게 유지");
        }

        const string lines = "<!--첫 줄\r\n\r\n# 숨김\r\n-->";
        var multi = new Editor(Markdown.ReadFile(lines + "\r\n다음 문단"));
        multi.Move(1);
        multi.Enter(lineBreak: true);
        multi.Enter(lineBreak: true);
        multi.Insert("본문");
        string raw = lines + "\r\n<br><br>본문\r\n\r\n다음 문단";
        Eq(Markdown.Write(multi.Doc), raw, "여러 줄 주석 뒤 연속 개행과 다음 문단 분리");
        var reopened = new Editor(Markdown.ReadFile(raw));
        Eq(reopened.Current.Text, "\uFFFC\n\n본문", "연속 개행을 한 번씩만 복원");
        Eq(reopened.Doc.Blocks[1].Text, "다음 문단", "기존 문단 경계 유지");
        Eq(Markdown.Write(reopened.Doc), raw, "재저장 시 주석과 개행 원문 유지");
        reopened.Move(reopened.Current.Length);
        reopened.Insert("!");
        Eq(Markdown.Write(reopened.Doc), raw.Replace("본문", "본문!"), "재편집 시 개행 중복 방지");

        const string kept = memo + "\n<br>__본문__  \n";
        var later = new Editor(Markdown.Read(kept + "끝"));
        later.Move(later.Current.Length);
        later.Insert("!");
        Eq(Markdown.Write(later.Doc), kept + "끝!", "뒤쪽 줄만 수정하면 주석과 첫 줄의 서식 표기 보존");

        foreach (string gap in new[] { "\n", "  \n", "\n\n", "\n\n<br>", "<br>첫 줄\n", "\n<br/>" })
        {
            string source = memo + gap + "본문";
            var doc = Markdown.Read(source);
            Eq(doc.Blocks.Count, 2, "표식이 없거나 빈 줄이 있는 기존 문단 분리");
            Eq(Markdown.Write(doc), source, "편집하지 않은 주석 뒤 원문 유지");
        }
        var next = new Editor(Markdown.Read(memo + "\n본문"));
        next.Move(next.Doc.Start(1));
        next.Enter(lineBreak: true);
        Eq(Markdown.Write(next.Doc), memo + "\n\n<br>본문", "별도 문단 첫머리의 줄바꿈은 주석과 분리");

        var inline = new Editor(Markdown.ReadFile("앞" + memo));
        inline.Move(2);
        inline.Enter(lineBreak: true);
        inline.Insert("뒤");
        Eq(Markdown.Write(inline.Doc), "앞" + memo + "  \n뒤", "문장 중간 주석 뒤에는 공백 두 칸 유지");
    }

    public static void Window(DesktopApplicationLifetime lifetime)
    {
        var window = new MainWindow(new RemoteImageSource());
        var model = window.Model;
        var files = new TestDialogs();
        model.Dialogs = files;
        window.Show();
        WaitForUi(() => !model.Busy);
        var surface = window.Surface;
        var editor = surface.Editor;
        editor.Paste("앞<!--메모-->뒤\n\n[문서]: /a");
        PumpUi();
        void CheckLabel(int at, Color background, Color ink)
        {
            using var frame = window.Capture();
            var box = surface.GetTextBounds(at, 1);
            var p = ToWindow(surface, box.TopLeft);
            float scale = (float)window.Native.RenderScale;
            Color Pixel(float x, float y) => frame.GetPixel((int)((p.X + x) * scale), (int)((p.Y + y) * scale));
            Eq(Pixel(4, box.Height / 2), background, "레이블 왼쪽 여백의 배경색");
            // 테두리를 제외하고 글자 획을 찾는다. 안티앨리어싱으로 배경색이 섞일 수 있다.
            for (int y = 3; y < box.Height - 3; y++)
                for (int x = 7; x < box.Width - 7; x++)
                {
                    var pixel = Pixel(x, y);
                    if (Math.Abs(pixel.R - ink.R) < 0.1f && Math.Abs(pixel.G - ink.G) < 0.1f &&
                        Math.Abs(pixel.B - ink.B) < 0.1f) return;
                }
            throw new Exception("레이블 안에서 지정한 글자색을 찾지 못했습니다.");
        }
        CheckLabel(1, Color.Parse("#DEE7E3"), Color.Parse("#546A61"));
        CheckLabel(editor.Doc.Start(1), Color.Parse("#DEE7E3"), Color.Parse("#546A61"));

        void Click(int at)
        {
            var point = surface.Element!.GetBoundingClientRect().TopLeft + surface.GetTextBounds(at, 1).Center;
            window.MouseMove(point);
            window.MouseDown(point);
            window.MouseUp(point);
        }
        LabelDialog Dialog()
        {
            WaitForUi(() => lifetime.Windows.Any(w => w.Content is LabelDialog));
            return lifetime.Windows.Select(w => w.Content).OfType<LabelDialog>().Single();
        }
        Click(1);
        Eq(editor.SelectedLabel?.Caption, "주석", "한 번 클릭하면 주석 선택");
        CheckLabel(1, Color.Parse("#A4B9B0"), Color.Parse("#33483F"));
        Click(1);
        var dialog = Dialog();
        Eq(dialog.Input("SourceBox").Value, "메모", "더블클릭 시 주석 내용만 편집");
        dialog.Fill("SourceBox", "잘못된 --> 내용");
        dialog.Click("ApplyButton");
        Eq(dialog.Window.IsVisible, true, "주석을 중간에 닫으면 편집 창 유지");
        dialog.Fill("SourceBox", "수정");
        dialog.Click("ApplyButton");
        WaitForUi(() => !model.Busy);
        Eq(editor.SelectedLabel?.Raw, "<!--수정-->", "편집 창의 변경 적용");
        Click(editor.Doc.Start(1));
        Eq(editor.SelectedLabel?.Caption, "참조 · 문서", "정의 한 번 클릭");
        window.KeyDown(PhysicalKey.F2);
        dialog = Dialog();
        Eq(dialog.Input("SourceBox").Value, "[문서]: /a", "F2로 참조 정의 편집");
        dialog.Fill("SourceBox", "[문서]: /b");
        dialog.KeyDown(PhysicalKey.Escape);
        WaitForUi(() => !model.Busy);
        Eq(editor.SelectedLabel?.Raw, "[문서]: /a", "취소 시 원문 유지");

        files.NextOpen = new MemoryFile("메모.md", "<!-- 주석 -->");
        model.LoadFixture();
        WaitForUi(() => !model.Busy);
        surface.Focus();
        model.Editor.Move(1);
        window.KeyDown(PhysicalKey.Enter, KeyModifiers.Shift);
        window.KeyUp(PhysicalKey.Enter, KeyModifiers.Shift);
        window.TextInput("본문");
        model.Save();
        WaitForUi(() => !model.Busy);
        model.LoadFixture();
        WaitForUi(() => !model.Busy);
        Eq(model.Editor.Doc.Blocks.Single().Text, "\uFFFC\n본문", "주석 뒤 Shift+Enter로 입력한 본문 저장·재열기");
        window.Close();
    }
}
