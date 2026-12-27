using System.IO.Compression;
using Oonmo;
using static Checks;
using static Oonmo.Mark;

internal static class InlineMarkdown
{
    // GFM 0.29의 예제 번호와 표시 결과. 중첩한 같은 서식은 화면에서 하나로 합쳐진다.
    // https://github.github.com/gfm/ (CC BY-SA 4.0)
    public static void Run()
    {
        Check(382, "_(_foo_)_", ("(foo)", Italic));
        Check(398, "__foo, __bar__, baz__", ("foo, bar, baz", Bold));
        Check(403, "**Gomphocarpus (*Gomphocarpus physocarpus*, syn.\n*Asclepias physocarpa*)**",
            ("Gomphocarpus (", Bold), ("Gomphocarpus physocarpus", Bold | Italic),
            (", syn. ", Bold), ("Asclepias physocarpa", Bold | Italic), (")", Bold));
        Check(414, "*foo\nbar*", ("foo bar", Italic));
        Check(416, "_foo _bar_ baz_", ("foo bar baz", Italic));
        Check(417, "__foo_ bar_", ("foo bar", Italic));
        Check(432, "**foo\nbar**", ("foo bar", Bold));
        Check(434, "__foo __bar__ baz__", ("foo bar baz", Bold));
        Check(435, "____foo__ bar__", ("foo bar", Bold));
        Check(441, "**foo *bar **baz**\nbim* bop**", ("foo ", Bold), ("bar baz bim", Bold | Italic), (" bop", Bold));
        Check(444, "____ is not an empty strong emphasis", ("____ is not an empty strong emphasis", Plain));
        Check(460, "foo _____", ("foo _____", Plain));
        Check(463, "__foo_", ("_", Plain), ("foo", Italic));
        Check(464, "_foo__", ("foo", Italic), ("_", Plain));
        Check(465, "___foo__", ("_", Plain), ("foo", Bold));
        Check(466, "____foo_", ("___", Plain), ("foo", Italic));
        Check(468, "_foo____", ("foo", Italic), ("___", Plain));
        Check(474, "____foo____", ("foo", Bold));
        Check(477, "_____foo_____", ("foo", Bold | Italic));
        Check(479, "*foo __bar *baz bim__ bam*", ("foo ", Italic), ("bar *baz bim", Bold | Italic), (" bam", Italic));
        Check(491, "~~Hi~~ Hello, ~there~ world!", ("Hi", Strike), (" Hello, ", Plain), ("there", Strike), (" world!", Plain));
        Check(493, "This will ~~~not~~~ strike.", ("This will ~~~not~~~ strike.", Plain));
        Check(663, "*foo  \nbar*", ("foo\nbar", Italic));
        Check(664, "*foo\\\nbar*", ("foo\nbar", Italic));

        Check(91, "``\nfoo\n``", ("foo", Code));
        Check(345, "``\nfoo\nbar  \nbaz\n``", ("foo bar   baz", Code));
        Check(346, "``\nfoo \n``", ("foo ", Code));
        Check(347, "`foo   bar \nbaz`", ("foo   bar  baz", Code));
        Check(357, "```foo``", ("```foo``", Plain));
        Check(665, "`code  \nspan`", ("code   span", Code));
        Check(666, "`code\\\nspan`", ("code\\ span", Code));

        References();
        KeyboardInput();
        SuperscriptAndSubscript();
        UnderlineAndHighlight();
        MarkTagVariants();
        Boundaries();
        HardBreakFormatting();
        PreserveSource();
        MultilineDestination();
    }

    private static void KeyboardInput()
    {
        const string raw = "내용 <kbd>Enter</kbd>";
        var edit = new Editor(Markdown.ReadFile(raw));
        Eq(edit.Doc.Text, "내용 Enter", "키 이름만 본문에 표시");
        edit.Move(8);
        edit.Insert("!", false);
        Eq(Markdown.Write(edit.Doc), raw + "!", "키 뒤에 입력하면 태그 바깥에 저장");
        Reopen(edit, "키 뒤의 본문");
        edit.Move(5);
        edit.Insert("한", false);
        Eq(Markdown.Write(edit.Doc), "내용 <kbd>En한ter</kbd>!", "키 안에 입력하면 서식 유지");
        Reopen(edit, "키 안의 한글");

        const string keys = "<kbd>Alt</kbd><kbd>F4</kbd>";
        var adjacent = new Editor(Markdown.ReadFile(keys));
        adjacent.Move(5);
        adjacent.Insert("!", false);
        Eq(Markdown.Write(adjacent.Doc), keys + "!", "나란히 붙은 두 키는 따로 저장");
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, adjacent.Doc);
        using var archive = new ZipArchive(memory, ZipArchiveMode.Read);
        adjacent = new Editor(RecoveryFormat.Read(archive));
        Eq(Markdown.Write(adjacent.Doc), keys + "!", "복구해도 두 키의 경계 유지");
        adjacent.Move(3);
        adjacent.Insert("+", false);
        Eq(Markdown.Write(adjacent.Doc), "<kbd>Alt</kbd>+<kbd>F4</kbd>!", "두 키 사이의 입력은 평문");
        Reopen(adjacent, "키 조합");

        var repeat = new Editor(Markdown.ReadFile("<kbd>F1</kbd>"));
        repeat.Select(0, 2);
        var key = repeat.CopySelection();
        repeat.Move(2);
        repeat.Paste(key);
        repeat.Paste(key);
        Eq(Markdown.Write(repeat.Doc), "<kbd>F1</kbd><kbd>F1</kbd><kbd>F1</kbd>", "반복해서 붙여넣어도 키를 합치지 않음");

        var mixed = new Editor(Markdown.ReadFile("단축키 [<kbd>**F**1</kbd>](help.md)"));
        Eq(mixed.Doc.Text, "단축키 F1", "링크 안의 키 표시");
        Eq(mixed.Current.Content.Styles[^1].SharesKey(mixed.Current.Content.Styles[^2]), true, "굵기가 달라도 같은 키");
        mixed.Move(mixed.Doc.Text.Length);
        mixed.Insert(".", false);
        Reopen(mixed, "링크 안의 키 표시");

        const string partialLink = "<kbd>[F](help.md)<sup>1</sup></kbd>";
        var linkedKey = new Editor(Markdown.ReadFile(partialLink));
        linkedKey.Move(2);
        linkedKey.Insert(".", false);
        Eq(Markdown.Write(linkedKey.Doc), partialLink + ".", "키의 일부만 링크여도 한 키로 저장");
        Reopen(linkedKey, "키 안의 링크와 위첨자");

        Eq(Markdown.ReadFile("`<kbd>Esc</kbd>`").Text, "<kbd>Esc</kbd>", "인라인 코드의 키 태그 유지");
        Eq(Markdown.ReadFile(@"\<kbd>Esc\</kbd>").Text, "<kbd>Esc</kbd>", "이스케이프한 키 태그 유지");
        const string untouched = "<!-- 메모 -->\r\n\r\n<div>\r\n**예시**\r\n</div>\r\n\r\n";
        var other = new Editor(Markdown.ReadFile(untouched + raw));
        Eq(other.Doc.Blocks[0].Content.Styles[0].Label?.Raw == "<!-- 메모 -->" && other.Doc.Text.Contains("<div>") && other.Doc.Text.Contains("</div>"), true,
            "주석과 블록 태그의 위치는 본문에서도 확인 가능");
        other.Move(other.Doc.Text.Length);
        other.Insert("!", false);
        Eq(Markdown.Write(other.Doc), untouched + raw + "!", "다른 문단의 주석과 HTML 원문 유지");

        foreach (string text in new[] { "<kbd>Enter", "</kbd>", "<kbd></kbd>", "<kbd id='k'>Esc</kbd>" })
            Eq(Markdown.ReadFile(text).Text, text, "지원하지 않는 키 표기는 원문 유지");
        var literal = Type(raw);
        Eq(literal.Doc.Text, raw, "직접 입력한 태그는 글자로 유지");
        Reopen(literal, "직접 입력한 태그");
        const string comment = "앞<!-- <kbd>Esc</kbd> <sup>1</sup> <sub>2</sub> **강조** ![그림](photo.png) -->뒤";
        var visible = Markdown.ReadFile(comment).Blocks.Single();
        Eq(visible.Text, "앞\uFFFC뒤", "한 줄 주석은 한 글자로 표시");
        Eq(visible.Content.Styles.All(s => s.Marks == Mark.Plain && s.Image == null), true, "한 줄 주석 안에서 서식과 이미지 해석 제외");
    }

    private static void SuperscriptAndSubscript()
    {
        const string raw = "x<sup>12</sup> H<sub>2</sub>O";
        var editor = new Editor(Markdown.ReadFile(raw));
        Eq(editor.Doc.Text, "x12 H2O", "첨자는 원래 숫자로 편집");
        Eq(editor.Current.Content.Styles[1].Marks, Superscript, "지수는 위첨자");
        Eq(editor.Current.Content.Styles[5].Marks, Subscript, "화학식은 아래첨자");
        editor.Move(2);
        editor.Insert("0", false);
        editor.Move(7);
        editor.Insert(" ", false);
        Eq(Markdown.Write(editor.Doc), "x<sup>102</sup> H<sub>2</sub> O", "첨자 안쪽과 바깥쪽의 입력 서식");
        Reopen(editor, "위첨자와 아래첨자 편집");

        editor.Select(1, 4);
        editor.SetSourceMode(true);
        Eq(editor.SelectedText, "102", "소스 전환 시 첨자 태그를 제외한 숫자만 선택");
        editor.Insert("3", false);
        editor.SetSourceMode(false);
        Eq(editor.Doc.Text, "x3 H2 O", "소스에서 지수 수정");
        Eq(editor.Current.Content.Styles[1].Marks, Superscript, "소스 수정 후 위첨자 유지");

        var pasted = Type("");
        pasted.Paste(raw);
        Eq(pasted.Doc.Text, "x12 H2O", "마크다운 붙여넣기에서 첨자 해석");
        pasted.Select(0, pasted.Doc.Text.Length);
        var copy = Type("");
        copy.Paste(pasted.CopySelection());
        copy.Insert(".", false);
        Eq(Markdown.Write(copy.Doc), raw + ".", "복사한 첨자와 일반 숫자를 구분해 저장");
        Reopen(copy, "첨자 복사");

        var mixed = new Editor(Markdown.ReadFile("A[<sup>**1**</sup>](foot.md)<sub>가</sub>"));
        Eq(mixed.Current.Content.Styles[1], new Ink(Superscript | Bold, "foot.md"), "각주 링크 안의 굵은 위첨자");
        mixed.Move(2);
        mixed.Insert("한", false);
        Eq(mixed.Current.Content.Styles[2], default, "위첨자와 아래첨자 사이에 평문 입력");
        Reopen(mixed, "링크와 강조를 포함한 첨자");

        foreach (string text in new[] { "<sup></sup>", "<sub>2", "<sup title='a'>1</sup>", "<SUB>2</SUB>" })
            Eq(Markdown.ReadFile(text).Text, text, "지원하지 않는 첨자 표기는 원문 유지");
        Eq(Markdown.ReadFile($"`{raw}`").Text, raw, "인라인 코드 안의 첨자 태그 유지");
        Reopen(Type(raw), "직접 입력한 첨자 태그");
    }

    private static void UnderlineAndHighlight()
    {
        const string raw = "<ins>새로 추가한 문장</ins>과 <mark>중요한 내용</mark>입니다.";
        var opened = new Editor(Markdown.ReadFile(raw));
        var pasted = Type("");
        pasted.Paste(raw);
        foreach (var e in new[] { opened, pasted })
        {
            Eq(e.Doc.Text, "새로 추가한 문장과 중요한 내용입니다.", "파일과 마크다운 붙여넣기에서 두 태그 숨김");
            Eq(e.Current.Content.Runs().Select(r => r.Style.Marks).SequenceEqual([Underline, Plain, Highlight, Plain]),
                true, "태그 범위에서만 서식 적용");
            e.Move(e.Doc.Text.Length);
            e.Insert("끝");
            Eq(Markdown.Write(e.Doc), raw + "끝", "같은 줄의 바깥 글자를 고쳐도 두 태그 유지");
            e.Move(1);
            e.Insert("한");
            e.Move(e.Doc.Text.IndexOf("중요", StringComparison.Ordinal) + 1);
            e.Insert("한");
            Eq(Markdown.Write(e.Doc), raw.Replace("새로", "새한로").Replace("중요", "중한요") + "끝",
                "범위 안에서 입력한 글자도 밑줄과 하이라이트 유지");
            Reopen(e, "밑줄과 하이라이트 안팎 편집");
        }

        var mixed = new Editor(Markdown.ReadFile("<mark>**강조**와 일반 글자</mark>"));
        Eq(mixed.Doc.Text, "강조와 일반 글자", "하이라이트 안쪽의 마크다운 해석");
        Eq(mixed.Current.Content.Styles[0].Marks, Highlight | Bold, "하이라이트와 굵게 중첩");
        mixed.Select(1, 5);
        mixed.Toggle(Underline);
        Eq(mixed.Current.Content.Styles[1].Marks, Highlight | Bold | Underline, "겹친 세 가지 서식");
        Reopen(mixed, "하이라이트 안에서 굵게 경계를 가로지르는 밑줄");
        var copy = Type("");
        copy.Paste(mixed.CopySelection());
        Eq(copy.Current.Content.Styles.SequenceEqual(mixed.Current.Content.Styles.Skip(1).Take(4)), true, "서식 조각 내부 복사");
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, mixed.Doc);
        using var archive = new ZipArchive(data, ZipArchiveMode.Read);
        var recovered = RecoveryFormat.Read(archive);
        Eq(recovered.Blocks[0].Content.Styles.SequenceEqual(mixed.Current.Content.Styles), true, "복구본의 밑줄과 하이라이트");

        foreach (var (tag, mark) in new[] { ("ins", Underline), ("mark", Highlight) })
        {
            string text = $"<{tag}>가나</{tag}>";
            var nested = Markdown.ReadFile($"<{tag}>앞{text}뒤</{tag}>").Blocks.Single();
            Eq((nested.Text, nested.Content.Styles.All(s => s.Marks == mark)), ("앞가나뒤", true), "중첩한 같은 태그는 한 서식으로 표시");
            Eq(Markdown.Parse($"<{tag}>앞`</{tag}>`뒤</{tag}>").Text, $"앞</{tag}>뒤", "코드 안의 닫는 태그는 글자로 유지");
            var e = new Editor(Markdown.ReadFile(text));
            e.Select(0, 2);
            e.SetSourceMode(true);
            Eq(e.SelectedText, "가나", "소스 전환 시 서식 태그는 선택에서 제외");
            e.Insert("한글", false);
            e.SetSourceMode(false);
            Eq(e.Current.Content.Styles.All(s => s.Marks == mark), true, "소스 수정 뒤 서식 복원");
            e.Select(0, 2);
            e.Toggle(mark);
            Eq(Markdown.Write(e.Doc), "한글", "서식 해제 시 태그 제거");
            e.Undo();
            Eq(Markdown.Write(e.Doc), $"<{tag}>한글</{tag}>", "서식 해제 취소");
            var literal = Type(text);
            Eq(literal.Doc.Text, text, "직접 입력한 태그는 글자로 유지");
            Reopen(literal, "직접 입력한 태그");
            Eq(Markdown.ReadFile($"`{text}`").Text, text, "인라인 코드 안의 태그 유지");
            Eq(Markdown.ReadFile($"```html\n{text}\n```").Text, text, "코드 블록 안의 태그 유지");
            var spaces = Type("  ");
            spaces.Select(0, 2);
            spaces.Toggle(mark);
            Reopen(spaces, "공백에 적용한 서식");
        }
    }

    private static void MarkTagVariants()
    {
        foreach (var (opening, closing, mark) in new[]
        {
            ("<INS>", "</ins>", Underline), ("<ins class=\"x\" >", "</INS >", Underline),
            ("<ins >", "</ins>", Underline), ("<mArk style='color:red'>", "</MARK>", Highlight),
            ("<mark\r\n data-test='> </mark>'>", "</mark>", Highlight)
        })
        foreach (var (gap, visible, saved) in new[] { (" ", " ", " "), ("\n", " ", " "), ("  \r\n", "\n", "  \r\n") })
        {
            string raw = $"앞 {opening}첫 줄{gap}둘째 줄{closing} 뒤";
            var e = new Editor(Markdown.ReadFile(raw));
            Eq(e.Doc.Text, $"앞 첫 줄{visible}둘째 줄 뒤", "태그의 대소문자, 속성, 문단 안 줄바꿈");
            Eq(e.Current.Content.Runs().Select(r => r.Style.Marks).SequenceEqual([Plain, mark, Plain]),
                true, "다음 줄의 닫는 태그까지만 서식 적용");
            Eq(Markdown.Write(e.Doc), raw, "편집 전에는 줄바꿈과 속성 보존");
            string edited = $"앞 {opening}첫 줄{saved}둘X째 줄{closing} 뒤";
            e.Move(e.Doc.Text.IndexOf("둘째", StringComparison.Ordinal) + 1);
            e.Insert("X");
            Eq(Markdown.Write(e.Doc), edited, "둘째 줄만 편집해도 여는 태그와 닫는 태그 보존");
            Reopen(e, "여러 줄 서식 편집");
            e.Undo();
            e.ReplaceMatches(new SearchResults(e.Doc, "둘째"), "둘X째");
            Eq(Markdown.Write(e.Doc), edited, "찾기 바꾸기도 태그 한 쌍을 함께 저장");
        }

        const string nested = "<mark id='바깥'>앞 <INS title='본문'>본문</ins> 뒤</mark>";
        var inner = new Editor(Markdown.ReadFile(nested));
        inner.Select(2, 4);
        inner.SetSourceMode(true);
        Eq(inner.Start, nested.LastIndexOf("본문", StringComparison.Ordinal), "속성값과 본문이 같아도 본문에 선택 대응");
        inner.SetSourceMode(false);
        inner.Move(3);
        inner.Insert("X");
        Eq(Markdown.Write(inner.Doc), nested.Replace(">본문", ">본X문"), "중첩한 태그의 속성을 복제하지 않고 바깥 태그 유지");
        Reopen(inner, "중첩한 하이라이트와 밑줄의 속성");

        const string tags = "<ins id='a'>가나</ins><ins id='b'>다라</ins>";
        var two = new Editor(Markdown.ReadFile(tags));
        two.Move(1);
        two.Insert("X");
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, two.Doc);
        using var archive = new ZipArchive(data, ZipArchiveMode.Read);
        Eq(Markdown.Write(RecoveryFormat.Read(archive)), tags.Replace("가나", "가X나"), "복구 후에도 이웃한 태그의 속성 구분");
        two.Select(0, 3);
        two.Toggle(Underline);
        Eq(Markdown.Write(two.Doc), "가X나<ins id='b'>다라</ins>", "서식 해제 시 해당 속성만 제거");
        Eq(Markdown.Parse("**<Ins class='x'>가나</INS>**").Styles.All(s => s.Marks == (Bold | Underline)),
            true, "강조 안의 대소문자가 섞인 서식");
        Eq(Markdown.Parse("<Ins>앞<ins class='x'>안</INS>뒤</ins>").Text, "앞안뒤", "속성이 다른 같은 이름의 태그 중첩");
        Eq(Markdown.Parse("<ins onclick='x'>글</ins>").Text, "<ins onclick='x'>글</ins>", "이벤트 속성은 원문으로 표시");
    }

    private static void References()
    {
        const string punctuation = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";
        Check(308, string.Concat(punctuation.Select(c => "\\" + c)), (punctuation, Plain));
        Check(309, @"\→\A\a\ \3\φ\«", (@"\→\A\a\ \3\φ\«", Plain));
        Check(321, "&nbsp; &amp; &copy; &AElig; &Dcaron;\n&frac34; &HilbertSpace; &DifferentialD;\n" +
            "&ClockwiseContourIntegral; &ngE;", ("  & © Æ Ď ¾ ℋ ⅆ ∲ ≧\u0338", Plain));
        Check(322, "&#35; &#1234; &#992; &#0;", ("# Ӓ Ϡ �", Plain));
        Check(323, "&#X22; &#XD06; &#xcab;", ("\" ആ ಫ", Plain));
        Check(333, "&#42;foo&#42;\n*foo*", ("*foo* ", Plain), ("foo", Italic));
        var list = Markdown.ReadFile("&#42; foo\n\n* foo");
        Eq((list.Blocks[0].Kind, list.Blocks[0].Text, list.Blocks[1].Kind, list.Blocks[1].Text),
            (Kind.Body, "* foo", Kind.Bullet, "foo"), "GFM 334 문자 참조로 쓴 별표는 목록을 시작하지 않음");
        Check(335, "foo&#10;&#10;bar", ("foo bar", Plain));
        Check(337, "[a](url &quot;tit&quot;)", ("[a](url \"tit\")", Plain));

        Check(50, @"저자 &amp; 편집자 &#35;1 가격은 \$5", ("저자 & 편집자 #1 가격은 $5", Plain));
        Check(50, @"&amp;copy; &#92;*가* \&amp; &lt;br&gt; &#91;나&#93;(a)",
            ("&copy; \\", Plain), ("가", Italic), (" &amp; <br> [나](a)", Plain));
        Check(50, "**&Afr;&#x1F44B;&ngE;**", ("𝔄👋≧\u0338", Bold));
        Check(50, "가&#13;&#10;&NewLine;나", ("가 나", Plain));
        Check(50, "&#0; &#xD800; &#1114112; &amp;#42;", ("� � � &#42;", Plain));
        Check(50, @"A\한\1\。 \&copy; \\&copy;", (@"A\한\1\。 &copy; \©", Plain));
        const string invalid = "&notAnEntity; &amp &#; &#x; &#12345678; &#x1234567;";
        Check(50, invalid, (invalid, Plain));
        const string code = @"&amp; &#35; \$5";
        Check(50, "`" + code + "`", (code, Code));
        Eq(Markdown.ReadFile("```\n" + code + "\n```").Text, code, "코드 블록의 문자 참조와 역슬래시 보존");

        const string first = "저자 &amp; 편집자 &#35;1\r\n\r\n";
        var file = new Editor(Markdown.ReadFile(first + @"가격은 \$5"));
        file.Move(file.Doc.Text.Length);
        file.Insert("!");
        Eq(Markdown.Write(file.Doc), first + "가격은 $5!", "수정한 문단만 표시 글자로 다시 저장");
        file.Move(2);
        file.Insert("들");
        Eq(Markdown.Write(file.Doc), "저자들 & 편집자 #1\r\n\r\n가격은 $5!", "문자 참조를 중복 보호하지 않음");
        file.Undo();
        Eq(Markdown.Write(file.Doc), first + "가격은 $5!", "실행 취소로 첫 문단의 문자 참조 원문 복원");

        var editor = Type("&amp; &#35; &#x2a;");
        for (int i = 0; i < 3; i++)
        {
            string suffix = new('!', i);
            string saved = Markdown.Write(editor.Doc);
            Eq(saved, @"\&amp; \&#35; \&#x2a;" + suffix, "직접 입력한 문자 참조는 한 번만 보호");
            editor = new Editor(Markdown.ReadFile(saved));
            Eq(editor.Doc.Text, "&amp; &#35; &#x2a;" + suffix, "직접 입력한 문자 참조를 그대로 복원");
            editor.Move(editor.Doc.Text.Length);
            editor.Insert("!");
        }
    }

    private static void Boundaries()
    {
        var doc = Markdown.ReadFile("**첫 줄\n둘째 줄**\n\n_앞 _안_ 뒤_\n\n앞 ~삭제~ 뒤\n\n앞 ~~~유지~~~ 뒤");
        Eq(doc.Text, "첫 줄 둘째 줄\n앞 안 뒤\n앞 삭제 뒤\n앞 ~~~유지~~~ 뒤", "문단별 강조와 취소선 표시");
        Eq(doc.Blocks[0].Content.Styles.All(s => s.Marks == Bold), true, "일반 개행의 공백에도 굵게 적용");
        Eq(doc.Blocks[1].Content.Styles.All(s => s.Marks == Italic), true, "중첩 밑줄의 바깥 기울임 유지");
        Eq(doc.Blocks[2].Content.Styles[2].Marks, Strike, "물결표 한 개로 취소선");
        Eq(doc.Blocks[3].Content.Styles.All(s => s.Marks == Plain), true, "세 개의 물결표를 통째로 유지");

        foreach (string marker in new[] { "*", "__", "~~", "`" })
        {
            var two = Markdown.Read($"{marker}시작\n\n끝{marker}");
            Eq(two.Text, $"{marker}시작\n끝{marker}", "빈 줄에서 기호 짝짓기 종료");
        }
        foreach (string raw in new[] { "~앞~~", "~~뒤~", "~~~~글~~~~", @"\~글\~", @"\_글\_" })
            Eq(Markdown.Parse(raw).Text, raw.Replace("\\", ""), "길이가 다르거나 이스케이프한 기호 보존");
        Eq(Markdown.Read("~~~md\n~삭제~\n~~~").Blocks.Single().Kind, Kind.Code, "줄 첫머리의 물결표 코드 펜스");
        Eq(Markdown.Read("```md\n*기울임*\n```").Blocks.Single().Text, "*기울임*", "백틱 펜스 내부는 평문");

        var mixed = new Editor(Markdown.ReadFile("> - **앞 `_안  \r\n>   **` 끝**  \n>   다음"));
        Eq(mixed.Doc.Text, "앞 _안   ** 끝\n다음", "인용 목록에서 코드 안과 밖의 개행 구별");
        Eq(mixed.Current.Content.Styles[3].Marks, Bold | Code, "코드 안의 별표가 바깥 굵게를 닫지 않음");
        mixed.Move(4);
        mixed.Insert("한", false);
        Reopen(mixed, "여러 줄 인라인 코드 편집");

        var empty = Markdown.Read("앞  \n<em></em>\n뒤");
        Eq(empty.Text, "앞\n 뒤", "빈 서식만 있는 줄이 앞줄의 강제 개행을 지우지 않음");
        Eq(empty.Blocks[0].Lines[1].Length, 0, "표시할 글자가 없는 줄의 원문 범위");

        var stars = new string('*', 20000);
        Eq(Markdown.Parse(stars + "가" + stars).Styles.Single().Marks, Bold, "긴 묶음의 서식을 한 번에 적용");
        string ticks = string.Concat(Enumerable.Range(1, 200).Select(n => new string('`', n) + "가"));
        Eq(Markdown.Parse(ticks).Text, ticks, "길이가 모두 다른 백틱 묶음 보존");
        string unmatched = string.Concat(Enumerable.Repeat("_앞 뒤* ", 5000));
        Eq(Markdown.Parse(unmatched).Text, unmatched, "서로 짝이 없는 긴 강조 기호 열");
    }

    private static void HardBreakFormatting()
    {
        foreach (var (mark, marker, tag) in new[] { (Bold, "**", "strong"), (Italic, "_", "em"), (Strike, "~~", "del") })
        {
            foreach (var (start, end, expected) in new[]
            {
                (0, 4, $"{marker}hell{marker}  \no"),
                (0, 5, $"{marker}hell{marker}  \no"),
                (4, 6, $"hell  \n{marker}o{marker}"),
                (4, 5, "hell  \no"),
                (0, 6, $"{marker}hell  \no{marker}")
            })
            {
                var editor = new Editor(Markdown.Read(""));
                editor.Insert("hello");
                editor.Move(4);
                editor.Enter(lineBreak: true);
                editor.Select(start, end);
                editor.Toggle(mark);
                string label = $"{mark} 강제 개행 선택 {start}..{end}";
                string saved = Markdown.Write(editor.Doc);
                Eq(saved, expected, label);
                var read = Markdown.ReadFile(saved);
                Eq(read.Text, "hell\no", $"{label} 본문 복원");
                var styles = read.Blocks.Single().Content.Styles;
                Eq(styles[0].Marks, start == 0 ? mark : Plain, $"{label} 앞줄");
                Eq(styles[4].Marks, start == 0 && end == 6 ? mark : Plain, $"{label} 개행");
                Eq(styles[5].Marks, end == 6 ? mark : Plain, $"{label} 뒷줄");
            }

            var korean = new Editor(Markdown.ReadFile("가  \n나+로"));
            korean.Select(0, 4);
            korean.Toggle(mark);
            Eq(Markdown.Write(korean.Doc), $"<{tag}>가<br>나+</{tag}>로", $"{mark} 구두점과 붙은 여러 줄 서식");
            Reopen(korean, $"{mark} 구두점과 붙은 여러 줄 서식");
        }

        var nested = new Editor(Markdown.ReadFile("> - **앞  \r\n>   뒤**"));
        nested.Select(0, 2);
        nested.Toggle(Italic);
        Eq(Markdown.Write(nested.Doc), "> - **_앞_  \r\n>   뒤**", "인용 목록에서 개행을 감싼 바깥 굵게와 줄 끝 형식 유지");

        const string link = "[안내](link.md\r\n \"첫 줄\r\n둘째 줄\")";
        var pasted = new Editor(Markdown.Read(""));
        pasted.Paste($"가 {link}  \r\n나+로");
        pasted.Select(0, pasted.Doc.Text.Length - 1);
        pasted.Toggle(Bold);
        Eq(Markdown.Write(pasted.Doc), $"<strong>가 {link}<br>나+</strong>로", "HTML 서식 안에서 본문 개행만 변환");
        Reopen(pasted, "여러 줄 링크 제목과 강제 개행을 붙여넣고 굵게 적용");
    }

    private static void PreserveSource()
    {
        const string before = "__앞__  \r\n";
        const string after = "\r\n_뒤_";
        foreach (string middle in new[] { "**첫 줄\n둘째 줄**", "_첫 줄\\\n둘째 줄_", "`첫 줄  \n둘째 줄`" })
        {
            string raw = before + middle + after;
            var editor = new Editor(Markdown.ReadFile(raw));
            editor.Move(editor.Doc.Text.IndexOf('둘') + 1);
            editor.Insert("한", false);
            string saved = Markdown.Write(editor.Doc);
            Eq(saved.StartsWith(before) && saved.EndsWith(after), true, "서식으로 연결된 줄 밖의 원문과 혼합 개행 보존");
            Reopen(editor, "연결된 줄의 두 번째 줄 편집");
            editor.Undo();
            Eq(Markdown.Write(editor.Doc), raw, "실행 취소로 개행과 기호까지 복원");
            editor.ReplaceMatches(new(editor.Doc, "첫"), "바꾼");
            Reopen(editor, "연결된 줄의 첫 줄 치환");
            editor.Undo();
            editor.ReplaceMatches(new(editor.Doc, "앞"), "이전");
            Eq(Markdown.Write(editor.Doc).EndsWith(middle + after), true, "다른 줄 치환 시 여러 줄 서식 원문 보존");
        }
    }

    private static void MultilineDestination()
    {
        const string link = "[안내](a\\(b\\).md\r\n  \"첫 **줄\r\n  둘째 줄\")";
        const string picture = "![그림](\n<photo.png>\n '제목')";
        string raw = $"**앞 {link}  \r\n뒤 {picture} `코드  \r\n조각` 끝**";
        var editor = new Editor(Markdown.ReadFile(raw));
        Eq(editor.Doc.Text, "앞 안내\n뒤 \uFFFC 코드   조각 끝", "제목·본문·인라인 코드의 개행을 구분");
        Eq(editor.Current.Content.Styles[2].Target?.TitleText, "첫 **줄\n  둘째 줄", "제목 안의 기호와 들여쓰기 보존");
        Eq(editor.Current.Content.Styles.All(s => s.Has(Bold)), true, "링크와 이미지를 건너뛴 여러 줄 강조");
        editor.Move(editor.Doc.Text.IndexOf('뒤') + 1);
        editor.Insert("쪽", false);
        string saved = Markdown.Write(editor.Doc);
        Eq(saved.Contains(link + "  \r\n뒤쪽"), true, "제목 원문에 공백을 덧붙이지 않고 본문만 강제 개행");
        Reopen(editor, "여러 줄 제목과 강조·코드가 섞인 문단");
    }

    private static void Check(int example, string source, params (string Text, Mark Marks)[] runs)
    {
        var editor = new Editor(Markdown.ReadFile(source));
        var content = editor.Doc.Blocks.Single().Content;
        Eq(content.Text, string.Concat(runs.Select(r => r.Text)), $"GFM {example} 본문");
        Eq(content.Styles.Select(s => s.Marks).SequenceEqual(
            runs.SelectMany(r => Enumerable.Repeat(r.Marks, r.Text.Length))), true, $"GFM {example} 서식");
        Eq(Markdown.Write(editor.Doc), source, $"GFM {example} 편집 전 원문");
        editor.Move(content.Text.TakeWhile(c => !char.IsLetter(c)).Count() + 1);
        editor.Insert("한", false);
        Reopen(editor, $"GFM {example}");
    }

    private static void Reopen(Editor editor, string label)
    {
        string saved = Markdown.Write(editor.Doc);
        var read = Markdown.ReadFile(saved);
        Eq(read.Text, editor.Doc.Text, $"{label} 편집 후 재열기");
        Eq(read.Blocks.Single().Content.Styles.SequenceEqual(editor.Current.Content.Styles), true,
            $"{label} 편집 후 서식 복원 {saved}");
        Eq(Markdown.Write(read), saved, $"{label} 재저장");
    }
}
