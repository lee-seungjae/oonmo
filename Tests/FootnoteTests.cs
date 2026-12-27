using System.IO.Compression;
using Oonmo;
using static Checks;

static class FootnoteTests
{
    private const string Raw = "앞[^a] 중간[^b] 끝[^A]\r\n\r\n[^b]: 두 번째\r\n[^a]: **첫** 각주\r\n\r\n뒷문단";
    private static string Numbers(Document doc) => string.Join(",", doc.Blocks.SelectMany(b => b.Content.Styles)
        .Where(s => s.Label?.FootnoteId != null).Select(s => s.Label!.FootnoteNumber));

    private static void AdjacentLinks()
    {
        const string definition = "\n\n[r]: https://a.org";
        foreach (var link in new[] { "[r]", "[r][]" })
        {
            string raw = link + " 본문" + definition;
            var e = new Editor(Markdown.ReadFile(raw));
            e.InsertFootnote();
            Eq(e.Doc.Blocks[0].Text, "\uFFFC r 본문", "각주와 참조 링크 사이에 실제 공백 삽입");
            Eq(e.Caret, e.Doc.Text.Length, "공백 삽입 후에도 각주 내용으로 이동");
            e.Undo();
            Eq(Markdown.Write(e.Doc), raw, "각주와 공백을 함께 실행 취소");
            e.Redo();
            e.Insert("설명");
            string saved = Markdown.Write(e.Doc);
            Eq(saved, "[^1] " + raw + "\n\n[^1]: 설명", "각주와 링크의 원래 표기 유지");
            var read = Markdown.ReadFile(saved);
            Eq((read.Text, Numbers(read)), (e.Doc.Text, "1"), "각주와 링크를 분리해 다시 열기");
            Eq(read.Blocks[0].Content.Styles[2].Link, "https://a.org", "재열기 후 링크 목적지");
            Eq(read.Blocks[^1].Note!.Returns.Single(), 0, "각주에서 본문으로 돌아갈 위치");

            var pasted = new Editor(Markdown.ReadFile(raw + "\n\n[^a]: 설명"));
            pasted.Paste("[^a]");
            Eq(Markdown.Write(pasted.Doc), saved.Replace("[^1]", "[^a]"), "붙여넣은 각주도 링크와 분리");
            var spaced = pasted.Doc;
            pasted.Move(2);
            pasted.Delete(true);
            Eq((pasted.Doc, pasted.Caret), (spaced, 1), "Backspace로 구분 공백만 건너뛰기");
            pasted.Delete(false);
            Eq((pasted.Doc, pasted.Caret), (spaced, 2), "Delete로 구분 공백만 건너뛰기");
            pasted.SetSourceMode(true);
            Eq(pasted.Doc.Text.StartsWith("[^a] " + link), true, "소스 모드의 공백과 본문이 일치");
            pasted.Undo();
            Eq(pasted.Doc.Text, raw + "\n\n[^a]: 설명", "공백을 건너뛴 뒤에도 붙여넣기를 한 번에 취소");
        }

        foreach (var (link, gap) in new[] { ("[가][r]", ""), ("[가](/b)", ""), ("![r]", ""),
            ("**[r]**", ""), ("[R](/b)", " "), ("[r][다른]", " "), ("[r](/b)[가](/b)", " ") })
        {
            string raw = link + definition + "\n\n[다른]: /b";
            var e = new Editor(Markdown.ReadFile(raw));
            e.Paste("[^a]");
            Eq(Markdown.Write(e.Doc), "[^a]" + gap + raw, "참조 이름과 충돌할 때만 공백 추가 " + link);
        }
        var after = new Editor(Markdown.ReadFile("[r]" + definition));
        after.Move(1);
        after.Paste("[^a]");
        Eq(Markdown.Write(after.Doc), "[r][][^a]" + definition, "링크 뒤 각주는 기존 표기 유지");
        var existing = Markdown.Read("[^a][r]" + definition);
        Eq(existing.Blocks[0].Text, "^a", "기존 파일의 전체형 링크는 GitHub처럼 해석");
        var many = new Editor(Markdown.ReadFile("[^a]x[r]와 [^a]x[r][]" + definition + "\n\n[^a]: 설명"));
        many.ReplaceMatches(new(many.Doc, "x"), "");
        Eq(many.Doc.Blocks[0].Text, "\uFFFC r와 \uFFFC r", "일괄 치환으로 생긴 경계마다 공백 삽입");
        Eq(many.Doc.Blocks[^1].Note!.Returns.SequenceEqual([0, 5]), true, "뒤쪽 각주의 복귀 위치 보정");
        var typed = new Editor(Markdown.ReadFile("[설치법]\n\n[설치법]: /install"));
        foreach (char c in "[^1]") typed.Insert(c.ToString());
        Eq(Markdown.Write(typed.Doc), "[^1] [설치법]\n\n[설치법]: /install", "각주 직접 입력과 한글 참조 이름 유지");
    }

    private static void ImeReplacement()
    {
        const string raw = "앞[^a] 중간[^b] 끝\n\n[^b]: 두 번째\n\n[^a]: 첫";
        foreach (var (start, end, used, offset) in new[] { (2, 6, "a", 1), (0, 2, "b", 4) })
        foreach (bool deleteFirst in new[] { false, true })
        {
            var e = new Editor(Markdown.ReadFile(raw));
            e.Select(start, end);
            if (deleteFirst)
            {
                e.BeginImeReplacement();
                e.Insert("한");
            }
            else
            {
                e.Compose("한", 1, 1);
                e.FinishComposition();
            }

            Eq(e.Caret, start + 1, "조합 확정 후 본문 입력 위치 유지");
            Eq(Numbers(e.Doc), "1", "남은 각주 참조에 즉시 첫 번호 부여");
            var unused = e.Doc.Blocks[1].Note!;
            var active = e.Doc.Blocks[2].Note!;
            Eq((unused.Number, unused.Returns.Length), (0, 0), "참조가 사라진 각주 번호와 복귀 위치 해제");
            Eq((active.Id, active.Number, active.Returns.Single()), (used, 1, offset), "인용 중인 각주의 순서와 복귀 위치 갱신");
            string saved = Markdown.Write(e.Doc);
            var reopened = Markdown.ReadFile(saved);
            Eq((reopened.Text, Numbers(reopened)), (e.Doc.Text, Numbers(e.Doc)), "조합 확정 직후와 재열기의 각주 순서와 번호 일치");
            e.Undo();
            Eq((Markdown.Write(e.Doc), e.Anchor, e.Caret, e.CanUndo), (raw, start, end, false), "한 번에 원문과 선택 영역 복원");
            e.Redo();
            Eq(Markdown.Write(e.Doc), saved, "다시 실행해도 각주 재배치 유지");
        }
    }

    private static Document Recover(Document doc)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, doc);
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        return RecoveryFormat.Read(archive);
    }

    private static void NestedDefinitions()
    {
        const string raw = "글[^c]과[^a] 또[^b]\n\n> [^a]: 인용 설명\n\n3. 앞\n4. [^b]: 목록 설명\n5. 뒤\n\n" +
            "<details open>\n<summary>제목</summary>\n\n[^c]: 접기 설명\n\n</details>\n\n끝[^a]";
        var e = new Editor(Markdown.Read(raw));
        Eq(Numbers(e.Doc), "1,2,3,2", "컨테이너 안의 정의도 본문 첫 참조 순서로 번호 부여");
        Eq(e.Doc.Blocks.TakeLast(3).Select(b => (b.Note!.Number, b.Text))
            .SequenceEqual([(1, "접기 설명"), (2, "인용 설명"), (3, "목록 설명")]), true, "컨테이너 밖으로 이동한 각주 번호와 순서");
        Eq(e.Doc.Blocks.TakeLast(3).All(b => b.Path.IsEmpty), true, "문서 끝의 각주는 모두 최상위");
        Eq(e.Doc.Blocks[1].Kind, Kind.Quote, "각주만 있던 인용 유지");
        Eq((e.Doc.Blocks[3].Text, e.Doc.Blocks[3].Number, e.Doc.Blocks[4].Number), ("", 4, 5), "빈 항목과 다음 번호 유지");
        Eq(e.Doc.Blocks[^2].Note!.Returns.SequenceEqual([3, e.Doc.Start(6) + 1]), true, "빈 항목 뒤의 두 번째 복귀 위치");
        Eq(Markdown.Write(e.Doc), raw, "본문 편집 전에는 중첩 각주 원문 유지");
        e = new Editor(Recover(e.Doc));
        foreach (string text in new[] { "인용 설명", "목록 설명", "접기 설명", "끝" })
        {
            int at = e.Doc.Text.IndexOf(text, StringComparison.Ordinal);
            int target = raw.IndexOf(text, StringComparison.Ordinal);
            e.Move(at);
            e.SetSourceMode(true);
            Eq(e.Caret, target, "복구 후 원문 위치로 이동 " + text);
            e.Move(target + 1);
            e.SetSourceMode(false);
            Eq(e.Caret, at + 1, "이동한 각주와 본문 위치 복원 " + text);
        }
        e.Move(0);
        e.Insert("새", false);
        var saved = Markdown.Write(e.Doc);
        Eq(saved, "새글[^c]과[^a] 또[^b]\n\n>\n\n3. 앞\n4.\n5. 뒤\n\n<details open>\n<summary>제목</summary>\n\n</details>\n\n" +
            "끝[^a]\n\n[^c]: 접기 설명\n\n[^a]: 인용 설명\n\n[^b]: 목록 설명", "본문 편집 후 빈 컨테이너를 남기고 각주는 끝에 저장");
        Eq(Markdown.ReadFile(saved).Text, e.Doc.Text, "중첩 각주가 있던 문서 다시 열기");
        e.Undo();
        Eq(Markdown.Write(e.Doc), raw, "첫 본문 편집 취소 시 컨테이너 안 원문 복구");

        const string oldRaw = "글[^a]과[^b]\n\n[^b]: 바깥\n\n> [^a]: 안쪽";
        var old = Markdown.ReadFragment("글[^a]과[^b]\n\n> [^a]: 안쪽\n\n[^b]: 바깥", Markdown.Read("")) with
            { Verbatim = oldRaw, SourceOrder = [0, 2, 1] };
        var restored = Recover(old);
        Eq(restored.SourceOrder.SequenceEqual(Markdown.Read(oldRaw).SourceOrder), true, "최상위 정의만 옮겼던 복구본의 원문 순서 갱신");

        const string unused = "> [^a]: **첫째**\r\n>\r\n>     둘째\r\n\r\n본문\r\n";
        var typed = new Editor(Markdown.ReadFile(unused));
        Eq(typed.Doc.Blocks[0].Quoted, true, "인용하지 않은 정의는 원래 자리에 유지");
        typed.Move(typed.Doc.Text.Length);
        foreach (char c in "[^a]") typed.Insert(c.ToString());
        Eq(typed.Caret, typed.Doc.Start(1) + 3, "직접 입력한 참조와 함께 캐럿도 이동");
        Eq(Markdown.Write(typed.Doc), ">\r\n\r\n본문[^a]\r\n\r\n[^a]: **첫째**\r\n\r\n    둘째\r\n",
            "첫 참조를 입력하면 인용에서 여러 줄 각주를 꺼내고 개행과 서식 유지");

        var pair = new Editor(Markdown.ReadFile("글[^b]과[^a]\n\n> [^a]: 하나\n> [^b]: 둘"));
        pair.Insert("새");
        Eq(Markdown.Write(pair.Doc), "새글[^b]과[^a]\n\n>\n\n[^b]: 둘\n\n[^a]: 하나", "같은 인용의 정의 둘은 빈 인용 하나만 남김");

        foreach (var (before, after) in new[]
        {
            ("> [^a]: 설명", ">"),
            ("- [^a]: 설명", "-"),
            ("> [^a]: 설명\n>\n> 뒤", "> 뒤"),
            ("> 앞\n>\n> [^a]: 설명\n>\n> 뒤", "> 앞\n>\n> 뒤"),
            ("> 앞\n>\n> [^a]: 설명", "> 앞"),
            ("- [^a]: 설명\n\n  뒤\n- 다음", "- 뒤\n- 다음"),
            ("> - [^a]: 설명\n> - 다음", "> -\n> - 다음"),
            ("- 앞\n\n  [^a]: 설명\n- 다음", "- 앞\n- 다음"),
            ("- [^a]: 설명\n\n  [x] 뒤", "- \\[x\\] 뒤"),
            ("> [^a]: 설명\n>\n> [!NOTE]\n> 뒤", "> \\[!NOTE\\] 뒤"),
            ("> 2. 위\n>\n> [^a]: 설명\n>\n> 1. 아래", "> 2. 위\n>\n> 1) 아래"),
            ("<details>\n<summary>제목</summary>\n\n본문\n\n[^a]: 설명\n\n</details>",
                "<details>\n<summary>제목</summary>\n\n본문\n\n</details>")
        })
        {
            var nested = new Editor(Markdown.ReadFile("글[^a]\n\n" + before));
            nested.Insert("수정");
            string md = Markdown.Write(nested.Doc);
            Eq(md, "수정글[^a]\n\n" + after + "\n\n[^a]: 설명", "각주만 꺼내고 나머지 구조 유지 " + before);
            var opened = Markdown.Read(md);
            Eq(opened.Text, nested.Doc.Text, "각주 이동 후 재열기 " + before);
            Eq(opened.Blocks.Select(b => (b.Kind, b.Number)).SequenceEqual(nested.Doc.Blocks.Select(b => (b.Kind, b.Number))),
                true, "저장 후에도 문단 서식과 번호 유지 " + before);
        }
    }

    private static void TypedDefinition()
    {
        var typed = Type("본문[^a]");
        typed.Enter();
        foreach (char c in "[^a]: 설명") typed.Insert(c.ToString());
        Eq((typed.Current.Kind, typed.Current.Content.PlainText, Numbers(typed.Doc)),
            (Kind.Body, "[^a]: 설명", "0,0"), "직접 입력한 각주 참조 뒤의 콜론과 공백은 본문에 유지");
        const string saved = "본문[^a]\n\n[^a]\\: 설명";
        Eq(Markdown.Write(typed.Doc), saved, "문단 맨 앞의 각주 참조 뒤 콜론 보호");
        var reopened = Markdown.ReadFile(saved);
        Eq((reopened.Text, Numbers(reopened)), (typed.Doc.Text, "0,0"), "재열기 후에도 정의를 만들지 않음");
        typed.SetSourceMode(true);
        Eq(typed.Doc.Text, saved, "소스 모드에 보호한 콜론 표시");
        int slash = typed.Doc.Text.IndexOf('\\');
        typed.Move(slash);
        typed.Delete(false);
        typed.SetSourceMode(false);
        Eq((Numbers(typed.Doc), typed.Doc.Blocks[^1].Note?.Id, typed.Doc.Blocks[^1].Text),
            ("1", "a", "설명"), "소스 모드에서는 각주 정의 입력 허용");

        foreach (var (first, middle, last) in new[] { ("- ", "- ", "- "), ("1. ", "2. ", "3. ") })
        {
            const string definition = "\n\n[^a]: 원래 설명";
            var list = new Editor(Markdown.ReadFile(first + "앞\n" + last + "뒤" + definition));
            list.Move(1);
            list.Enter();
            foreach (char c in "[^a]: 설명") list.Insert(c.ToString());
            string md = Markdown.Write(list.Doc);
            Eq(md, first + "앞\n" + middle + "[^a]\\: 설명\n" + last + "뒤" + definition,
                "항목 맨 앞에 입력해도 기존 각주와 중복되지 않게 저장");
            var opened = new Editor(Markdown.ReadFile(md));
            Eq((opened.Doc.Text, Numbers(opened.Doc), opened.Doc.Blocks.Count(b => b.Note != null)),
                (list.Doc.Text, "1", 1), "목록을 다시 열어도 같은 이름의 각주 번호와 정의 유지");
            Eq(opened.ListGapBefore(2), ListGap.Tight, "다음 항목과의 간격 유지");
            opened.Move(opened.Doc.Start(1) + opened.Doc.Blocks[1].Length);
            opened.Insert("!");
            Eq(Markdown.Write(opened.Doc), md.Replace(": 설명", ": 설명!"), "다시 편집해도 콜론 보호와 목록 간격 유지");
        }
        Eq(Markdown.Write(Type("[^a]:").Doc), @"[^a]\:", "공백 없이 끝난 콜론도 보호");
        Eq(Markdown.Write(Type("글[^a]: 설명").Doc), "글[^a]: 설명", "문장 중간의 콜론은 그대로 저장");
    }

    public static void Model()
    {
        AdjacentLinks();
        ImeReplacement();
        NestedDefinitions();
        TypedDefinition();
        var e = new Editor(Markdown.ReadFile(Raw));
        Eq(e.Doc.Text, "앞\uFFFC 중간\uFFFC 끝\uFFFC\n뒷문단\n첫 각주\n두 번째", "본문과 각주를 첫 참조 순서로 표시");
        Eq(Numbers(e.Doc), "1,2,1", "같은 각주는 이름의 대소문자와 관계없이 같은 번호");
        Eq(e.Doc.Blocks[2].Note!.Returns.SequenceEqual([1, 8]), true, "첫 번째 각주의 두 복귀 위치");
        Eq(e.Doc.Blocks[2].Content.Styles[0].Has(Mark.Bold), true, "각주 내부 굵게");
        Eq(Markdown.Write(e.Doc), Raw, "편집하지 않고 저장하면 각주의 원래 위치와 개행 유지");
        var original = e.Doc;
        foreach (var (body, source) in new[] { ("뒷문단", "뒷문단"), ("첫 각주", "첫** 각주"), ("두 번째", "두 번째") })
        {
            int at = original.Text.IndexOf(body, StringComparison.Ordinal);
            int target = Raw.ReplaceLineEndings("\n").IndexOf(source, StringComparison.Ordinal);
            e.Move(at);
            e.SetSourceMode(true);
            Eq(e.Caret, target, "원문 위치로 이동 " + body);
            e.Move(target + 1);
            e.SetSourceMode(false);
            Eq(e.Caret, at + 1, "재배치된 본문 위치로 이동 " + body);
        }
        e.Select(0, original.Start(1) + 2);
        e.SetSourceMode(true);
        Eq(e.HasSelection, false, "중간에 있던 각주를 선택 범위에 추가하지 않음");
        e.SetSourceMode(false);
        Eq((e.Anchor, e.Caret), (0, original.Start(1) + 2), "왕복 후 선택 복원");
        e.Select(original.Text.Length, 0);
        e.SetSourceMode(true);
        Eq(e.SelectedText, Raw.ReplaceLineEndings("\n"), "각주 재배치 후 전체 선택도 원문 전체에 대응");
        e.SetSourceMode(false);
        Eq(e.IsCurrent(original), true, "모드 전환은 편집이 아님");
        e.Move(0);
        e.Insert("맨", false);
        const string saved = "맨앞[^a] 중간[^b] 끝[^A]\r\n\r\n뒷문단\r\n\r\n[^a]: **첫** 각주\r\n\r\n[^b]: 두 번째";
        Eq(Markdown.Write(e.Doc), saved, "첫 편집 이후 각주를 끝으로 이동");
        Eq(e.Doc.Blocks[2].Note!.Returns.SequenceEqual([2, 9]), true, "편집 후 복귀 위치도 갱신");
        Eq(Markdown.ReadFile(saved).Text, e.Doc.Text, "저장 후 다시 열기");
        Eq(Markdown.Write(Markdown.Read(saved)), saved, "재저장 시 차이 없음");
        e.Undo();
        Eq(Markdown.Write(e.Doc), Raw, "최초 편집 취소 시 원문 위치 복원");
        e.Redo();
        Eq(e.ReplaceMatches(new(e.Doc, "각주"), "설명"), 1, "각주 내용 검색·치환");
        Eq(e.ReplaceMatches(new(e.Doc, "중간"), "가운데"), 1, "참조 문단 검색·치환");
        Eq(Markdown.Write(e.Doc), saved.Replace("각주", "설명").Replace("중간", "가운데"), "참조와 정의 이스케이프 방지");
        e.Select(2, 3);
        var copy = e.CopySelection();
        Eq(e.SelectedText, "[^a]", "선택한 참조의 원문 복사");
        e.Delete(true);
        Eq(Numbers(e.Doc), "1,2", "첫 참조 삭제 후 순서 재계산");
        Eq(e.Doc.Blocks[^1].Note!.Id, "a", "정의 순서도 함께 갱신");
        e.Move(2);
        e.Paste(copy);
        Eq(Numbers(e.Doc), "1,2,1", "참조 붙여넣기로 같은 정의 재사용");
        Eq(e.Caret, 3, "각주 순서가 바뀌어도 본문 캐럿 유지");

        foreach (var doc in new[] { original, e.Doc })
        {
            var restored = Recover(doc);
            Eq(Markdown.Write(restored), Markdown.Write(doc), "복구본 저장");
            Eq(Numbers(restored), "1,2,1", "복구 시 각주 재연결");
        }

        var added = new Editor(Markdown.ReadFile("글자[^1]"));
        added.Move(1);
        added.InsertFootnote();
        Eq(added.Current.Note?.Id, "2", "이미 사용한 미정의 이름과 충돌 방지");
        Eq(added.Caret, added.Doc.Text.Length, "삽입 직후 각주 내용에 입력");
        added.Insert("첫줄", false);
        added.Enter();
        added.Insert("둘째줄", false);
        Eq(Markdown.Write(added.Doc), "글[^2]자[^1]\n\n[^2]: 첫줄\n    둘째줄", "여러 줄 각주 저장");
        added.Enter();
        Eq(Markdown.ReadFile(Markdown.Write(added.Doc)).Text, added.Doc.Text, "마지막 빈 줄도 각주 안에 유지");
        added.Undo();
        var edited = new Editor(Markdown.ReadFile(Markdown.Write(added.Doc)));
        edited.Move(edited.Doc.Text.Length);
        edited.Insert("!");
        Eq(Markdown.Write(edited.Doc), Markdown.Write(added.Doc) + "!", "각주 편집 후 둘째 줄 들여쓰기 보존");
        edited.Move(1);
        edited.Delete(false);
        Eq(edited.Doc.Blocks[^1].Note?.Number, 0, "마지막 참조 삭제 시 정의는 보존");
        Eq(edited.Doc.Blocks[^1].Note!.IsUnused, true, "마지막 참조를 지우면 미사용 각주로 표시");
        Eq(Markdown.Write(edited.Doc).Contains("[^2]: 첫줄"), true, "고아 정의 보존");
        edited.Undo();
        Eq(Numbers(edited.Doc), "1,0", "마지막 참조 삭제 취소");
        Eq(edited.Doc.Blocks[^1].Note!.IsUnused, false, "참조를 복원하면 미사용 표시 해제");
        foreach (var sample in new[] { "# 제목[^a]", "> 인용[^a]", "- 목록[^a]", "| 열 |\n|---|\n| 셀[^a] |",
            "<details>\n<summary>접기</summary>\n\n내용[^a]\n\n</details>" })
        {
            var container = new Editor(Markdown.ReadFile(sample + "\n\n[^a]: 내용"));
            Eq(Numbers(container.Doc), "1", "중첩 본문 참조 " + sample);
            container.Move(container.Doc.Text.IndexOf('\uFFFC'));
            container.Insert("수정", false);
            Eq(Numbers(Markdown.ReadFile(Markdown.Write(container.Doc))), "1", "중첩 본문 편집 " + sample);
        }
        const string adjacent = "내용[^a] [안내][문서]\n\n[^a]: 각주\n[문서]: /a";
        var joined = Markdown.ReadFile(adjacent);
        Eq(joined.Blocks.Count, 2, "빈 줄 없는 링크 정의는 각주의 연속 줄");
        Eq(joined.Blocks[0].Content.Styles.Any(s => s.Link != null), false, "연속 줄로 링크를 만들지 않음");
        var separated = Markdown.ReadFile(adjacent.Replace("\n[문서]", "\n\n[문서]"));
        Eq(separated.Blocks[0].Content.Styles.Any(s => s.Link == "/a"), true, "빈 줄로 분리한 링크 정의");
        const string examples = "예시 \u0060[^a]\u0060 \\[^a] [^a](url) ![^a](pic) [링크][r] ![그림][r] [^a]\n\n" +
            "~~~\n[^a]: 코드\n~~~\n\n[r]: /page\n\n[^a]: 실제";
        var mixed = new Editor(Markdown.ReadFile(examples));
        Eq(Numbers(mixed.Doc), "1", "코드·이스케이프·링크·이미지 제외");
        Eq(mixed.Doc.Blocks[0].Content.Images().Count(), 2, "참조 이미지와 일반 이미지 유지");
        mixed.Insert("수정");
        Eq(Numbers(Markdown.ReadFile(Markdown.Write(mixed.Doc))), "1", "예시가 있는 문단 저장");
        foreach (var ambiguous in new[] { "인용[^a]\n\n> [^a]: 설명\n\n[^A]: 중복", "중복[^a]\n\n[^a]: 하나\n[^a]: 둘" })
        {
            var ambiguousEditor = new Editor(Markdown.ReadFile(ambiguous));
            Eq(Numbers(ambiguousEditor.Doc), "0", "이동할 수 없는 정의의 참조는 원문 노출");
            Eq(ambiguousEditor.Doc.Blocks.Count(b => b.Note is { IsUnused: false }), 2,
                "참조가 있는 중복 정의에 미사용 표시 안 함");
            ambiguousEditor.Insert("수정");
            Eq(Markdown.Write(ambiguousEditor.Doc), "수정" + ambiguous, "중첩·중복 정의 위치 유지");
            ambiguousEditor.Move(ambiguousEditor.Doc.Text.IndexOf('\uFFFC'));
            ambiguousEditor.Delete(false);
            Eq(ambiguousEditor.Doc.Blocks.Count(b => b.Note is { IsUnused: true }), 2,
                "마지막 참조를 지우면 중복 정의도 모두 미사용으로 표시");
        }
        var shared = new Editor(Markdown.ReadFile("글[^a]\n\n[^a]: 첫 [링크][r]\n    둘째\n\n[r]: /a"));
        shared.Select(shared.Doc.Start(1), shared.Doc.Start(1) + 1);
        shared.EditLabel("[r]: /b");
        Eq(shared.Doc.Blocks[^1].Text, "첫 링크\n둘째", "공유 링크 변경 후 각주 기호가 본문에 나타나지 않음");
        Eq(shared.Doc.Blocks[^1].Content.Styles[2].Link, "/b", "각주 안의 참조형 링크도 갱신");
        var photos = Markdown.ReadFile("글[^n]\n\n[^n]: ![A](a.png)\n\n![B](b.png)");
        var changed = photos.Blocks.ToBuilder();
        foreach (int i in new[] { 1, 2 })
        {
            var image = changed[i].Content.Images().Single();
            changed[i] = changed[i].WithImage(image.Offset, image.Image with { Target = $"{i}.png" });
        }
        Eq(Markdown.Write(Markdown.WithImagePaths(photos, changed.ToImmutable())),
            "글[^n]\n\n[^n]: ![A](2.png)\n\n![B](1.png)", "원문과 화면 순서가 다른 이미지 경로 교체");
        var deleted = new Editor(Markdown.ReadFile(Raw));
        deleted.Select(0, deleted.Doc.Text.Length);
        Eq(deleted.SelectedText.Contains("[^a]: 첫 각주"), true, "전체 선택의 평문에도 각주 이름 보존");
        deleted.Delete(false);
        Eq(deleted.Doc.Text, "", "전체 삭제 시 각주도 삭제");
        deleted.Undo();
        Eq(Markdown.Write(deleted.Doc), Raw, "전체 삭제 취소");
        deleted.InsertFootnote();
        deleted.Select(0, deleted.Doc.Text.Length);
        deleted.Delete(false);
        Eq(deleted.Doc.Blocks.Single().Kind, Kind.Body, "새로 삽입한 빈 각주도 전체 삭제에 포함");
        Eq(Numbers(Type("\u0060[^a]\u0060").Doc), "", "인라인 코드 직접 입력은 참조로 변환하지 않음");
        var switched = new Editor(Markdown.ReadFile(Raw));
        switched.SetSourceMode(true);
        switched.Move(0);
        switched.Insert("원문", false);
        switched.SetSourceMode(false);
        Eq(Markdown.Write(switched.Doc), "원문" + Raw, "소스에서만 편집하면 정의 위치 유지");
        switched.Insert("수정", false);
        switched.SetSourceMode(true);
        Eq(switched.Doc.Text.EndsWith("[^b]: 두 번째"), true, "본문 수정 후 소스도 같은 각주 순서");
        switched.Undo();
        Eq(Markdown.Write(switched.Doc), "원문" + Raw, "소스에서 본문 수정 취소");
    }

    public static void Window()
    {
        var window = new MainWindow(new RemoteImageSource());
        var files = new TestDialogs();
        window.Model.Dialogs = files;
        window.Show();
        WaitForUi(() => !window.Model.Busy);
        var surface = window.Surface;
        var editor = surface.Editor;
        editor.Paste(Raw);
        editor.Move(0);
        PumpUi();
        void Click(Point point, KeyModifiers modifiers = KeyModifiers.None)
        {
            point = ToWindow(surface, point);
            window.MouseMove(point, modifiers);
            window.MouseDown(point, modifiers);
            window.MouseUp(point, modifiers);
            PumpUi();
        }
        var ctrl = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        var second = surface.GetTextBounds(8, 1);
        Eq(second.Width < 18, true, "각주 번호는 작은 위첨자");
        Click(second.Center, ctrl);
        Eq(editor.Caret, editor.Doc.Start(2), "두 번째 인용에서 첫 각주로 이동");
        Click(surface.FootnoteReturnBounds(1).Center);
        Eq(editor.Caret, 8, "두 번째 복귀 링크는 두 번째 인용으로");
        Click(surface.GetTextBounds(1, 1).Center, ctrl);
        Click(surface.FootnoteReturnBounds(0).Center);
        Eq(editor.Caret, 1, "첫 복귀 링크는 첫 인용으로");
        window.Click("InsertButton");
        window.Click("FootnoteItem");
        PumpUi();
        Eq(editor.Current.Note?.Number, 1, "도구 모음으로 첫 인용 앞에 삽입");
        editor.Insert("새 각주");
        Eq(Numbers(editor.Doc), "1,2,3,2", "삽입 후 전체 순서 재계산");
        editor.Undo();
        editor.Undo();
        Eq(Markdown.Write(editor.Doc), Raw, "삽입과 각주 편집 취소");

        files.NextOpen = new MemoryFile("중첩.md", "글[^a]\n\n> [^a]: 인용 설명");
        window.Model.LoadFixture();
        Click(surface.GetTextBounds(1, 1).Center, ctrl);
        Eq(surface.Editor.Current.Note?.Number, 1, "인용 안에 있던 각주로 이동");
        Click(surface.FootnoteReturnBounds(0).Center);
        Eq(surface.Editor.Caret, 1, "인용에서 꺼낸 각주의 복귀 링크");

        files.NextOpen = new MemoryFile("목록.md", "- 앞\n- 뒤\n\n[^a]: 원래 설명");
        window.Model.LoadFixture();
        surface.Focus();
        surface.Editor.Move(1);
        window.KeyDown(PhysicalKey.Enter);
        window.KeyUp(PhysicalKey.Enter);
        foreach (char c in "[^a]: 설명") window.TextInput(c.ToString());
        window.Model.Save();
        window.Model.LoadFixture();
        Eq(Markdown.Write(surface.Editor.Doc), "- 앞\n- [^a]\\: 설명\n- 뒤\n\n[^a]: 원래 설명",
            "목록에서 입력한 각주 참조와 콜론을 저장하고 다시 열기");
        Click(surface.GetTextBounds(surface.Editor.Doc.Start(1), 1).Center, ctrl);
        Eq(surface.Editor.Current.Text, "원래 설명", "목록의 각주 번호에서 기존 정의로 이동");

        const string unused = "본문에서 인용한 각주입니다.[^a]\n\n[^b]: 나중에 쓸 **설명**입니다.\n\n[^a]: 인용한 설명입니다.";
        files.NextOpen = new MemoryFile("각주.md", unused);
        window.Model.LoadFixture();
        using (var frame = window.Capture())
        {
            var block = surface.GetBlockBounds(1);
            var p = ToWindow(surface, new Point(block.Left + 4, block.Top - 11));
            float scale = (float)window.Native.RenderScale;
            Eq(frame.GetPixel((int)(p.X * scale), (int)(p.Y * scale)), Color.Parse("#DEE7E3"), "미사용 각주 레이블 배경");
        }
        Eq(Markdown.Write(surface.Editor.Doc), unused, "미사용 각주 표시가 원문에 섞이지 않음");
        surface.Editor.Move(0);
        foreach (char c in "[^B]") surface.Editor.Insert(c.ToString());
        Eq(surface.Editor.Doc.Blocks[1].Note is { Id: "b", Number: 1, IsUnused: false }, true,
            "미사용 각주를 첫 번째로 인용하면 표시 대신 번호 부여");

        files.NextOpen = new MemoryFile("참조.md", "[r] 본문\n\n[r]: https://a.org");
        window.Model.LoadFixture();
        window.Click("InsertButton");
        window.Click("FootnoteItem");
        surface.Editor.Insert("설명");
        window.Model.Save();
        window.Model.LoadFixture();
        var body = surface.Editor.Doc.Blocks[0];
        Eq((body.Text, body.Content.Styles[0].Label?.FootnoteNumber, body.Content.Styles[2].Link),
            ("\uFFFC r 본문", (int?)1, "https://a.org"), "도구 모음에서 링크 앞에 넣은 각주와 링크를 저장하고 다시 열기");
        window.Close();
    }
}
