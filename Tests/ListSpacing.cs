using Oonmo;
using static Checks;

static class ListSpacing
{
    internal const string Sample = "# markdown `test`\n\n\n- ㅎㅎ\n  - 하나둘\n    - 셋넷\n\n" +
        "- 루즈리스트.\n\n  - 루즈.\n\n    - 루우우우즈.\n\n&nbsp;\n\n- 이건 루즈아님.\n  - 아니야 루즈가.";
    internal const string Multiple = "- 첫 문단\n\n  후속 문단\n- 다음 항목";
    internal const string WithTable = "- 항목\n\n  | A |\n  |---|\n  | 1 |\n- 둘째";

    private static void Check(Editor editor, string expected, params int[] wide)
    {
        static string Gaps(Editor e) => string.Join(',', Enumerable.Range(0, e.Doc.Blocks.Count)
            .Where(i => e.ListGapBefore(i) == ListGap.Loose));
        Eq(Gaps(editor), string.Join(',', wide), "넓게 표시할 블록 경계");
        string saved = Markdown.Write(editor.Doc);
        Eq(saved, expected, "선택한 목록 사이의 빈 줄만 변경");
        var reopened = new Editor(Markdown.Read(saved));
        Eq(reopened.Doc.Text, editor.Doc.Text, "재열기 후 본문과 빈 문단");
        Eq(reopened.Doc.Blocks.Select(Containers.Shape).SequenceEqual(editor.Doc.Blocks.Select(Containers.Shape)),
            true, "재열기 후 목록, 항목, 인용 경계");
        Eq(Gaps(reopened), Gaps(editor), "재열기 후 같은 간격");
        Eq(Markdown.Write(reopened.Doc), saved, "두 번째 저장도 동일");
    }

    public static void Run()
    {
        var e = new Editor(Markdown.Read(Sample));
        Check(e, Sample, 2, 4, 5, 6);
        Eq((e.ListGapBefore(3), e.ListGapBefore(7), e.ListGapBefore(8)), (ListGap.Tight, ListGap.None, ListGap.None),
            "하위 목록의 촘촘한 간격과 목록을 나누는 빈 문단을 구분");
        Eq(e.CanToggleListSpacing, false, "제목에서 비활성화");
        e.Select(e.Doc.Start(9), e.Doc.Start(1));
        Eq((e.IsLooseList, e.CanToggleListSpacing), (true, true), "선택의 캐럿이 속한 목록");
        var original = e.Doc;
        var selection = (e.Anchor, e.Caret);
        int changes = 0;
        e.Changed += () => changes++;
        e.ToggleListSpacing();
        Eq(changes, 1, "여러 간격을 한 번에 변경");
        Eq((e.Anchor, e.Caret), selection, "선택 방향과 범위 유지");
        string tight = Sample.Replace("셋넷\n\n-", "셋넷\n-").Replace("루즈리스트.\n\n", "루즈리스트.\n");
        Check(e, tight, 6);
        e.Undo();
        Eq(e.Doc, original, "실행 취소 한 번으로 정확한 원문 복원");
        e.Redo();
        Check(e, tight, 6);
        e.ToggleListSpacing();
        string loose = Sample.Replace("ㅎㅎ\n", "ㅎㅎ\n\n");
        Check(e, loose, 2, 4, 5, 6);
        e.Move(e.Doc.Start(2));
        Eq((e.IsLooseList, e.CanToggleListSpacing), (false, true), "자식이 있는 단일 항목도 전환 가능");
        e.ToggleListSpacing();
        Check(e, loose.Replace("하나둘\n", "하나둘\n\n"), 2, 3, 4, 5, 6);
        e.Move(e.Doc.Start(5));
        e.ToggleListSpacing();
        Check(e, loose.Replace("하나둘\n", "하나둘\n\n").Replace("루즈.\n\n", "루즈.\n"), 2, 3, 4, 5);

        var single = Type("- 하나");
        Eq((single.IsLooseList, single.CanToggleListSpacing), (false, false), "단일 문단에는 바꿀 간격이 없음");
        single.Enter();
        single.Insert("둘");
        Check(single, "- 하나\n- 둘");
        single.ToggleListSpacing();
        single.Enter();
        single.Insert("셋");
        Check(single, "- 하나\n\n- 둘\n\n- 셋", 1, 2);
        single.Move(0);
        single.Enter();
        Check(single, "- \n\n- 하나\n\n- 둘\n\n- 셋", 1, 2, 3);
        single.Move(0);
        single.Insert("맨 앞");
        Check(single, "- 맨 앞\n\n- 하나\n\n- 둘\n\n- 셋", 1, 2, 3);
        single.Select(0, single.Doc.Text.Length);
        var paste = new Editor(Markdown.Read(""));
        paste.Paste(single.CopySelection());
        Check(paste, Markdown.Write(single.Doc), 1, 2, 3);

        var branch = new Editor(Markdown.Read("- 부모\n  - 자식\n\n- 다음"));
        branch.Move(2);
        branch.Enter();
        branch.Insert("새 항목");
        Check(branch, "- 부모\n  - 자식\n\n- 새 항목\n\n- 다음", 1, 2, 3);
        branch.Move(branch.Doc.Start(1) + 2);
        branch.Enter();
        branch.Insert("동생");
        Check(branch, "- 부모\n  - 자식\n  - 동생\n\n- 새 항목\n\n- 다음", 1, 3, 4);

        var convert = new Editor(Markdown.Read("가\n\n나\n\n다"));
        convert.Select(0, convert.Doc.Text.Length);
        convert.SetKind(Kind.Bullet);
        Check(convert, "- 가\n- 나\n- 다");

        const string quoted = "> - [x] __첫째__\r\n> - [ ] 둘째\r\n\r\n본문";
        var quote = new Editor(Markdown.Read(quoted));
        quote.ToggleListSpacing();
        Check(quote, quoted.Replace("\r\n> -", "\r\n>\r\n> -"), 1);
        quote.ToggleListSpacing();
        Check(quote, quoted);

        var typed = Type("- 앞");
        typed.Enter(after: true, lineBreak: true);
        typed.Insert("뒤");
        Eq((typed.IsLooseList, typed.CanToggleListSpacing), (true, false), "후속 문단을 추가하면 바로 넓은 간격 고정");
        Check(typed, "- 앞\n\n  뒤", 1);
        typed.Undo();
        typed.Undo();
        Eq((typed.IsLooseList, typed.CanToggleListSpacing), (false, false), "문단 추가 취소 직후 간격 재계산");
        var forced = new Editor(Markdown.Read(Multiple));
        forced.Move(forced.Doc.Start(1));
        Eq((forced.IsLooseList, forced.CanToggleListSpacing), (true, false), "후속 문단을 보존할 빈 줄은 필수");
        forced.ToggleListSpacing();
        Eq(forced.CanUndo, false, "불가능한 명령은 기록하지 않음");
        Check(forced, Multiple, 1, 2);
        var inner = new Editor(Markdown.Read("- 부모\n  - 자식\n\n    후속 문단\n- 다음"));
        Eq((inner.IsLooseList, inner.CanToggleListSpacing), (false, true), "하위 항목의 필수 간격은 상위에 영향 없음");
        inner.ToggleListSpacing();
        Check(inner, "- 부모\n\n  - 자식\n\n    후속 문단\n\n- 다음", 1, 2, 3);
        var header = new Editor(Markdown.Read("- 앞\n  | 이름 |\n  | --- |\n- 뒤"));
        Eq((header.IsLooseList, header.CanToggleListSpacing), (true, false), "머리글뿐인 표 다음 항목은 GFM에서 항상 넓게 표시");
        var table = new Editor(Markdown.Read("- 앞\n  | 이름 |\n  | --- |\n  | 값 |\n- 뒤"));
        Eq((table.IsLooseList, table.CanToggleListSpacing), (false, true), "본문 행이 있는 표는 간격 전환 가능");
        table.ToggleListSpacing();
        Check(table, "- 앞\n\n  | 이름 |\n  | --- |\n  | 값 |\n\n- 뒤", 1, 3);
        var quotedTable = new Editor(Markdown.Read("- 앞\n  > | 이름 |\n  > | --- |\n- 뒤"));
        Eq(quotedTable.IsLooseList, false, "인용 안의 표 구분선은 바깥 목록에 영향 없음");
        const string tail = "- 앞\n  > 인용\n  >\n- 뒤";
        var tightQuote = new Editor(Markdown.Read(tail));
        Check(tightQuote, tail);
        tightQuote.ToggleListSpacing();
        Check(tightQuote, "- 앞\n\n  > 인용\n  >\n\n- 뒤", 1, 2);
        tightQuote.ToggleListSpacing();
        Check(tightQuote, tail);
        foreach (string input in new[] { "- 앞\n  >\n  > 인용\n- 뒤", "- 앞\n  >\n  >\n  > 인용\n- 뒤",
            "- 앞\n  > 인용\n  >\n  계속", "- 앞\n  >\n  > 인용\n  >\n- 뒤" })
        {
            var item = new Editor(Markdown.Read(input));
            Check(item, input);
            item.ToggleListSpacing();
            Eq(item.IsLooseList, true, "인용 양끝에 빈 줄이 있어도 바깥 목록 간격을 전환할 수 있음");
            item.ToggleListSpacing();
            Check(item, input);
        }
        const string nested = "> - 앞\r\n>   > 인용\r\n>   >\r\n>   >\r\n> - 뒤";
        var nestedQuote = new Editor(Markdown.Read(nested));
        Check(nestedQuote, nested);
        nestedQuote.ToggleListSpacing();
        Check(nestedQuote, "> - 앞\r\n>\r\n>   > 인용\r\n>   >\r\n>   >\r\n>\r\n> - 뒤", 1, 2);
        var empty = new Editor(Markdown.Read("- \n  - 자식\n- 형제"));
        empty.ToggleListSpacing();
        Check(empty, "- \n  - 자식\n\n- 형제", 2);

        EmptyItemSpacing();
        EmptyItemBeforeDetails();
        IndentEmptyItem();
        FillEmptyItem();
        TableAfterNestedParagraph();
    }

    private static void EmptyItemBeforeDetails()
    {
        static string Child(string indent) =>
            $"{indent}<details>\n{indent}<summary>목록 안</summary>\n\n{indent}안쪽\n{indent}</details>";
        string child = Child("  ");
        foreach (var (raw, wide) in new (string, int[])[]
        {
            ("- 항목\n\n" + child + "\n- 둘째", [1, 3]),
            ("- 첫째\n- 항목\n" + child + "\n- 셋째", []),
            ("- 첫째\n- 항목\n\n" + child + "\n\n  뒷문단", [1, 2, 4]),
            ("1. 항목\n\n" + Child("   ") + "\n2. 둘째", [1, 3]),
            ("10) 항목\n" + Child("    ").Replace("<details>", "<details open>"), []),
            (("- 항목\n\n" + child + "\n\n" + child).ReplaceLineEndings("\r\n"), [1, 3])
        })
        foreach (bool byWord in new[] { false, true })
        {
            var edit = new Editor(Markdown.ReadFile(raw));
            int at = edit.Doc.Text.IndexOf("항목", StringComparison.Ordinal);
            if (byWord) edit.Move(at);
            else edit.Select(at, at + "항목".Length);
            edit.Delete(false, byWord);
            Eq((edit.Current.Length, edit.Doc.Blocks[edit.Row + 1].Kind), (0, Kind.Summary),
                "비운 첫 문단과 접기 제목은 별개 블록");
            Check(edit, raw.Replace("항목", "&nbsp;"), wide);
            Eq(edit.ListGapBefore(edit.Row + 1), wide.Contains(edit.Row + 1) ? ListGap.Loose : ListGap.Tight,
                "빈 첫 문단과 접기 사이에도 목록 간격 적용");
            edit.Undo();
            Eq(Markdown.Write(edit.Doc), raw, "빈 항목으로 바꾸기 전 원문 복원");
            edit.Redo();
            edit.Insert("다시");
            Check(edit, raw.Replace("항목", "다시"), wide);
        }

        var nested = new Editor(Markdown.Read("- 부모\n  - 항목\n\n" + Child("    ")));
        nested.Select(nested.Doc.Start(1), nested.Doc.Start(1) + 2);
        nested.Delete(false);
        Check(nested, "- 부모\n  - &#160;\n\n" + Child("    "), 2);
        var task = new Editor(Markdown.Read("- [ ] 항목\n" + child));
        task.Delete(false, true);
        Check(task, "- [ ] \n" + child);
        Check(new Editor(Markdown.Read("- \n" + child)), "- \n" + child);
    }

    private static void IndentEmptyItem()
    {
        foreach (var (parent, child) in new[]
        {
            ("- 하나", "  - "), ("+ 하나", "  + "), ("* 하나", "  * "),
            ("5. 하나", "   1. "), ("1) 하나", "   1) "),
            ("> - 하나", ">   - "), ("- 앞\n- 하나", "  - "), ("- 부모\n  - 하나", "    - ")
        })
        {
            var e = new Editor(Markdown.ReadFile(parent));
            e.Move(e.Doc.Text.Length);
            e.Enter();
            e.Indent();
            string prefix = parent + "\n" + child;
            Eq(e.ListGapBefore(e.Row), ListGap.Tight, "빈 항목을 들여쓴 직후에도 촘촘한 간격 유지");
            Check(e, prefix + "&#160;");
            e.Insert("가");
            Check(e, prefix + "가");
            e.Delete(true);
            Check(e, prefix + "&#160;");
        }

        const string saved = "- 하나\r\n  - &#160;\r\n- 다음";
        var reopened = new Editor(Markdown.ReadFile(saved));
        reopened.Move(reopened.Doc.Start(1));
        Eq(reopened.Current.Length, 0, "다시 연 빈 하위 항목에 자리 표시자가 남지 않음");
        reopened.Insert(" ");
        Check(reopened, saved.Replace("&#160;", "&nbsp;"));
        reopened.Undo();
        reopened.Indent(outdent: true);
        Check(reopened, "- 하나\r\n- \r\n- 다음");
        reopened.Undo();
        reopened.Enter();
        Check(reopened, "- 하나\r\n- \r\n- 다음");
        reopened.Undo();
        reopened.Move(0);
        reopened.ToggleListSpacing();
        Check(reopened, "- 하나\r\n\r\n  - \r\n\r\n- 다음", 1, 2);
        reopened.ToggleListSpacing();
        Check(reopened, saved);

        const string nested = "- 하나\n  - &#160;\n    - &#160;";
        var chain = new Editor(Markdown.Read(nested));
        Eq(chain.Doc.Text, "하나\n\n", "연달아 중첩한 빈 항목도 공백 없이 복원");
        Check(chain, nested);
        var numbered = new Editor(Markdown.Read("- 하나\n  - 둘\n\n    5. 다섯"));
        numbered.Select(numbered.Doc.Start(1), numbered.Doc.Start(1) + 1);
        numbered.Delete(true);
        Check(numbered, "- 하나\n  - &#160;\n\n    5. 다섯", 2);
        foreach (string source in new[] { "- &#160;", "- 하나\n  - 둘\n  - &#160;", "- 하나\n\n  - &#160;",
            "- 하나\n  - [ ] &#160;", "- 하나\n  - &#160;뒤" })
            Eq(Markdown.Read(source).Blocks[^1].Text.StartsWith('\u00a0'), true, "다른 위치의 숫자 참조는 문자로 유지");
        var space = new Editor(Markdown.Read("- 하나\n- &#160;"));
        space.Move(space.Doc.Text.Length);
        space.Indent();
        Check(space, "- 하나\n  - \u00a0");
    }

    private static void TableAfterNestedParagraph()
    {
        string quoted = WithTable.Replace("- 항목", "- > 항목");
        foreach (bool spacingFirst in new[] { false, true })
        {
            var editor = new Editor(Markdown.ReadFile(WithTable));
            if (spacingFirst)
            {
                editor.ToggleListSpacing();
                Check(editor, WithTable.Replace("\n\n", "\n"));
            }
            editor.ToggleQuote();
            Eq((editor.IsLooseList, editor.CanToggleListSpacing), (true, false), "인용을 끝내고 표를 시작하려면 빈 줄이 필요");
            editor.ToggleListSpacing();
            Check(editor, quoted, 1, 3);
            editor.Undo();
            Eq(editor.CanToggleListSpacing, true, "인용 전환을 취소하면 간격 전환 가능");
            editor.Redo();
            Check(editor, quoted, 1, 3);
        }

        var numbered = new Editor(Markdown.ReadFile("1. 항목\r\n   | A | B |\r\n   |---|---|\r\n   | 1 | 2 |\r\n2. 둘째"));
        numbered.ToggleQuote();
        Check(numbered, "1. > 항목\r\n\r\n   | A | B |\r\n   |---|---|\r\n   | 1 | 2 |\r\n2. 둘째", 1, 5);

        string nested = WithTable.Replace("- 항목", "- 항목\n  - 자식");
        var parent = new Editor(Markdown.ReadFile(nested));
        Eq(parent.CanToggleListSpacing, false, "하위 목록의 마지막 문단에 표가 합쳐지지 않도록 상위 간격 고정");
        parent.ToggleListSpacing();
        Check(parent, nested, 1, 2, 4);

        foreach (string end in new[] { "- # 제목", "> 인용\n  >", "~~~\n  코드\n  ~~~" })
        {
            string source = WithTable.Replace("- 항목", "- 항목\n  " + end);
            var safe = new Editor(Markdown.Read(source));
            Eq(safe.CanToggleListSpacing, true, "앞 블록이 이미 끝났으면 표 앞의 빈 줄 제거 가능");
            safe.ToggleListSpacing();
            Check(safe, source.Replace("\n\n", "\n"));
        }
    }

    private static void FillEmptyItem()
    {
        foreach (var (source, expected) in new[]
        {
            ("- \n\n  - 형제", "-  X\n\n  - 형제"),
            ("-\n\n   - 형제", "-   X\n\n   - 형제"),
            ("5. \n\n   1. 형제\n6. 다음", "5.  X\n\n   1. 형제\n6. 다음"),
            ("> - \r\n>\r\n>   - 형제", "> -  X\r\n>\r\n>   - 형제"),
            ("- [ ] \n\n  - 형제", "-  [ ] X\n\n  - 형제"),
            ("- 부모\n\n  - \n\n    - 형제", "- 부모\n\n  -  X\n\n    - 형제"),
            ("- \n\n  - 형제\n    - 자식", "-  X\n\n  - 형제\n    - 자식"),
            ("- \n\n  본문", "-  X\n\n  본문"),
            ("- \n\n  # 제목", "-  X\n\n  # 제목"),
            ("- \n\n  > 인용", "-  X\n\n  > 인용"),
            ("- \n\n  | 열 |\n  | --- |\n  | 값 |", "-  X\n\n  | 열 |\n  | --- |\n  | 값 |"),
            ("- \n\n  ~~~cs\n  코드\n  ~~~", "-  X\n\n  ~~~cs\n  코드\n  ~~~"),
            ("- \n\n    코드", "-    X\n\n    코드"),
            ("- \n\n      코드", "- X\n\n```\n  코드\n```"),
            ("- \n\n\t코드", "-    X\n\n\t코드"),
            ("-      \n\n  - 형제", "-  X\n\n  - 형제"),
            ("- \n\n - 형제", "- X\n\n - 형제"),
            ("- \n  - 자식", "- X\n  - 자식"),
            ("- &nbsp;\n\n  - 자식", "- X\n\n  - 자식")
        })
        {
            var original = Markdown.ReadFile(source);
            var edit = new Editor(original);
            int item = original.Blocks.FindIndex(b => b.IsList && b.Length == 0);
            edit.Move(original.Start(item));
            edit.Insert("X");
            string saved = Markdown.Write(edit.Doc);
            Eq(saved, expected, $"빈 항목을 채워도 다음 블록의 소속 유지 {source}");
            var read = Markdown.Read(saved);
            Eq(read.Text, edit.Doc.Text, "코드 안의 공백과 본문 유지");
            Eq(read.Blocks.Select(Containers.Shape).SequenceEqual(edit.Doc.Blocks.Select(Containers.Shape)),
                true, $"다시 연 문서의 목록과 인용 경계 {saved}");
            Eq(read.Blocks.SelectMany(b => b.Markers).SequenceEqual(edit.Doc.Blocks.SelectMany(b => b.Markers)),
                true, "다시 연 문서의 번호와 체크 상태");
            Eq(read.Blocks.Select(b => (b.Leaf, b.Language, b.Cell)).SequenceEqual(
                edit.Doc.Blocks.Select(b => (b.Leaf, b.Language, b.Cell))), true, "다시 연 문서의 블록 종류와 표 구조");
            Eq(Markdown.Write(read), saved, "빈 항목을 채운 문서의 반복 저장");
            edit.Undo();
            Eq(Markdown.Write(edit.Doc), source, "빈 항목 입력 취소 시 원문 복원");
            edit.Redo();
            Eq(Markdown.Write(edit.Doc), expected, "빈 항목 입력 다시 실행");
        }

        var second = new Editor(Markdown.ReadFile("- \n\n  - 형제"));
        second.Move(second.Doc.Text.Length);
        second.Insert("!");
        Check(second, "- \n\n  - 형제!", 1);

        var task = new Editor(Markdown.ReadFile("- [ ] \n\n  - 형제"));
        task.Insert("X");
        task.Check(0);
        Check(task, "-  [x] X\n\n  - 형제", 1);

        var number = new Editor(Markdown.ReadFile("5. \n\n   본문"));
        number.Insert("X");
        number.Enter();
        number.Insert("Y");
        Check(number, "5. X\n6.  Y\n\n   본문");

        var code = new Editor(Markdown.ReadFile("- \n\n      첫째\n      둘째"));
        code.Insert("X");
        code.Select(code.Doc.Start(1), code.Doc.Text.Length);
        code.SetSourceMode(true);
        Eq(code.SelectedText, "  첫째\n  둘째", "펜스를 보충한 코드에서 소스 선택 범위와 들여쓰기 유지");
    }

    private static void EmptyItemSpacing()
    {
        const string table = "  | 열 |\n  | --- |\n  | 값 |";
        foreach (string marker in new[] { "- ", "- [ ] ", "- [x] " })
        {
            var split = new Editor(Markdown.ReadFile(marker + "부모\n" + table));
            split.Insert(" ");
            split.Enter();
            string saved = Markdown.Write(split.Doc);
            Eq(saved.StartsWith(marker + "&nbsp;\n\n" + table), true, "공백에서 나눈 항목과 표 사이의 빈 줄");
            var reopened = new Editor(Markdown.Read(saved));
            Eq(Markdown.Write(reopened.Doc), saved, "자리 표시자 다음의 빈 줄을 재저장할 때 유지");
            Eq(reopened.ListGapBefore(1), ListGap.Loose, "재열기 후 표 앞의 넓은 간격");

            var insert = new Editor(Markdown.ReadFile(marker));
            insert.Insert(" ");
            insert.InsertTable(2, 1);
            string inserted = Markdown.Write(insert.Doc);
            Check(new Editor(Markdown.Read(inserted)), inserted, 1);

            var bare = new Editor(Markdown.Read(marker + "\n" + table));
            Eq(bare.ListGapBefore(1), ListGap.None, "실제로 빈 글머리 뒤의 표는 항목에 붙여 둠");
            Check(bare, marker + "\n" + table);
        }

        foreach (string source in new[]
        {
            "- &nbsp;\n\n" + table, "- [ ] &nbsp;\n\n  # 제목", "5. &nbsp;\n\n   - 자식",
            "> - [x] &nbsp;\r\n>\r\n>   - 자식", "- &nbsp;  \n\n  - 자식"
        })
        {
            string raw = source + "\n\n본문";
            var editor = new Editor(Markdown.ReadFile(raw));
            editor.Move(editor.Doc.Text.Length);
            editor.Insert("!");
            Check(editor, raw + "!", 1);
        }

        var toggle = new Editor(Markdown.Read("- &nbsp;\n\n" + table));
        toggle.ToggleListSpacing();
        Check(toggle, "- &nbsp;\n" + table);
        toggle.ToggleListSpacing();
        Check(toggle, "- &nbsp;\n\n" + table, 1);

        foreach (string source in new[] { "- &nbsp;\n\n  5. 다섯", "- [x] &nbsp;\n\n  - " })
        {
            var required = new Editor(Markdown.Read(source));
            Eq(required.CanToggleListSpacing, false, "빈 줄을 지우면 자식 목록이 앞 문단과 합쳐지는 경우 간격 고정");
            Check(required, source, 1);
        }
    }
}
