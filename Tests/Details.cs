using System.IO.Compression;
using Oonmo;
using static Checks;

static class Details
{
    private const string Body = "**설정은 어디에 저장되나요?**\n\n- 문서별 설정\n- 공통 설정";
    internal const string Example = "<details>\n<summary>자주 묻는 질문</summary>\n\n" + Body + "\n\n</details>";
    private static string Expanded(string raw) => raw.Replace("<details>", "<details open>");

    private static void Check(Document doc, string expected)
    {
        string saved = Markdown.Write(doc);
        Eq(saved, expected, "접기 제목과 안쪽 블록의 원문");
        var read = Markdown.Read(saved);
        Eq(read.Text, doc.Text, "접기 영역의 표시 글자");
        static IEnumerable<(Kind, string, bool?)> Shape(Document d) =>
            d.Blocks.Select(b => (b.Kind, Containers.Shape(b), b.Details?.Open));
        Eq(Shape(read).SequenceEqual(Shape(doc)), true, "접기 경계와 기본 펼침 속성");
        Eq(Markdown.Write(read), expected, "접기 블록의 반복 저장");
    }

    internal static void Model()
    {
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
            Example.Replace("질문", "<b>질문</b>"), Example.Replace("<details>", "<details onclick='x'>") })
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
