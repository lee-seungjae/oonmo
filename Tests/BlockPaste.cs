using Oonmo;
using static Checks;

static class BlockPaste
{
    private static void Check(Editor editor, string expected)
    {
        var saved = Markdown.Write(editor.Doc);
        Eq(saved, expected, "붙여넣은 블록과 주변 문단 저장");
        var reopened = Markdown.Read(saved);
        Eq(Markdown.Write(reopened), saved, "재저장 시 펜스와 문단 구분을 중복하지 않음");
        Eq(reopened.Text, editor.Doc.Text, "재열기 후 본문");
        Eq(reopened.Blocks.Select(b => (b.Kind, b.Language, b.Marker)).SequenceEqual(
            editor.Doc.Blocks.Select(b => (b.Kind, b.Language, b.Marker))), true, "재열기 후 블록 종류와 글머리, 번호, 체크 상태");
    }

    public static void Run()
    {
        UnclosedFences();
        IndentedCodeAfterList();
        ClipboardLineEndings();
        PlainLineBreaks();
        ParagraphBoundaries();
        TableBoundaries();
        HeadingAtTaskStart();
        BeforeSetextHeading();
        ListBoundaries();

        foreach (var clip in new[] { "**강조**", "첫째\n\n둘째", "- 항목", "| 열 |\n| --- |\n| 값 |" })
        {
            var doc = Markdown.ReadFile("부제\n\n- - -");
            var edit = new Editor(doc);
            edit.Move(doc.Text.Length);
            edit.Paste(clip);
            Check(edit, "부제\n\n- - -\n\n" + clip);
            Eq(edit.Caret, edit.Doc.Text.Length, "구분선 뒤에 붙여넣은 내용 끝에 캐럿");
            edit.Undo();
            Eq((edit.Doc, edit.Caret), (doc, doc.Text.Length), "구분선 뒤 붙여넣기 한 번에 취소");
        }

        var nested = new Editor(Markdown.Read("- ***\n- 형제"));
        nested.Paste("- 자식");
        Check(nested, "- ***\n  - 자식\n- 형제");
        Eq(nested.Doc.Blocks[1].Depth, 1, "구분선이 속한 항목 안에 목록 붙여넣기");

        var adjacent = new Editor(Markdown.Read("    앞\n\n본문"));
        adjacent.Move(adjacent.Doc.Start(1));
        adjacent.Paste("    뒤");
        Check(adjacent, "    앞\n\n```\n뒤\n```\n\n본문");
        var listed = new Editor(Markdown.Read("- 본문"));
        listed.Paste("    하나\n\n      둘");
        Check(listed, "- ```\n  하나\n  \n    둘\n  ```\n  본문");

        foreach (var (source, kind) in new[]
        {
            ("```cs\nvar x = 1;\n```", Kind.Code), ("## 제목", Kind.H2),
            ("    **코드**\n      다음", Kind.Code),
            ("> 인용", Kind.Quote), ("- [x] **완료**", Kind.Task), ("---", Kind.Rule)
        })
        {
            var editor = Type("abcd");
            editor.Move(2);
            var before = editor.Doc;
            int changes = 0;
            editor.Changed += () => changes++;
            editor.Paste(source);
            Eq(changes, 1, "블록 삽입과 문단 분리를 한 번만 알림");
            Eq(editor.Doc.Blocks[1].Kind, kind, "붙여넣은 블록 종류");
            Eq(editor.Caret, editor.Doc.Start(2), "기존 뒷문단 첫 글자 앞에 캐럿 유지");
            Check(editor, $"ab\n\n{source}\n\ncd");
            editor.Undo();
            Eq(editor.Doc, before, "한 번에 붙여넣기 취소");
            Eq(editor.Caret, 2, "취소 후 캐럿 복원");
            editor.Redo();
            editor.Insert("X");
            Check(editor, $"ab\n\n{source}\n\nXcd");
        }

        var selection = new Editor(Markdown.Read("**ab**12\r\n\r\n34[cd](https://example.com)\r\n"));
        selection.Select(selection.Doc.Start(1) + 2, 2);
        selection.Paste("# 제목");
        Check(selection, "**ab**\r\n\r\n# 제목\r\n\r\n[cd](https://example.com)\r\n");
        selection.Undo();
        Eq(selection.SelectedText, "12\n34", "취소 후 여러 문단에 걸친 선택 복원");

        var edge = new Editor(Markdown.Read("__원문__"));
        edge.Paste("# 앞");
        Check(edge, "# 앞\n\n__원문__");
        edge.Move(edge.Doc.Text.Length);
        edge.Paste("# 뒤");
        Check(edge, "# 앞\n\n__원문__\n\n# 뒤");

        var mixed = Type("abcd");
        mixed.Move(2);
        mixed.Paste("**앞**\n\n- 항목");
        Check(mixed, "ab**앞**\n\n- 항목\n\ncd");
        mixed.Undo();
        mixed.Paste("# 제목\n\n**뒤**");
        Check(mixed, "ab\n\n# 제목\n\n**뒤**cd");

        var inline = new Editor(Markdown.Read("# abcd"));
        inline.Move(2);
        inline.Paste("**강조**");
        Check(inline, "# ab**강조**cd");
        var code = new Editor(Markdown.Read("```cs\nabcd\n```"));
        code.Move(2);
        code.Paste("# 제목");
        Check(code, "```cs\nab# 제목cd\n```");
    }

    private static void ClipboardLineEndings()
    {
        foreach (string nl in new[] { "\r\n", "\n", "\r" })
        {
            var empty = Type("");
            var before = empty.Doc;
            string clip = "- 앞\n- \n  - 자식".ReplaceLineEndings(nl);
            empty.Paste(clip);
            Check(empty, clip);
            Eq(empty.Doc.NewLine, nl, "빈 문서는 붙여넣은 목록의 줄 끝을 사용");
            empty.Undo();
            Eq(empty.Doc, before, "실행 취소로 개행 방식도 복원");
            empty.Redo();
            Check(empty, clip);

            var plain = Type("");
            plain.Insert("첫" + nl + "둘", false);
            Check(plain, "첫" + nl + nl + "둘");

            var existing = new Editor(Markdown.ReadFile("앞" + nl + nl + "뒤"));
            existing.Move(1);
            const string content = "~~~cs\r\n코드\n~~~\r\r| 열 |\n| --- |\r\n| 값 |";
            existing.Paste(content);
            Check(existing, ("앞\n\n" + content + "\n\n뒤").ReplaceLineEndings(nl));
        }

        var mixed = new Editor(Markdown.ReadFile("앞\r\n\r\n중간\n\n뒤"));
        mixed.Move(1);
        mixed.Paste("- 가\n- 나");
        Check(mixed, "앞\r\n\r\n- 가\r\n- 나\r\n\r\n중간\n\n뒤");
        var untouched = new Editor(Markdown.ReadFile("앞\r\n\r\n- \n  - 자식"));
        untouched.Move(1);
        untouched.Paste("글");
        Check(untouched, "앞글\r\n\r\n- \n  - 자식");
        var copy = new Editor(Markdown.Read("- 가\r\n- 나"));
        copy.Select(0, copy.Doc.Text.Length);
        var target = Type("앞");
        target.Paste(copy.CopySelection());
        Check(target, "앞\n\n- 가\n- 나");
    }

    private static void PlainLineBreaks()
    {
        foreach (string nl in new[] { "\n", "\r\n", "\r" })
        {
            var editor = Type("");
            var before = editor.Doc;
            editor.Paste("사과\n배\n포도\n\n다음 줄\n끝\n".ReplaceLineEndings(nl));
            Eq(editor.Doc.Blocks.Count, 2, "평문에서 빈 줄만 문단 구분");
            Eq(editor.Doc.Blocks[0].Text, "사과\n배\n포도", "외부 평문의 줄바꿈 유지");
            Eq(editor.Doc.NewLine, nl, "평문 첫 붙여넣기의 개행 방식 유지");
            Check(editor, "사과  \n배  \n포도\n\n다음 줄  \n끝".ReplaceLineEndings(nl));
            editor.Undo();
            Eq(editor.Doc, before, "여러 줄 붙여넣기를 한 번에 취소");
        }

        var middle = new Editor(Markdown.ReadFile("앞뒤\r\n\r\n기존\r\n문단"));
        middle.Move(1);
        middle.Paste(" 첫 줄\n둘째 줄 ");
        Eq((middle.Current.Text, middle.Caret), ("앞 첫 줄\n둘째 줄 뒤", "앞 첫 줄\n둘째 줄 ".Length), "문장 사이 평문의 양끝 공백과 캐럿 유지");
        Check(middle, "앞 첫 줄  \r\n둘째 줄 뒤\r\n\r\n기존\r\n문단");

        var breaks = Type("");
        breaks.Paste("한 줄  \n두 줄\n세 줄");
        Check(breaks, "한 줄  \n두 줄  \n세 줄");

        var copy = new Editor(Markdown.ReadFile("사과\n배\n포도"));
        copy.Select(0, copy.Doc.Text.Length);
        var target = Type("");
        target.Paste(copy.CopySelection());
        Eq(target.Current.Text, "사과 배 포도", "운모 내부 복사에서는 원래 문단의 표시 유지");

        foreach (string markdown in new[] { "# 제목", "- 항목", "> 인용", "**강조**", "[문서](a.md)", "| 값 |\n| --- |\n| 가 |" })
        {
            var rich = Type("");
            string clip = "앞\n뒤\n\n" + markdown;
            rich.Paste(clip);
            Eq(rich.Doc.Blocks[0].Text, "앞 뒤", "서식이 있으면 조각 전체에 마크다운 개행 적용 " + markdown);
            Check(rich, clip);
        }
    }

    private static void ListBoundaries()
    {
        foreach (var (source, index, offset, clip, expected) in new[]
        {
            ("- [ ] 가\n- [ ] 나", 1, 0, "1. x\n", "- [ ] 가\n1. x\n- [ ] 나"),
            ("- [ ] 가\n- [x] 나다\n- 라", 1, 1, "1. x", "- [ ] 가\n- [x] 나\n1. x\n- [x] 다\n- 라"),
            ("- 가\n- 나", 1, 0, "1. x\n2. y\n", "- 가\n1. x\n2. y\n- 나"),
            ("5. 다섯\n6. 여섯\n7. 일곱", 0, 2, "- 항목", "5. 다섯\n- 항목\n6. 여섯\n7. 일곱"),
            ("5. 다섯\n6. 여섯\n7. 일곱", 1, 0, "- 항목", "5. 다섯\n- 항목\n6. 여섯\n7. 일곱"),
            ("5. 가\r\n\r\n6. 나\r\n", 0, 1, "- x", "5. 가\r\n- x\r\n\r\n6. 나\r\n"),
            ("5. 가\n   - 자식\n6. 나", 0, 1, "- x", "5. 가\n   - 자식\n- x\n6. 나"),
            ("999999998. 가\n1. 나", 0, 1, "- x", "999999998. 가\n- x\n999999999. 나"),
            ("999999999. 가\n1. 나", 0, 1, "- x", "999999999. 가\n- x\n1. 나"),
            ("999999999) 가\n1) 나\n1) 다", 1, 0, "- [x] x", "999999999) 가\n- [x] x\n1) 나\n2) 다"),
            ("999999999. 가\n1. 나\n1. 다", 1, 1, "- x", "999999999. 가\n1. 나\n- x\n1. 다"),
            ("5. 가\n6. 나\n7. 다", 1, 1, "- x", "5. 가\n6. 나\n- x\n7. 다"),
            ("5. \n6. 나\n7. 다", 0, 0, "- x", "- x\n5. 나\n6. 다"),
            ("8) 가\n9) 나", 0, 1, "1. x", "8) 가\n1. x\n9) 나"),
            ("8) 가\n9) 나", 0, 1, "1) x", "8) 가\n9) x\n10) 나"),
            ("> 5. [ ] 가\n> 1. [x] 나", 0, 1, "- x", "> 5. [ ] 가\n> - x\n> 6. [x] 나"),
            ("- 부모\n  1. 가\n  2. 나", 1, 1, "- x", "- 부모\n  1. 가\n  - x\n  2. 나"),
            ("8. 가\n9. 나\n10. 다", 1, 0, "- x", "8. 가\n- x\n9. 나\n10. 다"),
            ("> 7. 가\n> 7. [x] 나\n> 7. 다", 1, 0, "- x", "> 7. 가\n> - x\n> 8. [x] 나\n> 7. 다"),
            ("8) 가\n9) 나", 1, 0, "1. x", "8) 가\n1. x\n9) 나"),
            ("8) 가\n9) 나", 1, 0, "1) x", "8) 가\n9) x\n10) 나"),
            ("- 부모\n  * 가\n  * [x] 나", 2, 0, "1. x\n   - y", "- 부모\n  * 가\n  1. x\n     - y\n  * [x] 나"),
            ("- [ ] 가\n- [ ] 나", 0, 0, "1. x", "1. x\n- [ ] 가\n- [ ] 나"),
            ("- [ ] 가\n- [ ] 나\n- [ ] 다", 1, 1, "1. x\n", "- [ ] 가\n- [ ] 나\n1. x\n- [ ] 다")
        })
        {
            var original = Markdown.ReadFile(source);
            var editor = new Editor(original);
            int caret = original.Start(index) + offset;
            editor.Move(caret);
            editor.Paste(clip);
            Check(editor, expected);
            editor.Undo();
            Eq((editor.Doc, editor.Caret), (original, caret), "목록 붙여넣기 한 번에 취소");
            editor.Redo();
            Eq(Markdown.Write(editor.Doc), expected, "붙여넣기 다시 실행 후 목록 경계 보존");
        }

        var replace = new Editor(Markdown.ReadFile("999999999. 가\n1. 나\n1. 다"));
        replace.Select(2, 3);
        replace.Paste("- 교체");
        Check(replace, "999999999. 가\n- 교체\n1. 다");
    }

    private static void IndentedCodeAfterList()
    {
        foreach (var (head, clip, expected) in new[]
        {
            ("1. 첫째\n2. 둘째", "    코드 하나\n    코드 둘", "```\n코드 하나\n코드 둘\n```"),
            ("- 항목", "\t코드", "```\n코드\n```"),
            ("- [x] 완료", "     코드", "```\n 코드\n```"),
            ("- 첫째\n\n- 둘째", "    - 목록", "```\n- 목록\n```"),
            ("- 부모\n  - 자식", "        깊게\n\n    끝", "```\n    깊게\n\n끝\n```"),
            ("- 항목\n\n  후속", "    ```\n    코드", "````\n```\n코드\n````"),
            ("- 항목\n  > 인용", "    코드", "```\n코드\n```"),
            ("- - 자식", "    코드", "```\n코드\n```"),
            ("100. 항목", "     코드", "```\n 코드\n```"),
            ("100. 항목", "    코드", "    코드"),
            ("100. 항목\n     - 자식", "    코드", "    코드"),
            ("-    항목", "    코드", "    코드"),
            ("-", "    코드", "    코드"),
            ("> - 항목", "    코드", "    코드"),
            ("- 항목", "~~~cs\n코드\n~~~", "~~~cs\n코드\n~~~")
        })
        foreach (string tail in new[] { "본문", "# 제목", "제목\n===" })
        {
            var original = Markdown.ReadFile(head + "\n\n" + tail);
            var editor = new Editor(original);
            editor.Move(original.Start(original.Blocks.Count - 1));
            editor.Paste(clip);
            Check(editor, head + "\n\n" + expected + "\n\n" + tail);
            editor.Undo();
            Eq(editor.Doc, original, "목록 뒤 코드 붙여넣기 취소");
        }

        var delete = new Editor(Markdown.ReadFile("- 항목\n\n사이\n\n    코드 하나\n    코드 둘\n\n본문"));
        delete.Select(delete.Doc.Start(1), delete.Doc.Start(2));
        delete.Delete(false);
        Check(delete, "- 항목\n\n```\n코드 하나\n코드 둘\n```\n\n본문");
        delete.Select(delete.Doc.Start(1), delete.Doc.Start(2) - 1);
        delete.SetSourceMode(true);
        Eq(delete.SelectedText, "코드 하나\n코드 둘", "소스 모드로 바꿀 때 보충한 펜스는 선택에서 제외");

        var nested = new Editor(Markdown.ReadFile("- 부모\n  - 자식\n\n  사이\n\n      코드\n\n  끝"));
        nested.Select(nested.Doc.Start(2), nested.Doc.Start(3));
        nested.Delete(false);
        Check(nested, "- 부모\n  - 자식\n\n  ```\n  코드\n  ```\n\n  끝");
    }

    private static void UnclosedFences()
    {
        const string source = "```cs\nvar x = 1;";
        var middle = Type("abcd");
        middle.Move(2);
        middle.Paste(source);
        Check(middle, $"ab\n\n{source}\n```\n\ncd");
        middle.Undo();
        Eq(Markdown.Write(middle.Doc), "abcd", "열린 펜스 붙여넣기 취소");
        middle.Redo();
        Check(middle, $"ab\n\n{source}\n```\n\ncd");

        var front = new Editor(Markdown.Read("__뒤__\r\n"));
        front.Paste("~~~~js\r\ncode\r\n~~~\r\n");
        Check(front, "~~~~js\r\ncode\r\n~~~\r\n~~~~\r\n\r\n__뒤__\r\n");

        var end = Type("앞");
        end.Paste(source);
        Check(end, $"앞\n\n{source}\n```");
        end.Enter(after: true);
        end.Insert("뒤");
        Check(end, $"앞\n\n{source}\n```\n\n뒤");

        var original = new Editor(Markdown.Read(source));
        original.Select(0, original.Doc.Text.Length);
        var copy = Type("뒤");
        copy.Move(0);
        copy.Paste(original.CopySelection());
        Check(copy, $"{source}\n```\n\n뒤");
        Check(original, source + "\n```");

        foreach (string tail in new[] { "", "\n", "\n\n", "\n\n\n" })
        {
            string clip = "~~~~js\n코드" + tail;
            var pasted = Type("");
            pasted.Paste(clip);
            Check(pasted, (tail.Length == 0 ? clip : clip[..^1]) + "\n~~~~");
            Eq(pasted.Doc.Text, Markdown.Read(clip).Text, "열린 펜스 끝의 코드 빈 줄 유지");
        }
        const string raw = "__앞__\r\n\n> ~~~~\n> 코드\n> \n\n-   ```cs\r\n    뒤";
        const string closed = "__앞__\r\n\n> ~~~~\n> 코드\n> \r\n> ~~~~\n\n-   ```cs\r\n    뒤\r\n    ```";
        Check(new(Markdown.ReadFile(raw)), closed);
        Eq(Markdown.Write(Markdown.ReadFile(closed)), closed, "이미 닫힌 펜스와 혼합 개행 유지");
    }

    private static void TableBoundaries()
    {
        const string header = "| a |\n|---|";
        const string grid = "| a | b |\r\n|---|---|\r\n| 1 | 2 |\r\n| 3 | 4 |";
        foreach (var (source, clip, expected) in new[]
        {
            ("---\n본문", header, $"---\n\n{header}\n\n본문"),
            ("---\n\n본문", header, $"---\n\n{header}\n\n본문"),
            ("***\r\n본문\r\n이어서", grid, $"***\r\n\r\n{grid}\r\n\r\n본문\r\n이어서"),
            ("> ---\n> 본문", header, "> ---\n>\n> | a |\n> |---|\n>\n> 본문"),
            ("- ***\n  본문\n- 형제", header, "- ***\n  | a |\n  |---|\n\n  본문\n- 형제"),
            ("---\n# 제목", header, $"---\n\n{header}\n# 제목"),
            ("---\n<div>본문</div>", header, $"---\n\n{header}\n<div>본문</div>")
        })
        {
            var original = Markdown.ReadFile(source);
            var edit = new Editor(original);
            edit.Paste(clip);
            Check(edit, expected);
            edit.Undo();
            Eq(Markdown.Write(edit.Doc), source, "표 붙여넣기 취소 시 구분선 뒤의 원래 간격 복원");
        }
    }

    private static void HeadingAtTaskStart()
    {
        foreach (var (source, clip, expected) in new[]
        {
            ("- [x]", "===\n본문\n---", "- [x] &nbsp;\n\n  ===\n  본문\n  ---"),
            ("1. [x] 완료\r\n2. 다음", "제목\n===",
                "1. [x] &nbsp;\r\n\r\n   제목\r\n   ===\r\n\r\n   완료\r\n\r\n2. 다음"),
            ("- [ ] 할 일", "# 제목", "- [ ] \n  # 제목\n\n  할 일")
        })
        {
            var original = Markdown.ReadFile(source);
            var edit = new Editor(original);
            edit.Paste(clip);
            Check(edit, expected);
            edit.Undo();
            Eq(edit.Doc, original, "할 일 항목 맨 앞에 붙여넣은 제목을 실행 취소하면 원문 복원");
        }
    }

    private static void BeforeSetextHeading()
    {
        foreach (string heading in new[] { "가나다\n---", "첫째\n**둘째**\n===" })
        foreach (string clip in new[]
        {
            "| A |\n|---|\n| 1 |", "- 항목", "1. 항목", "- [x] 항목", "> 인용", "- 부모\n  - 자식", "> - 항목"
        })
        {
            string source = $"---\n{heading}\n본문";
            var edit = new Editor(Markdown.ReadFile(source));
            edit.Paste(clip);
            Check(edit, $"---\n\n{clip}\n\n{heading}\n본문");
            edit.Undo();
            Eq(Markdown.Write(edit.Doc), source, "붙여넣기 취소 시 구분선과 밑줄 제목 사이의 원래 개행 복원");
        }

        const string prefix = "앞 문단\r\n\r\n***\r\n";
        const string title = "제목\r\n===";
        var middle = new Editor(Markdown.ReadFile(prefix + title));
        middle.Move(middle.Doc.Start(1));
        middle.Paste("> 인용");
        Check(middle, prefix + "\r\n> 인용\r\n\r\n" + title);

        foreach (string clip in new[] { "# 앞 제목", "~~~\n코드\n~~~", "> # 인용 제목" })
        {
            var edit = new Editor(Markdown.ReadFile("***\n제목\n---"));
            edit.Paste(clip);
            Check(edit, $"***\n\n{clip}\n제목\n---");
        }
    }

    private static void ParagraphBoundaries()
    {
        var split = new Editor(Markdown.ReadFile("> ###### 앞선택**뒤**"));
        split.Select(1, 3);
        split.Paste("~~~\n코드\n~~~");
        Check(split, "> ###### 앞\n>\n> ~~~\n> 코드\n> ~~~\n>\n> **뒤**");
        Eq(split.Caret, split.Doc.Start(2), "제목에서 분리된 본문 앞에 캐럿 유지");
        split.Undo();
        Eq(split.SelectedText, "선택", "붙여넣기 취소 시 제목 안의 선택 복원");

        var heading = new Editor(Markdown.Read("# 제목\n다음"));
        heading.Move(2);
        heading.Paste("앞\n\n뒤");
        Check(heading, "# 제목앞\n\n뒤\n\n다음");

        var multiline = new Editor(Markdown.Read("#   제목\r\n다음\r\n문단\r\n"));
        multiline.Move(2);
        multiline.Paste("## 조각\r\n__마지막__\r\n줄");
        Check(multiline, "#   제목\r\n\r\n## 조각\r\n__마지막__\r\n줄\r\n\r\n다음\r\n문단\r\n");

        const string untouched = "| a |\n|---|\n| b |\n    code\n    more\n본문";
        Check(new Editor(Markdown.Read(untouched)), untouched);
    }
}
