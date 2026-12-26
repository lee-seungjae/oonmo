using System.IO.Compression;
using System.Text.Json.Nodes;
using Oonmo;
using static Checks;

static class ReferenceLinks
{
    public static void Run()
    {
        Boundaries();
        Paste();
        EditDefinition();
        LegacyRecovery();
        const string defs = "\r\n\r\n[문서]: guide.md \"도움말\"\r\n[문서]: ignored.md\r\n[미사용]: old.md\r\n";
        const string line = "[안내][문서]와 [설명][문서]";
        var e = new Editor(Markdown.ReadFile(line + defs));
        Eq(e.Doc.Text, "안내와 설명\n" + defs.Trim().ReplaceLineEndings("\n"), "정의는 본문에 원문으로 표시");
        Eq(e.Current.Content.Styles[0].Link, "guide.md", "첫 유효 정의가 우선");
        e.Move(1);
        e.SetLink("new.md");
        Eq(Markdown.Write(e.Doc), "[안내](new.md \"도움말\")와 [설명][문서]" + defs, "주소를 바꾼 링크만 인라인으로 전환");
        e.Undo();
        e.Move(e.Doc.Blocks[0].Length);
        e.Insert("입니다", false);
        Eq(Markdown.Write(e.Doc), line + "입니다" + defs, "같은 문단의 주변 글자를 편집해도 두 참조 모두 보존");
        e.Move(1);
        e.Insert("전", false);
        Eq(Markdown.Write(e.Doc), "[안전내](guide.md \"도움말\")와 [설명][문서]입니다" + defs, "문구를 수정한 링크의 주소와 제목 유지");
        e.Undo();
        e.ReplaceMatches(new SearchResults(e.Doc, "설명"), "본문");
        Eq(Markdown.Write(e.Doc), "[안내][문서]와 [본문](guide.md \"도움말\")입니다" + defs, "찾기 바꾸기도 해당 참조만 전환");
        e.Undo();
        e.Select(0, e.Doc.Start(1));
        e.Delete(true);
        Eq(Markdown.Write(e.Doc), defs[4..], "참조를 모두 지워도 정의를 버리지 않음");
        e.Undo();
        e.Select(0, 2);
        var clip = e.CopySelection();
        Eq(Markdown.Write(clip), "[안내](guide.md \"도움말\")", "복사본의 링크는 원래 문서에서 독립");
        var other = new Editor(Markdown.ReadFile("옆 [문서]\n\n[문서]: other.md"));
        other.Move(0);
        other.Paste(clip);
        Eq(Markdown.ReadFile(Markdown.Write(other.Doc)).Blocks[0].Content.Styles[0].Link, "guide.md", "붙여넣은 링크가 다른 문서의 정의와 충돌하지 않음");

        const string picture = "![**도표**][그림] 옆 ![그림][]";
        const string target = "\n\n[그림]: <a b.png> '제목'";
        var image = new Editor(Markdown.ReadFile(picture + target));
        Eq(image.Doc.PlainText, "도표 옆 그림\n" + target.Trim(), "이미지 대체 텍스트와 축약형");
        image.Move(image.Doc.Blocks[0].Length);
        image.Insert("!", false);
        Eq(Markdown.Write(image.Doc), picture + "!" + target, "이미지 설명의 원문 서식 유지");
        image.Select(0, 1);
        image.EditImage(image.SelectedImage! with { Alt = "바뀜" });
        Eq(Markdown.Write(image.Doc), "![바뀜](<a b.png> '제목') 옆 ![그림][]!" + target, "바뀐 그림만 인라인으로 전환");
        image.Undo();
        image.EditImage(image.SelectedImage! with { Width = 72 });
        Eq(Markdown.Write(image.Doc).Contains("width=\"72\" title=\"제목\"> 옆 ![그림][]!" + target), true, "크기 변경 시 해당 그림만 너비 있는 태그로 전환");
        image.Undo();
        var copy = image.CopySelection();
        Eq(Markdown.Write(copy), "![도표](<a b.png> '제목')", "참조형 이미지의 독립 복사");
        var doc = Markdown.ReadFile(picture + target);
        var block = doc.Blocks[0];
        var moved = block.WithImage(0, block.Content.Styles[0].Image! with { Target = "B.assets/p.png" });
        var updated = Markdown.WithImagePaths(doc, doc.Blocks.SetItem(0, moved));
        Eq(Markdown.Write(updated), "![도표](<B.assets/p.png> '제목') 옆 ![그림][]" + target, "다른 이름으로 저장할 때 공유 정의 보호");

        const string mixed = "[앞]: first\n\n[가 **나**][앞] ![그림][뒤]\n\n[뒤]: chart.png\n\n끝";
        var saved = new Editor(Markdown.ReadFile(mixed));
        saved.Move(saved.Doc.Text.Length);
        saved.Insert("!", false);
        Eq(Markdown.Write(saved.Doc), mixed + "!", "정의의 원래 위치 보존");
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, saved.Doc);
        using var archive = new ZipArchive(memory, ZipArchiveMode.Read);
        var recovered = new Editor(RecoveryFormat.Read(archive));
        recovered.Move(recovered.Doc.Start(1));
        recovered.Insert("앞 ", false);
        Eq(Markdown.Write(recovered.Doc), mixed.Replace("[가", "앞 [가") + "!", "복구 후에도 여러 서식과 그림의 원문 유지");
        recovered.SetSourceMode(true);
        Eq(recovered.Doc.Text, Markdown.Write(recovered.BodyDocument), "소스 모드에 원문과 정의 표시");

        foreach (string raw in new[] {
            "[링크][Foo  bar]\n\n[foo\tBAR]: /uri",
            "[Foo][]\n\n> [foo]: /uri",
            "[Foo]\n\n- [foo]: /uri",
            "[foo]\n\n[foo]:\n  /uri\n  '여러 줄\n제목'",
            "[foo]\n\n    [foo]: 코드\n\n[foo]: /uri",
            "[foo]\n\n~~~\n[foo]: 코드\n~~~\n\n[foo]: /uri",
            "[foo]\n\n문장\n[foo]: 문단\n\n[foo]: /uri",
            "[ẞ]\n\n[SS]: /uri",
            "[foo]\n\n[foo]: /uri\n[foo]: second"
        })
        {
            var editor = new Editor(Markdown.ReadFile(raw + "\n\n끝"));
            Eq(editor.Doc.Blocks[0].Content.Styles[0].Link, "/uri", "문서 범위의 참조 해석 " + raw);
            editor.Move(editor.Doc.Text.Length);
            editor.Insert("!", false);
            Eq(Markdown.Write(editor.Doc), raw + "\n\n끝!", "다른 블록 편집 후 원문 유지 " + raw);
        }
        foreach (string raw in new[] {
            "> [a][id]\n> \n> [id]: /u",
            "- [id]: /u\n  - [a][id]\n- 다음",
            "[id]: /u\n\n[첫 줄\n둘째 줄][id]",
            "[id]: /u\n\n[![그림][id]][id]",
            "[id]: /u\n\n<kbd>[id]</kbd>"
        })
        {
            var editor = new Editor(Markdown.ReadFile(raw + "\n\n마지막"));
            editor.Move(editor.Doc.Text.Length);
            editor.Insert("!", false);
            Eq(Markdown.Write(editor.Doc), raw + "\n\n마지막!", "중첩 블록의 원래 경계 유지 " + raw);
            editor.Move(editor.Doc.Blocks[0].Length);
            editor.Insert("!", false);
            Eq(Markdown.ReadFile(Markdown.Write(editor.Doc)).Text, editor.Doc.Text, "편집 후 중첩 참조 유지 " + raw);
        }

        var pair = new Editor(Markdown.ReadFile("[가] [나]\n\n[가]: a\n[나]: b"));
        pair.Select(1, 2);
        pair.Delete(true);
        Eq(Markdown.Write(pair.Doc), "[가][][나]\n\n[가]: a\n[나]: b", "단축형이 맞닿아도 하나의 참조로 합쳐지지 않음");
        var caret = new Editor(Markdown.ReadFile("[가]: a\n\n[가] ![그림][가] 뒤"));
        caret.Move(caret.Doc.Start(1));
        caret.SetSourceMode(true);
        Eq(caret.Caret, caret.Doc.Text.IndexOf("\n\n", StringComparison.Ordinal) + 3, "소스의 정의가 아닌 문구로 이동");
        caret.SetSourceMode(false);
        caret.Move(caret.Doc.Start(1) + 2);
        caret.SetSourceMode(true);
        Eq(caret.Caret, caret.Doc.Text.IndexOf("![", StringComparison.Ordinal), "참조형 그림의 소스 위치");
        var modes = new Editor(Markdown.ReadFile("[가][r] ![그림][r]\n\n[r]: a"));
        modes.SetSourceMode(true);
        modes.Select(modes.Doc.Text.Length - 1, modes.Doc.Text.Length);
        modes.Insert("b", false);
        modes.SetSourceMode(false);
        Eq(modes.Doc.Blocks[0].Content.Styles[0].Link, "b", "소스 모드에서 정의를 수정하면 링크에 반영");
        Eq(modes.Doc.Blocks[0].Content.Images().Single().Image.Target, "b", "소스 모드에서 정의를 수정하면 그림에도 반영");
        Eq(Markdown.ReadFile("본문[^1]\n\n[^1]: 설명").Text, "본문[^1]\n[^1]: 설명", "각주를 참조 링크로 읽지 않음");
        Eq(Markdown.ReadFile("[없음][정의]").Text, "[없음][정의]", "정의가 없으면 일반 글자");
        Eq(Markdown.ReadFile("[foo](url)\n\n[foo]: /uri").Blocks[0].Content.Styles[0].Link, "url", "직접 쓴 링크 우선");
        var only = new Editor(Markdown.ReadFile("[foo]: /uri"));
        Eq(only.Doc.Text, "[foo]: /uri", "정의만 있는 문서에서도 원문 편집");
        only.Move(only.Doc.Text.Length);
        only.Enter();
        only.Insert("내용", false);
        Eq(Markdown.Write(only.Doc), "[foo]: /uri\n\n내용", "본문을 시작해도 정의를 지우지 않음");
        var table = Markdown.ReadFile("| [가][a] | ![나][a] |\n| --- | --- |\n\n[a]: a.png");
        Eq(table.Blocks[0].Content.Styles[0].Link, "a.png", "표 안에서 링크 해석");
        Eq(table.Blocks[1].Content.OnlyImage?.Target, "a.png", "표 안에서 이미지 해석");
    }

    private static void Boundaries()
    {
        foreach (string prefix in new[] { "> ", "> > ", "- " })
        {
            string cont = prefix == "- " ? "  " : prefix;
            string raw = prefix + "[가][r]\n" + cont.TrimEnd() + "\n" + cont + "[r]: /q\n\n본문";
            var e = new Editor(Markdown.ReadFile(raw));
            Eq(e.Doc.Text, "가\n[r]: /q\n본문", "인용과 목록의 정의도 선택 가능");
            e.Move(1);
            e.Delete(false);
            e.Move(e.Doc.Start(2));
            e.Delete(true);
            Eq((Markdown.Write(e.Doc), e.CanUndo), (raw, false), "정의 앞뒤를 지워도 문단과 합치지 않음");
            e.Insert("새 ");
            string written = Markdown.Write(e.Doc);
            Eq(written, raw.Replace("본문", "새 본문"), "정의 앞의 빈 줄 및 구조 유지");
            Eq(Markdown.Read(written).Blocks[0].Content.Styles[0].Link, "/q", "다시 연 인용의 링크");
            e.Select(1, e.Doc.Start(2));
            Eq(e.CopySelection().PlainText, "[r]: /q", "정의만 선택하면 앞뒤 빈 줄은 복사하지 않음");
            e.Insert("나");
            Eq(e.Doc.Text, "[가][r]나새 본문", "정의 선택 교체 시 사용처의 링크 범위를 늘리지 않음");
            e.Undo();
            e.Delete(true);
            Eq(e.Doc.Text, "[가][r]새 본문", "명시적으로 선택한 정의가 사라지면 참조 표기 복원");
            Eq(Markdown.Read(Markdown.Write(e.Doc)).Text, e.Doc.Text, "병합 후 참조 원문 유지");
            e.Undo();
            Eq(Markdown.Write(e.Doc), written, "정의와 링크를 함께 실행 취소");
        }
        var quote = new Editor(Markdown.ReadFile("> [가][r]\n>\n> [r]: /q\n\n본문"));
        quote.Select(1, quote.Doc.Start(2));
        quote.Compose("한", 1, 1);
        quote.FinishComposition();
        Eq(quote.Doc.Text, "[가][r]한본문", "한글 조합으로 정의를 교체해도 마지막에 사용처 갱신");
        quote.Undo();
        quote.Select(0, quote.Doc.Start(2) - 1);
        quote.ToggleQuote();
        Eq(Markdown.Write(quote.Doc), "[가][r]\n\n[r]: /q\n\n본문", "인용을 해제하면 정의도 같은 단계로 이동");
        quote.Undo();
        quote.Move(0);
        quote.Delete(true);
        Eq(Markdown.Write(quote.Doc), "[가][r]\n\n[r]: /q\n\n본문", "Backspace로 인용 해제 시 빈 인용 방지");
        var list = new Editor(Markdown.ReadFile("- [r]: /q\n  - [가][r]\n- 끝"));
        list.Delete(true);
        Eq(Markdown.Read(Markdown.Write(list.Doc)).Text, list.Doc.Text, "정의 항목 해제 후 빈 글머리가 남지 않음");
    }

    private static void Paste()
    {
        const string def = "[r]: /uri";
        foreach (string raw in new[] { "앞 뒤", "> 앞 뒤", "- 앞 뒤", "# 앞 뒤", "- [ ] 앞 뒤" })
        {
            var e = new Editor(Markdown.ReadFile(raw));
            e.Move(1);
            e.Paste(def);
            Eq(e.Doc.Text, "앞\n" + def + "\n 뒤", "문장 사이에 정의 블록 삽입 " + raw);
            var saved = Markdown.Read(Markdown.Write(e.Doc));
            Eq(saved.Text, e.Doc.Text, "정의 붙여넣기 전후 글자 보존 " + raw);
            Eq(saved.Blocks[1].Leaf, Kind.Definition, "저장 후에도 유효한 정의 " + raw);
            e.Undo();
            Eq((Markdown.Write(e.Doc), e.CanUndo), (raw, false), "붙여넣기를 한 번에 취소");
        }

        var selected = new Editor(Markdown.ReadFile("앞 교체 뒤"));
        selected.Select(2, 4);
        selected.Paste(def);
        Eq(selected.Doc.Text, "앞 \n" + def + "\n 뒤", "선택 교체 시 정의 보존");
        var cell = new Editor(Markdown.ReadFile("| 열 |\n| --- |\n| 앞 뒤 |"));
        cell.Move(cell.Doc.Start(1) + 1);
        cell.Paste(def);
        Eq(Markdown.Read(Markdown.Write(cell.Doc)).Blocks[1].Text, "앞[r]: /uri 뒤", "표 셀에는 글자로 삽입");
        foreach (string fragment in new[] { def + "\n\n본문", "본문\n\n" + def,
            "[링크][r]\n\n[r]: /uri\n[s]: /keep", def + "\n[r]: /ignored" })
        {
            var e = new Editor(Markdown.ReadFile("앞뒤"));
            e.Move(1);
            e.Paste(fragment);
            string saved = Markdown.Write(e.Doc);
            Eq(saved.Contains(fragment), true, "사용·미사용·중복 정의와 참조 표기 유지 " + fragment);
            Eq(Markdown.Read(saved).Text, e.Doc.Text, "붙여넣기 재열기 " + fragment);
        }

        var cut = new Editor(Markdown.ReadFile("[r]: a\n[r]: b"));
        cut.Select(0, cut.Doc.Start(1) + 1);
        var fragmentWithBracket = cut.CopySelection();
        cut.Delete(true);
        cut.Paste(fragmentWithBracket);
        Eq(cut.Doc.Text, "[r]: a\n[r]: b", "잘라낸 정의 일부를 다시 붙여넣으면 중복 정의 원문 유지");
        Eq(cut.Doc.Blocks.All(b => b.Leaf == Kind.Definition), true, "조각으로 합친 정의도 정의 블록으로 인식");

        cut.Select(1, cut.Doc.Text.Length - 1);
        var partial = cut.CopySelection();
        cut.Delete(true);
        cut.Paste(partial);
        Eq(Markdown.Read(Markdown.Write(cut.Doc)).Text, cut.Doc.Text, "불완전한 정의 조각을 단축 링크로 오인하지 않음");

        var separate = new Editor(Markdown.Read(""));
        separate.Paste("[가][r] ![나][r]");
        separate.Enter();
        separate.Paste(def);
        Eq(separate.Doc.Blocks[0].Content.Styles[0].Link, "/uri", "사용처부터 따로 붙인 링크 연결");
        Eq(separate.Doc.Blocks[0].Content.Images().Single().Image.Target, "/uri", "사용처부터 따로 붙인 이미지 연결");
        var existing = new Editor(Markdown.ReadFile("[r]: /uri\n\n끝"));
        existing.Move(existing.Doc.Text.Length);
        existing.Paste("[가][r]");
        Eq(existing.Doc.Blocks[1].Content.Styles[1].Link, "/uri", "기존 정의에 사용처만 붙여넣기");

        var copied = new Editor(Markdown.ReadFile("[링크][r] ![그림][s]\n\n[r]: /uri\n[s]: /img"));
        copied.Select(0, copied.Doc.Text.Length);
        var into = new Editor(Markdown.ReadFile("[기존][r]\n\n[r]: /old\n\n끝"));
        into.Move(into.Doc.Text.Length);
        into.Paste(copied.CopySelection());
        Eq(into.Doc.Blocks[2].Content.Styles[1].Link, "/old", "함께 복사한 정의가 중복되면 문서의 첫 정의 우선");
        Eq(into.Doc.Blocks[2].Content.Images().Single().Image.Target, "/img", "함께 복사한 그림 정의");
        Eq(Markdown.Write(into.Doc).Contains("[링크][r] ![그림][s]"), true, "정의를 포함한 내부 복사는 참조형 유지");
    }

    private static void EditDefinition()
    {
        const string source = "[가][r] ![그림][r]\n\n[r]: /old\n[r]: /next\n\n뒤";
        var e = new Editor(Markdown.ReadFile(source));
        void Targets(string expected)
        {
            Eq(e.Doc.Blocks[0].Content.Styles[0].Link, expected, "공유 링크 갱신");
            Eq(e.Doc.Blocks[0].Content.Images().Single().Image.Target, expected, "공유 그림 갱신");
        }
        e.Select(e.Doc.Start(1) + 5, e.Doc.Start(2) - 1);
        e.Insert("/new", false);
        Targets("/old");
        e.Move(e.Doc.Text.Length);
        Targets("/new");
        Eq(Markdown.Write(e.Doc), source.Replace("/old", "/new"), "다른 블록에서 편집을 확정");
        e.Undo();
        Targets("/old");
        e.Redo();
        Targets("/new");
        e.Select(e.Doc.Start(1), e.Doc.Start(2) - 1);
        e.Delete(true);
        Targets("/next");
        e.Select(e.Doc.Start(1), e.Doc.Start(2) - 1);
        e.Delete(true);
        Eq(e.Doc.Text, "[가][r] ![그림][r]\n뒤", "마지막 정의 삭제 시 링크와 이미지 표기 복원");
        Eq(e.Caret, e.Doc.Start(1), "앞쪽 참조의 길이가 달라져도 캐럿 유지");
        e.Paste("[r]: /again");
        Targets("/again");

        var invalid = new Editor(Markdown.ReadFile("[r]: a\n[r]: b\n\n[가][r]"));
        invalid.Move(invalid.Current.Length);
        invalid.Delete(true);
        invalid.Move(invalid.Doc.Text.Length);
        Eq(invalid.Doc.Blocks[0].Text, "[r]: ", "미완성 정의를 단축 링크로 변환하지 않음");
        Eq(invalid.Current.Content.Styles[0].Link, "b", "미완성 정의를 건너뛰고 다음 주소 사용");
        Eq(Markdown.Read(Markdown.Write(invalid.Doc)).Text, invalid.Doc.Text, "미완성 정의가 저장 후에도 평문으로 유지");

        var typed = new Editor(Markdown.ReadFile("[안내][문서]\n\n끝"));
        typed.Move(typed.Doc.Text.Length);
        typed.Enter();
        foreach (char c in "[문서]: /경로") typed.Insert(c.ToString());
        typed.Enter();
        Eq(typed.Doc.Blocks[0].Content.Styles[0].Link, "/경로", "직접 입력한 한글 정의로 기존 문구 연결");
        var table = new Editor(Markdown.ReadFile("| [가][r] | ![그림][r] |\n| --- | --- |\n\n[r]: /old"));
        table.ReplaceMatches(new SearchResults(table.Doc, "/old"), "/new");
        Eq(table.Doc.Blocks[0].Content.Styles[0].Link, "/new", "정의 찾기 바꾸기 후 표 링크 갱신");
        Eq(table.Doc.Blocks[1].Content.OnlyImage?.Target, "/new", "정의 찾기 바꾸기 후 표 그림 갱신");
    }

    private static void LegacyRecovery()
    {
        // 이전 편집기에서 저장한 복구본은 본문 블록과 별도로 정의 위치를 기록했다.
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            RecoveryFormat.Write(zip, Markdown.Read("> [가][r]\n>\n"));
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, true))
        {
            var entry = zip.GetEntry("document.json")!;
            JsonNode json;
            using (var input = entry.Open()) json = JsonNode.Parse(input)!;
            json["Definitions"] = new JsonArray(new JsonObject { ["Before"] = 1, ["Raw"] = "> [r]: /uri" });
            entry.Delete();
            using var output = new StreamWriter(zip.CreateEntry("document.json").Open());
            output.Write(json.ToJsonString());
        }
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        var document = RecoveryFormat.Read(archive, 3);
        Eq(document.Text, "가\n[r]: /uri", "기존 복구본의 참조 정의를 본문에 표시");
        Eq(document.Blocks[0].Content.Styles[0].Link, "/uri", "기존 복구본의 링크 재연결");
        Eq(Markdown.Write(document), "> [가][r]\n>\n> [r]: /uri", "기존 복구본의 인용 경계 유지");
    }
}
