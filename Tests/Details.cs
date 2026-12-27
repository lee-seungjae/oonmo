using System.IO.Compression;
using Oonmo;
using static Checks;

static class Details
{
    private const string Body = "**설정은 어디에 저장되나요?**\n\n- 문서별 설정\n- 공통 설정";
    private const string Inner = "<details>\n<summary>안쪽</summary>\n\n안 본문\n\n</details>";
    private static string Outer(string content) => $"<details>\n<summary>바깥</summary>\n\n{content}\n\n</details>";
    private static string Nested(string inner) => Outer(inner + "\n\n바깥 본문");
    internal const string Example = "<details>\n<summary>자주 묻는 질문</summary>\n\n" + Body + "\n\n</details>";
    private static string Expanded(string raw) => raw.Replace("<details>", "<details open>");

    private static void Check(Document doc, string? expected = null)
    {
        string saved = Markdown.Write(doc);
        if (expected != null) Eq(saved, expected, "접기 제목과 안쪽 블록의 원문");
        var read = Markdown.Read(saved);
        Eq(read.Text, doc.Text, "접기 영역의 표시 글자");
        static IEnumerable<(Kind, string, bool?)> Shape(Document d) =>
            d.Blocks.Select(b => (b.Kind, Containers.Shape(b), b.Details?.Open));
        Eq(Shape(read).SequenceEqual(Shape(doc)), true, "접기 경계와 기본 펼침 속성");
        Eq(Markdown.Write(read), saved, "접기 블록의 반복 저장");
    }

    private static void PlainTitles()
    {
        foreach (string title in new[] { "<ins>제목</ins>", "<mark>제목</mark>", "<strong>제목</strong>",
            "<a href=\"/uri\">제목</a>", "<!--제목-->", "**제목**", "A &amp; B &lt;제목&gt;" })
        {
            string raw = Outer("본문").Replace("바깥", title);
            var e = new Editor(Markdown.ReadFile(raw));
            string plain = title.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">");
            Eq((e.Current.Kind, e.Current.Content.Styles.All(s => s == default), e.Current.Text),
                (Kind.Summary, true, plain), "HTML과 마크다운을 포함한 제목도 한 줄 평문");
            e.Select(0, e.Doc.Text.Length);
            var copy = new Editor(Markdown.Read(""));
            copy.Paste(e.CopySelection());
            Check(copy.Doc, raw);
            e.Move(e.Doc.Text.Length);
            e.Insert("!");
            Check(e.Doc, raw.Replace("본문", "본문!"));
            e.Undo();
            e.Move(plain.IndexOf("제목", StringComparison.Ordinal) + 1);
            e.Insert("X");
            string edited = raw.Replace(title, title.Replace("제목", "제X목").Replace("<", "&lt;").Replace(">", "&gt;"));
            Check(e.Doc, edited);
            e.Undo();
            Check(e.Doc, raw);
            e.ReplaceMatches(new SearchResults(e.Doc, "제목"), "제X목");
            Check(e.Doc, edited);
        }

        const string opening = "<DETAILS class='x' OPEN=\"false\" data-label='open >' name=faq>";
        const string heading = "<SUMMARY id='제목' >제목</SUMMARY >";
        string sample = opening + heading + "\n\n본문\n\n</DETAILS>";
        var editor = new Editor(Markdown.ReadFile(sample));
        Eq(editor.Current.Details?.Open, (bool?)true, "값이 false여도 open 속성이 있으면 펼침");
        editor.ToggleDetailsOpen(0);
        Check(editor.Doc, sample.Replace(" OPEN=\"false\"", ""));
        editor.ToggleDetailsOpen(0);
        Check(editor.Doc, sample.Replace(" OPEN=\"false\"", "").Replace("name=faq>", "name=faq open>"));
        editor.Move(1);
        editor.SetSourceMode(true);
        Eq(editor.Caret, editor.Doc.Text.IndexOf(">제목", StringComparison.Ordinal) + 2, "제목 속성 뒤에 캐럿 대응");

        foreach (string header in new[] { "<details\n  open='true'>\n<summary\n id='x'>", "<details\n>\n<summary\n>",
            "<details >\n<summary >", "<details data-open='x'>\n<summary style='color:red'>" })
        {
            string raw = header + "가나</summary>\n\n본문\n\n</details>";
            foreach (string source in new[] { raw, "> " + raw.Replace("\n", "\n> ") })
            {
                var e = new Editor(Markdown.ReadFile(source));
                Eq(e.Current.Kind, Kind.Summary, "공백과 여러 줄 속성이 있는 접기 태그");
                e.Move(1);
                e.Insert("&");
                Check(e.Doc, source.Replace("가나", "가&amp;나"));
            }
        }
    }

    private static void PasteIncomplete()
    {
        const string opening = "<details>\n<summary>미닫힘</summary>";
        const string fragment = opening + "\n\n안쪽";
        var nested = Nested(Expanded(Inner));
        foreach (var (raw, target, replace) in new[]
        {
            (Outer("본문"), "본문", false), (Outer("본문"), "본문", true),
            (nested, "안 본문", false), (nested, "바깥 본문", false)
        })
        foreach (string part in new[]
        {
            fragment, opening + "\n안쪽", opening, fragment + "\n\n" + fragment,
            fragment.Replace("미닫힘", "<b>미닫힘</b>")
        })
        {
            var edit = new Editor(Markdown.ReadFile(raw));
            int at = edit.Doc.Text.IndexOf(target, StringComparison.Ordinal);
            edit.Select(at, replace ? at + target.Length : at);
            edit.Paste(part);
            Eq(edit.Doc.Text.Contains("<details>"), true, "닫히지 않은 접기는 본문에 글자로 표시");
            Eq(Markdown.Write(edit.Doc).Contains("\\<details>"), true, "평문인 여는 태그를 저장할 때 보호");
            Check(edit.Doc);
            edit.Undo();
            Eq(Markdown.Write(edit.Doc), raw, "접기 조각을 붙여넣기 전으로 복원");
        }

        var replaceInner = new Editor(Markdown.ReadFile(nested));
        replaceInner.Select(replaceInner.Doc.Start(1), replaceInner.Doc.Start(3) - 1);
        replaceInner.Paste(fragment);
        Check(replaceInner.Doc, Nested("\\<details>\n\n\\<summary>미닫힘\\</summary>\n\n안쪽"));

        var extra = new Editor(Markdown.ReadFile(Outer("본문")));
        extra.Move(extra.Doc.Text.Length);
        extra.Paste(Inner + "\n\n</details>");
        Check(extra.Doc, Outer("본문\n\n" + Inner + "\n\n\\</details>"));
        Eq(extra.Doc.Blocks.Count(b => b.Details != null), 2, "완전한 접기는 유지하고 남은 닫는 태그만 보호");

        const string code = "```html\n<details>\n```\n\n`</details>`";
        var sample = new Editor(Markdown.ReadFile(Outer("본문")));
        sample.Select(sample.Doc.Start(1), sample.Doc.Text.Length);
        sample.Paste(code);
        Check(sample.Doc, Outer(code));
        Check(Markdown.Read(fragment), fragment);
    }

    private static void ReplaceNested()
    {
        const string table = "| 열 |\n| --- |\n| 값 |";
        static string Quote(string text) => "> " + text.Replace("\n", "\n> ");
        static Editor SelectInner(string raw, int extra = 0)
        {
            var e = new Editor(Markdown.ReadFile(raw));
            int start = e.Doc.Text.IndexOf("안쪽", StringComparison.Ordinal);
            int end = e.Doc.Text.IndexOf("안 본문", StringComparison.Ordinal) + "안 본문".Length;
            e.Select(start, end + extra);
            return e;
        }

        foreach (var wrap in new Func<string, string>[]
        {
            Nested, inner => Outer(Expanded(Nested(inner))), inner => Quote(Nested(inner)),
            inner => "- " + Nested(inner).Replace("\n", "\n  "),
            inner => Outer(Quote("앞 문단\n\n" + inner + "\n\n바깥 본문")),
            inner => Outer("앞 문단\n\n" + inner + "\n\n" + Example)
        })
        {
            var edit = SelectInner(wrap(Inner));
            var before = (edit.Doc, edit.Anchor, edit.Caret);
            edit.Delete(false);
            Check(edit.Doc, wrap("&nbsp;"));
            edit.Undo();
            Eq((edit.Doc, edit.Anchor, edit.Caret), before, "접기 전체 삭제를 한 번에 취소하고 선택 복원");
            edit.Paste("**교체**");
            Check(edit.Doc, wrap("**교체**"));
            Eq(edit.Current.Content.Styles[0].Marks, Mark.Bold, "접기 대신 붙여넣은 본문 서식 유지");
        }

        foreach (string next in new[] { "## 제목", "- 항목", "> 인용", "```cs\n코드\n```", "---", "[id]: a.md", table })
        {
            var edit = SelectInner(Outer(Inner + "\n\n" + next));
            edit.Insert("교체");
            Check(edit.Doc, Outer("교체\n\n" + next));
        }
        // 표의 첫 셀까지만 선택하면 표 직전으로 범위가 조정된다.
        foreach (int extra in new[] { 0, 1, 2 })
        {
            var edit = SelectInner(Outer(Inner + "\n\n" + table), extra);
            edit.Delete(false);
            Check(edit.Doc, Outer("&nbsp;\n\n" + table));
        }

        foreach (string body in new[] { table, "```mermaid\nflowchart TB\n```", "안 본문\n\n- 끝" })
        {
            var edit = new Editor(Markdown.ReadFile(Nested(Inner.Replace("안 본문", body))));
            edit.Select(edit.Doc.Start(1), edit.Doc.Start(edit.Doc.Blocks.Count - 1) - 1);
            edit.Paste("교체");
            Check(edit.Doc, Nested("교체"));
        }

        var ime = SelectInner(Nested(Inner));
        ime.Select(ime.End, ime.Start);
        ime.Compose("ㅎ", 1, 1);
        ime.Insert("한");
        Check(ime.Doc, Nested("한"));
        ime.Undo();
        Eq(ime.SelectedText, "안쪽\n안 본문", "한글 조합 교체 취소로 원래 범위 복원");
        ime.Paste("- 하나\n- 둘");
        Check(ime.Doc, Nested("- 하나\n- 둘"));
        var throughGap = SelectInner(Nested(Inner), 1);
        throughGap.Delete(false);
        Check(throughGap.Doc, Outer("바깥 본문"));
    }

    internal static void Window(MainWindow window, Action<string> open,
        Action<PhysicalKey, KeyModifiers> key, KeyModifiers ctrl)
    {
        open(Nested(Inner));
        var surface = window.Surface;
        var edit = surface.Editor;
        void Click(int offset, KeyModifiers modifiers)
        {
            var point = ToWindow(surface, surface.GetTextBounds(offset).Center);
            window.MouseMove(point, modifiers);
            window.MouseDown(point, modifiers);
            window.MouseUp(point, modifiers);
        }
        Click(edit.Doc.Start(1), KeyModifiers.None);
        Click(edit.Doc.Start(2) + edit.Doc.Blocks[2].Length, KeyModifiers.Shift);
        Eq(edit.SelectedText, "안쪽\n안 본문", "Shift+클릭으로 안쪽 접기만 선택");
        key(PhysicalKey.Delete, KeyModifiers.None);
        Check(edit.Doc, Nested("&nbsp;"));
        key(PhysicalKey.KeyZ, ctrl);
        Eq(edit.SelectedText, "안쪽\n안 본문", "삭제 취소로 정확한 선택 복원");
        key(PhysicalKey.KeyX, ctrl);
        Check(edit.Doc, Nested("&nbsp;"));
        key(PhysicalKey.KeyV, ctrl);
        Check(edit.Doc, Nested(Inner));
    }

    internal static void Model()
    {
        PlainTitles();
        PasteIncomplete();
        ReplaceNested();
        foreach (var sample in new[] { Example, Expanded(Example) })
        {
            var e = new Editor(Markdown.ReadFile(sample));
            Eq(e.Doc.Text, "자주 묻는 질문\n설정은 어디에 저장되나요?\n문서별 설정\n공통 설정", "태그 없이 제목과 본문 표시");
            Eq(e.Current.Details?.Open, (bool?)sample.Contains(" open"), "원문에서 기본 펼침 여부 읽기");
            Eq(e.Doc.Blocks[1].Content.Styles.All(s => s.Has(Mark.Bold)), true, "안쪽 본문에 마크다운 서식 적용");
            Eq(e.Doc.ContainerEnd(0, 0), 4, "제목과 목록을 같은 영역에 배치");
            Eq(new SearchResults(e.Doc, "details").Matches.Length, 0, "접기 태그는 검색에서 제외");
            Eq(new SearchResults(e.Doc, "설정").Matches.Length, 3, "기본 펼침 여부와 관계없이 본문 검색");
            e.Move(e.Current.Length);
            e.Insert("!");
            string edited = sample.Replace("질문", "질문!");
            Check(e.Doc, edited);
            e.ToggleDetailsOpen(0);
            Check(e.Doc, sample == Example ? Expanded(edited) : edited.Replace("<details open>", "<details>"));
            e.Undo();
            Check(e.Doc, edited);
            e.Enter();
            Eq(e.Row, 1, "제목 끝에서 Enter로 기존 본문으로 이동");
            e.Move(e.Doc.Text.Length);
            e.Insert(" 추가");
            Check(e.Doc, edited.Replace("공통 설정", "공통 설정 추가"));
            e.Select(0, e.Doc.Text.Length);
            var copy = new Editor(Markdown.Read(""));
            copy.Paste(e.CopySelection());
            Check(copy.Doc, Markdown.Write(e.Doc));
            e.Delete(true);
            Eq(e.Doc.Text, "", "접기 블록 전체 선택 후 삭제");
        }

        string wrapped = Example.Replace("<details>", "<details  open=\"open\" >")
            .Replace("질문", "질문 &amp; 답변").Replace("**", "__").ReplaceLineEndings("\r\n");
        var outside = new Editor(Markdown.ReadFile("앞\r\n\r\n" + wrapped + "\r\n\r\n뒤"));
        outside.Move(outside.Doc.Text.Length);
        outside.Insert("!");
        Check(outside.Doc, "앞\r\n\r\n" + wrapped + "\r\n\r\n뒤!");
        outside.Move(outside.Doc.Start(1));
        outside.Insert("한");
        Check(outside.Doc, "앞\r\n\r\n" + wrapped.Replace("자주", "한자주") + "\r\n\r\n뒤!");
        outside.SetSourceMode(true);
        Eq(outside.Caret, outside.Doc.Text.IndexOf("한자주", StringComparison.Ordinal) + 1, "소스 모드에서 제목 글자에 캐럿 대응");
        outside.SetSourceMode(false);
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, outside.Doc);
        using var archive = new ZipArchive(data, ZipArchiveMode.Read);
        Check(RecoveryFormat.Read(archive), Markdown.Write(outside.Doc));

        const string table = "| 열 |\n| --- |\n| 값 |";
        const string code = "```html\n</details>\n```";
        string complex = Example.Replace(Body, table + "\n\n" + code + "\n\n" + Expanded(Example));
        var nested = new Editor(Markdown.Read(complex));
        Eq(nested.Doc.Blocks.Count(b => b.Details != null), 2, "코드 속 닫는 태그를 건너뛰고 중첩 영역 인식");
        Eq(nested.Doc.Blocks[3].Text, "</details>", "코드 속 태그는 그대로 표시");
        nested.Move(nested.Doc.Start(2) + 1);
        nested.Insert("1");
        Check(nested.Doc, complex.Replace("값", "값1"));
        nested.ToggleDetailsOpen(4);
        Check(nested.Doc, complex.Replace("값", "값1").Replace("<details open>", "<details>"));
        foreach (var raw in new[] { "> " + Example.Replace("\n", "\n> "), "- " + Example.Replace("\n", "\n  "),
            Example.Replace(">\n<summary>", "><summary>"), Example + "\n\n" + Expanded(Example) })
        {
            var editor = new Editor(Markdown.ReadFile(raw));
            Eq(editor.Current.Kind, Kind.Summary, "인용, 목록, 같은 줄, 연속 접기");
            editor.Insert("새 ");
            Check(editor.Doc, raw.Insert(raw.IndexOf("자주", StringComparison.Ordinal), "새 "));
        }
        foreach (string raw in new[] { "```\n" + Example + "\n```", Example.Replace("</details>", ""),
            Example.Replace("질문", "<b>질문\n둘째 줄</b>"), Example.Replace("<details>", "<details onclick='x'>") })
        {
            var doc = Markdown.Read(raw);
            Eq(doc.Blocks.Any(b => b.Details != null), false, "코드와 지원하지 않는 HTML은 접기 블록으로 변환하지 않음");
            Eq(Markdown.Write(doc), raw, "지원하지 않는 HTML도 원문 유지");
        }

        var edit = new Editor(Markdown.Read(""));
        edit.InsertDetails();
        edit.Paste("A & B <질문>\n**문자**");
        edit.Toggle(Mark.Bold);
        Eq(edit.CanFormatInline || edit.CanFormatBlock || edit.CanEditLink || edit.CanInsertTable, false, "제목은 한 줄 평문");
        edit.Enter();
        edit.Insert("내용");
        string created = "<details>\n<summary>A &amp; B &lt;질문&gt; **문자**</summary>\n\n내용\n\n</details>";
        Check(edit.Doc, created);
        edit.Enter();
        edit.Enter();
        edit.Insert("바깥");
        Check(edit.Doc, created + "\n\n바깥");
        edit.Move(0);
        edit.Delete(true);
        Eq(edit.Doc.Blocks.All(b => b.Path.IsEmpty), true, "제목 맨 앞 Backspace로 내용은 남기고 접기 해제");
        edit.Undo();
        Check(edit.Doc, created + "\n\n바깥");
        edit.Select(0, edit.Doc.Start(1));
        edit.Delete(true);
        Check(edit.Doc, "내용\n\n바깥");

        var across = new Editor(Markdown.Read(Example));
        across.Select(across.Current.Length, across.Doc.Start(1));
        across.Enter(lineBreak: true);
        Eq(across.Doc.Blocks[0].Text, "자주 묻는 질문", "제목과 본문 사이를 선택해도 제목 안에 개행을 넣지 않음");
        Check(across.Doc, Example.Replace(Body, "&nbsp;\n\n" + Body));

        var codeEdit = new Editor(Markdown.Read(Example.Replace(Body, code)));
        codeEdit.Move(codeEdit.Doc.Text.Length);
        codeEdit.Enter(after: true);
        codeEdit.Insert("코드 뒤");
        codeEdit.Enter(after: true);
        codeEdit.Insert("접기 밖");
        Check(codeEdit.Doc, Example.Replace(Body, code + "\n\n코드 뒤") + "\n\n접기 밖");

        string pictures = Example.Replace("자주 묻는 질문", "![예시](a.png)").Replace(Body, "![그림](b.png)");
        var original = Markdown.ReadFile(pictures);
        var picture = original.Blocks[1].WithImage(0, new DocumentImage("그림", "c.png"));
        var saved = Markdown.WithImagePaths(original, original.Blocks.SetItem(1, picture));
        Check(saved, pictures.Replace("b.png", "c.png"));
    }
}
