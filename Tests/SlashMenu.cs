using Oonmo;
using static Checks;

internal static class SlashMenuTests
{
    internal static void Window()
    {
        var w = new MainWindow(new RemoteImageSource());
        var model = w.Model;
        var files = new TestDialogs();
        model.Dialogs = files;
        w.Show();
        Editor Open(string text = "")
        {
            files.NextOpen = new MemoryFile("회의록.md", text);
            model.LoadFixture();
            w.Surface.Focus();
            PumpUi();
            return model.Editor;
        }
        void Key(PhysicalKey key)
        {
            w.KeyDown(key);
            w.KeyUp(key);
        }
        bool Visible() => w.Visible("SlashMenu");

        var editor = Open("**회의록**");
        var before = editor.Doc;
        w.TextInput("/");
        Eq((Visible(), w.Surface.IsFocused), (true, true), "메뉴가 열려도 본문에서 계속 입력");
        Eq(w.Get("SlashH2").TextContent.Contains("##"), true, "메뉴에 마크다운 단축키 표시");
        w.Ime.Compose("ㅈ", 1);
        w.Ime.Compose("제", 1);
        Key(PhysicalKey.Enter);
        Eq((Visible(), editor.Current.Kind), (true, Kind.Body), "한글 조합 중 Enter로 블록 선택 방지");
        w.Ime.CommitComposition("제");
        w.Ime.Compose("모", 1);
        Eq(Visible(), true, "조합 중인 ‘제모’에 검색 결과가 없어도 메뉴 유지");
        w.Ime.Compose("목", 1);
        w.Ime.CommitComposition("목");
        Eq((w.Visible("SlashH6"), w.Visible("SlashTable")), (true, false), "한글 검색으로 제목만 표시");
        Key(PhysicalKey.ArrowDown);
        Key(PhysicalKey.Enter);
        Eq(Markdown.Write(editor.Doc), "## **회의록**", "검색어 뒤 기존 글자와 서식을 보존하며 제목 변환");
        Eq((Visible(), editor.Caret), (false, 0), "변환한 문단 맨 앞에 캐럿 유지");
        model.Undo();
        Eq((editor.Doc, editor.CanUndo, model.Dirty), (before, false, false), "한 번에 슬래시 입력 전으로 복원");
        model.Redo();
        Eq((editor.Current.Kind, Visible()), (Kind.H2, false), "다시 실행해도 메뉴는 열리지 않음");

        foreach (var (query, kind) in new[]
        {
            ("H2", Kind.H2), ("heading6", Kind.H6), ("글머리", Kind.Bullet), ("번호", Kind.Number),
            ("todo", Kind.Task), ("인용", Kind.Quote), ("code", Kind.Code),
            ("#", Kind.H1), ("##", Kind.H2), ("######", Kind.H6), ("-", Kind.Bullet), ("1.", Kind.Number),
            ("[]", Kind.Task), ("[ ]", Kind.Task), (">", Kind.Quote), ("```", Kind.Code)
        })
        {
            editor = Open("내용");
            foreach (char c in "/" + query) w.TextInput(c.ToString());
            Key(PhysicalKey.Enter);
            Eq((editor.Current.Kind, editor.Current.Text), (kind, "내용"), query + " 선택 후 기존 내용 유지");
        }

        editor = Open("아래");
        w.TextInput("/");
        w.TextInput("-");
        Eq((w.Get("SlashBullet").HasClass("linked"), w.Visible("SlashRule")), (true, true), "글머리 목록과 구분선을 함께 표시");
        w.TextInput("-");
        w.TextInput("-");
        Eq((w.Visible("SlashBullet"), w.Get("SlashRule").HasClass("linked")), (false, true), "하이픈 세 개로 구분선만 검색");
        Key(PhysicalKey.Enter);
        Eq((editor.Doc.Blocks[0].Kind, editor.Doc.Blocks[1].Text), (Kind.Rule, "아래"), "단축 문법으로 구분선 삽입");
        model.Undo();
        Eq((editor.Doc.Text, editor.CanUndo), ("아래", false), "기호 검색과 삽입을 한 번에 취소");

        editor = Open();
        w.TextInput("/");
        w.TextInput("$");
        Eq((w.Get("SlashMenu").FirstChild!.Id, w.Get("SlashInlineMath").HasClass("linked"), w.Visible("SlashDisplayMath")),
            ("SlashInlineMath", true, true), "달러 하나는 정확히 일치하는 인라인 수식을 먼저 표시하고 선택");
        w.TextInput("$");
        Eq((w.Visible("SlashInlineMath"), w.Get("SlashDisplayMath").HasClass("linked")), (false, true), "달러 두 개는 독립 수식만 표시");
        Key(PhysicalKey.Escape);
        Eq(editor.Doc.Text, "/$$", "기호 검색을 취소하면 입력한 글자 유지");

        editor = Open();
        w.TextInput("/.");
        Eq((Visible(), editor.Doc.Text), (false, "/."), "번호 목록의 마침표만으로는 검색하지 않음");

        const string siblings = "  - 가\n  - 나\n  - 다";
        editor = Open(siblings);
        w.TextInput("/체크리스트");
        Key(PhysicalKey.Enter);
        Eq(Markdown.Write(editor.Doc), "  - [ ] 가\n  - 나\n  - 다", "슬래시로 첫 항목을 바꿔도 뒤 형제 유지");
        model.Undo();
        Eq((Markdown.Write(editor.Doc), model.Dirty), (siblings, false), "검색어와 체크리스트 변환을 함께 취소");
        editor.Move(editor.Doc.Start(1));
        w.Click("TaskButton");
        Eq(Markdown.Write(editor.Doc), "  - 가\n  - [ ] 나\n  - 다", "툴바로 중간 항목을 바꿔도 뒤 형제 유지");

        editor = Open("999999999. 가\n1. 나\n1. 다");
        editor.Move(editor.Doc.Start(1));
        before = editor.Doc;
        w.TextInput("/todo");
        Key(PhysicalKey.Enter);
        Eq(Markdown.Write(editor.Doc), "999999999. 가\n- [ ] 나\n1. 다", "슬래시로 10자리 항목을 바꾸면 뒤 목록은 1부터 시작");
        model.Undo();
        Eq((editor.Doc, editor.CanUndo), (before, false), "슬래시 입력과 목록 분리를 한 번에 취소");

        editor = Open("아래");
        w.TextInput("/구분선");
        w.Click("SlashRule");
        Eq((editor.Doc.Blocks[0].Kind, editor.Doc.Blocks[1].Text), (Kind.Rule, "아래"), "마우스로 기존 문단 앞에 구분선 삽입");
        model.Undo();
        Eq(editor.Doc.Text, "아래", "구분선 삽입 취소");

        editor = Open();
        w.TextInput("/");
        w.Ime.Compose("표", 1);
        Eq((w.Visible("SlashTable"), w.Visible("SlashMermaid")), (true, false), "조합 중인 표 검색");
        w.Click("SlashTable");
        w.Click("Size9");
        Eq(TableRange.At(editor.Doc, 0), new TableRange(0, 4, 2), "기존 표 크기 선택으로 2행 2열 삽입");
        model.Undo();
        Eq((editor.Doc.Text, editor.CanUndo), ("", false), "크기 선택을 포함한 표 삽입을 한 번에 취소");

        editor = Open("**기존 본문**");
        w.TextInput("/");
        w.Ime.Compose("접", 1);
        w.Ime.CommitComposition("접기");
        Eq(w.Visible("SlashDetails"), true, "한글로 접기 블록 검색");
        Key(PhysicalKey.Enter);
        Eq((editor.Current.Kind, editor.Caret, editor.Doc.Blocks[1].Text), (Kind.Summary, 0, "기존 본문"),
            "빈 접기 제목을 만들고 기존 문단과 서식을 안에 배치");
        model.Undo();
        Eq((editor.CanUndo, model.Dirty, Markdown.Write(editor.Doc)), (false, false, "**기존 본문**"), "접기 명령을 한 번에 취소");
        model.Redo();
        w.Ime.Compose("ㅎ", 1);
        w.Ime.CommitComposition("한");
        w.TextInput("1");
        Key(PhysicalKey.Enter);
        Eq((editor.Row, Markdown.Write(editor.Doc)), (1, "<details>\n<summary>한1</summary>\n\n**기존 본문**\n\n</details>"),
            "접기 제목에 한글과 숫자를 입력하고 본문으로 이동");

        editor = Open(Details.Example);
        void Press(Point local)
        {
            var point = ToWindow(w.Surface, local);
            w.MouseMove(point);
            w.MouseDown(point);
            w.MouseUp(point);
        }
        var title = w.Surface.GetBlockBounds(0);
        var firstBody = w.Surface.GetBlockBounds(1);
        bool OptionVisible()
        {
            using var frame = w.Capture();
            var p = ToWindow(w.Surface, new Point(title.Right - 145, title.Center.Y));
            float scale = (float)w.Native.RenderScale;
            for (int x = 0; x < 30; x++)
                if (frame.GetPixel((int)((p.X + x) * scale), (int)(p.Y * scale)).R < 0.8f) return true;
            return false;
        }
        editor.Move(editor.Doc.Start(1));
        w.MouseMove(ToWindow(w.Surface, firstBody.Center));
        Eq(OptionVisible(), false, "본문을 편집할 때는 기본 펼침 설정 숨김");
        w.MouseMove(ToWindow(w.Surface, new Point(title.Left - 10, title.Center.Y)));
        Eq(OptionVisible(), true, "펼침 표시 위에 마우스를 올리면 설정 표시");
        w.MouseMove(ToWindow(w.Surface, firstBody.Center));
        Eq(OptionVisible(), false, "제목에서 마우스가 벗어나면 설정 숨김");
        editor.Move(0);
        Eq(OptionVisible(), true, "마우스가 본문에 있어도 제목에 캐럿이 있으면 설정 표시");
        editor.Move(editor.Doc.Start(1));
        Eq((OptionVisible(), model.Dirty, w.Surface.GetBlockBounds(1)), (false, false, firstBody),
            "설정을 표시하거나 숨겨도 문서와 본문 위치 유지");
        var hidden = ToWindow(w.Surface, new Point(title.Right - 65, title.Center.Y));
        w.MouseDown(hidden);
        w.MouseUp(hidden);
        Eq((editor.Row, model.Dirty, Markdown.Write(editor.Doc)), (0, false, Details.Example),
            "마우스 이동 없이 숨은 설정 위치를 누르면 제목에 캐럿만 이동");
        editor.Move(editor.Doc.Start(1));
        Press(new Point(title.Right - 65, title.Center.Y));
        Eq((model.Dirty, editor.Doc.Blocks[0].Details?.Open, w.Surface.GetBlockBounds(1)), (true, (bool?)true, firstBody),
            "제목 옆 기본 펼침 설정은 파일만 변경하고 화면의 본문 배치를 유지");
        Eq(Markdown.Write(editor.Doc), Details.Example.Replace("<details>", "<details open>"), "기본 펼침 속성만 변경");
        model.Undo();
        Eq(model.Dirty, false, "기본 펼침 변경 취소");
        Press(new Point(title.X + 120, title.Center.Y));
        Eq(editor.Row, 0, "제목 클릭으로 캐럿 이동");
        w.TextInput("!");
        Eq(Markdown.Read(Markdown.Write(editor.Doc)).Blocks[0].Text.Contains('!'), true, "클릭한 제목에 직접 입력");
        var originalSize = w.Native.ClientSize;
        w.Native.SetClientSize(new(640, 480));
        editor = Open(Details.Example.Replace("자주 묻는 질문", string.Concat(Enumerable.Repeat("긴 접기 제목 ", 12))));
        title = w.Surface.GetBlockBounds(0);
        Eq(title.Height > 60, true, "좁은 창에서 긴 제목을 여러 줄로 배치");
        var label = w.Surface.GetTextBounds(0, 1);
        editor.Move(editor.Doc.Start(1));
        w.MouseMove(ToWindow(w.Surface, w.Surface.GetBlockBounds(1).Center));
        var beforeHover = w.Surface.GetBlockBounds(0);
        w.MouseMove(ToWindow(w.Surface, title.Center));
        Eq(w.Surface.GetBlockBounds(0), beforeHover, "기본 펼침 설정을 표시해도 긴 제목의 줄바꿈 유지");
        Press(new Point(title.Right - 65, label.Center.Y));
        Eq(editor.Doc.Blocks[0].Details?.Open, (bool?)true, "자동 줄바꿈 뒤에도 설정은 제목 첫 줄에 유지");
        w.Native.SetClientSize(originalSize);

        editor = Open("문단");
        w.TextInput("/heading");
        Key(PhysicalKey.ArrowDown);
        Key(PhysicalKey.Enter);
        w.Ime.Compose("한", 1);
        w.Ime.CommitComposition("한");
        w.TextInput("1");
        Eq((editor.Current.Kind, editor.Doc.Text), (Kind.H2, "한1문단"), "선택 직후 본문에 한글과 숫자 입력");

        editor = Open();
        w.TextInput("/h");
        Key(PhysicalKey.Escape);
        w.TextInput("ome");
        Eq((Visible(), editor.Doc.Text), (false, "/home"), "Esc 후 경로 입력");
        editor = Open();
        w.TextInput("/");
        w.TextInput("u");
        w.TextInput("sr");
        w.TextInput("/");
        w.TextInput("local");
        Eq((Visible(), editor.Doc.Text), (false, "/usr/local"), "검색 결과가 사라지면 평문 입력 유지");
        editor = Open();
        w.TextInput("/");
        Key(PhysicalKey.Backspace);
        Eq((Visible(), editor.Doc.Text), (false, ""), "슬래시 삭제 시 닫기");
        editor.Paste("/h2");
        Eq(Visible(), false, "붙여넣기로 열리지 않음");
        foreach (var (text, at) in new[]
        {
            ("본문", 1), ("앞  \n뒤", 2), ("```\ncode\n```", 0), ("| a |\n|---|", 0)
        })
        {
            editor = Open(text);
            editor.Move(at);
            w.TextInput("/");
            Eq((Visible(), editor.Doc.Text[at]), (false, '/'), "문단 중간·강제 개행·코드·표에서는 일반 문자");
        }
        editor = Open();
        model.SetSourceMode(true);
        PumpUi();
        w.TextInput("/");
        Eq((Visible(), editor.Doc.Text), (false, "/"), "소스 모드에서 일반 문자");

        w.Native.SetClientSize(new(640, 380));
        editor = Open();
        w.TextInput("/");
        Key(PhysicalKey.ArrowUp);
        var box = w.Get("SlashMenu").GetBoundingClientRect();
        var last = w.Get("SlashMermaid");
        Eq(last.HasClass("linked") && box.Contains(Center(last)) && box.Bottom <= 380, true,
            "좁은 창에서 마지막 항목으로 이동하면 선택 항목이 보임");
        w.Click("BoldButton");
        Eq((Visible(), editor.Doc.Text), (false, "/"), "메뉴 바깥 클릭은 글자를 남기고 닫음");

        editor = Open(string.Join("\n\n", Enumerable.Repeat("문단", 50)));
        editor.Move(editor.Doc.Start(48));
        w.TextInput("/");
        Eq(w.Get("SlashMenu").GetBoundingClientRect().Bottom < w.Surface.GetCaretRect().Top + w.Surface.Bounds.Top,
            true, "문서 아래쪽에서는 캐럿 위로 메뉴 열기");
        w.Wheel(new Point(495, 238), -700);
        Eq(Visible(), false, "입력 위치가 화면을 벗어나면 방향키를 편집기로 돌려줌");
        Key(PhysicalKey.ArrowDown);
        Eq(editor.Row, 49, "닫힌 메뉴가 다음 문단 이동을 막지 않음");
        model.Blank();
        w.Close();
    }
}
