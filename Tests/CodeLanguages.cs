using Oonmo;
using static Checks;

internal static class CodeLanguages
{
    internal static void Model()
    {
        foreach (var (alias, expected) in new[] { ("cs", "C#"), ("py", "Python"), ("js", "JavaScript"),
            ("C", "C"), ("C++", "C++"), ("ts", "TypeScript"), ("yml", "YAML"), ("sh", "Bash") })
            Eq(CodeLanguage.Search(alias, CodeLanguage.Plain).First().Name, expected, "별칭으로 언어 검색 " + alias);

        const string raw = "앞\r\n\r\n> ~~~Py  title=test.py\r\n> print(1)\r\n> ~~~\r\n\r\n뒤";
        var e = new Editor(Markdown.ReadFile(raw));
        int start = e.Doc.Start(1);
        e.Select(start + 5, start);
        e.SetCodeLanguage("javascript");
        Eq((e.Current.Language, e.SelectedText, e.Anchor, e.Caret), ("javascript  title=test.py", "print", start + 5, start),
            "언어만 교체하고 추가 정보와 역방향 선택을 유지");
        var read = Markdown.ReadFile(Markdown.Write(e.Doc)).Blocks[1];
        Eq((read.Language, read.Text, read.Quoted), ("javascript  title=test.py", "print(1)", true), "인용 안의 코드와 언어 재열기");
        e.Undo();
        Eq(Markdown.Write(e.Doc), raw, "한 번에 원래 펜스와 언어 복원");
        e.Redo();
        e.SetCodeLanguage("");
        Eq(Markdown.ReadFile(Markdown.Write(e.Doc)).Blocks[1].Language, "text  title=test.py", "추가 정보가 언어로 승격되지 않음");
        e.Select(0, start + 1);
        Eq(e.CanSetCodeLanguage, false, "문단을 가로지른 선택은 언어 변경 불가");

        foreach (string other in new[] { "글", "~~~mermaid\ngraph TD\n~~~", "~~~math\nx\n~~~" })
        {
            var editor = new Editor(Markdown.ReadFile(other));
            editor.SetCodeLanguage("python");
            Eq(editor.CanUndo, false, "일반 코드 블록에만 적용 " + other);
        }
    }

    internal static void Window(MainWindow window, Action<string> open)
    {
        void Key(PhysicalKey key) { window.KeyDown(key); window.KeyUp(key); }
        void Capture(string name)
        {
            if (Environment.GetEnvironmentVariable("OONMO_LANGUAGE_PREVIEW") is not { } prefix) return;
            using var frame = window.Capture();
            PngCodec.Save(frame, prefix + name + ".png");
        }
        const string sample = """
            # 태그로 글 찾기

            글에 달린 태그를 모아 두면 원하는 주제의 글을 빠르게 찾을 수 있습니다.

            ## 태그 추출

            ~~~py
            import re

            def find_tags(text):
                tags = re.findall(r"#(\w+)", text)
                return sorted(set(tags))

            note = "봄 산책 #제주 #여행 #제주"
            print(find_tags(note))
            ~~~

            ## 실행 결과

            중복된 태그를 한 번씩만 남기고 가나다순으로 정렬합니다.

            ~~~
            ['여행', '제주']
            ~~~
            """;
        open(sample);
        var editor = window.Surface.Editor;
        var original = window.Native.ClientSize;
        int code = editor.Doc.Start(3);
        editor.Move(editor.Doc.Start(1));
        Capture("body");
        foreach (float size in new[] { 640f, original.Width })
        {
            window.Resize(size);
            editor.Move(0);
            var before = Center(window.Get("LinkButton"));
            editor.Move(code);
            Eq(Math.Abs(Center(window.Get("LinkButton")).X - before.X) < 1, true, "언어 선택기의 양옆 도구 위치 유지");
            if (size == 640f) Capture("narrow");
        }
        Capture("code");
        window.Click("LanguageButton");
        Capture("menu");
        Eq(window.Input("LanguageSearch").IsFocused, true, "메뉴에서 바로 검색 가능");
        Key(PhysicalKey.Enter);
        Eq((window.Model.Dirty, editor.CanUndo, window.Surface.IsFocused), (false, false, true), "현재 언어 재선택 시 원문과 편집 상태 유지");
        window.Click("LanguageButton");
        window.Click("LanguageButton");
        Eq(window.Visible("Languages"), false, "언어 버튼을 다시 누르면 메뉴 닫기");
        window.Click("LanguageButton");
        window.TextInput("cs");
        Capture("search");
        Key(PhysicalKey.Enter);
        Eq((editor.Current.CodeLanguage, editor.Caret), ("csharp", code), "별칭으로 검색한 언어 적용");
        window.Model.Undo();
        Eq(Markdown.Write(editor.Doc), sample, "언어 변경 취소 시 원래 별칭 복원");
        window.Click("LanguageButton");
        window.TextInput("rust");
        Capture("custom");
        Key(PhysicalKey.Enter);
        Eq(editor.Current.Language, "rust", "강조를 지원하지 않는 언어 직접 입력");
        window.Click("LanguageButton");
        Key(PhysicalKey.ArrowUp);
        Key(PhysicalKey.Enter);
        Eq(editor.Current.Language, "", "일반 텍스트로 전환");
        window.Click("LanguageButton");
        Key(PhysicalKey.ArrowUp);
        Eq(window.Get("LanguageList").ScrollController!.OffsetY > 0, true, "키보드 선택을 따라 목록 스크롤");
        Key(PhysicalKey.Escape);
        Eq((editor.Current.Language, window.Surface.IsFocused), ("", true), "Esc로 변경 없이 코드에 복귀");
        window.Click("LanguageButton");
        window.TextInput("js");
        window.Click("LanguageOption0");
        Eq(editor.Current.Language, "javascript", "검색 결과 클릭으로 적용");
        window.Click("LanguageButton");
        window.TextInput("mermaid");
        Key(PhysicalKey.Enter);
        Eq((window.Visible("Languages"), editor.Current.Language), (true, "javascript"), "코드가 도표로 바뀌지 않음");
        Key(PhysicalKey.Escape);
        window.Click("LanguageButton");
        window.TextInput("py");
        window.Click("LanguageOption0");
        Eq(editor.Current.Language, "python", "마우스로 Python 적용");
        window.Native.SetClientSizeAndScale(new(640, 380), window.Native.RenderScale);
        PumpUi();
        window.Click("LanguageButton");
        Capture("small");
        var panel = window.Get("Languages").GetBoundingClientRect();
        Eq(panel.Right < 640 && panel.Bottom < 380, true, "최소 창 크기에서도 메뉴가 화면 안에 표시됨");
        Key(PhysicalKey.Escape);
        window.Native.SetClientSizeAndScale(original, window.Native.RenderScale);
        PumpUi();
    }
}
