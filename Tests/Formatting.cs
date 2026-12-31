using AwAUI.Text;
using Oonmo;
using static Checks;

static class Formatting
{
    private const string Url = "https://example.org";

    public static void Model()
    {
        foreach (var (source, marks) in new[]
        {
            ("**가나**", Mark.Bold), ("*가나*", Mark.Italic), ("~~가나~~", Mark.Strike), ("`가나`", Mark.Code)
        })
        {
            foreach (int at in new[] { 0, 1, 2 })
            {
                var editor = new Editor(Markdown.Read(source));
                editor.Move(at);
                var expected = at == 1 ? marks : Mark.Plain;
                Eq(editor.Style.Marks, expected, $"{source} 위치 {at}의 입력 서식");
                editor.Insert("한");
                Eq(editor.Current.Content.Styles[at].Marks, expected, $"{source} 위치 {at}에 입력");
            }

            var direct = Type("");
            direct.Toggle(marks);
            direct.Insert("가");
            direct.Insert(" ");
            direct.Compose("ㅎ", 1, 1);
            Eq(direct.Style.Marks, marks, "조합 중에도 직접 켠 서식 표시");
            direct.Compose("한", 1, 1);
            direct.FinishComposition();
            Eq(direct.Current.Content.Styles.All(s => s.Marks == marks), true, "공백과 조합을 지나도 서식 유지");
            direct.Move(0);
            direct.Move(direct.Current.Length);
            Eq(direct.Style.Marks, Mark.Plain, "다시 끝으로 이동하면 직접 켠 서식 해제");

            var shortcut = Type("");
            shortcut.Toggle(Mark.Strike);
            foreach (char ch in source) shortcut.Insert(ch.ToString());
            shortcut.Insert("끝");
            Eq(shortcut.Current.Text, "가나끝", "마크다운 단축 문법 제거");
            Eq(shortcut.Current.Content.Styles[0].Marks, marks | Mark.Strike, "기존 서식 위에 단축 문법 적용");
            Eq(shortcut.Current.Content.Styles[^1].Marks, Mark.Strike, "닫는 기호 뒤에 기존 서식만 유지");
        }

        var mixed = new Editor(Markdown.Read($"[**가<em>나</em>**]({Url})[다](https://example.net)"));
        mixed.Move(1);
        Eq(mixed.Style, new Ink(Mark.Bold, Url), "양쪽에 공통인 굵게와 링크만 상속");
        mixed.Move(2);
        Eq(mixed.Style, default, "다른 주소의 두 링크 사이는 평문");
        mixed.Toggle(Mark.Italic);
        mixed.Insert("사이");
        Eq(mixed.Current.Content.Styles[2], new Ink(Mark.Italic), "경계에서 서식을 켜도 링크 밖에 입력");

        var link = Type("");
        link.Toggle(Mark.Bold);
        link.SetLink(Url, "안내");
        link.Insert("끝");
        Eq(link.Current.Content.Styles[2], new Ink(Mark.Bold), "링크를 삽입해도 직접 켠 굵기만 유지");

        Breaks();
        Tasks();
        Decorations();
        MixedSelection();
    }

    private static void MixedSelection()
    {
        var editor = new Editor(Markdown.ReadFile($"[**가**]({Url})![그림](a.png)\n\n*나*"));
        editor.Select(editor.Doc.Text.Length, 0);
        editor.Toggle(Mark.Bold);
        var blocks = editor.Doc.Blocks;
        Eq(blocks[0].Content.Styles[0].Link, Url, "혼합 선택에서 기존 링크 유지");
        Eq(blocks[0].Content.Styles[1].Marks, Mark.Plain, "이미지는 글자 서식에서 제외");
        Eq(blocks[1].Content.Styles[0].Marks, Mark.Bold | Mark.Italic, "뒤 문단의 기울임 위에 굵게 추가");
        editor.Toggle(Mark.Bold);
        Eq(editor.Doc.Blocks[0].Content.Styles[0].Marks, Mark.Plain, "이미지가 있어도 공통 굵게 해제");
        Eq(editor.Doc.Blocks[1].Content.Styles[0].Marks, Mark.Italic, "굵게 해제 후 기울임 유지");

        var replace = new Editor(Markdown.ReadFile("**가**나"));
        replace.Select(0, 1);
        Eq(replace.IsMarkActive(Mark.Bold), true, "선택 바깥의 평문은 굵기 판정에서 제외");
        replace.Select(0, 2);
        Eq(replace.IsMarkActive(Mark.Bold), false, "평문까지 선택을 넓히면 굵게 표시 해제");
        replace.Insert("새");
        Eq(Markdown.Write(replace.Doc), "**새**", "선택을 덮어쓰면 기존처럼 첫 글자의 서식으로 입력");
    }

    private static void Breaks()
    {
        const Mark emphasis = Mark.Bold | Mark.Italic | Mark.Strike | Mark.Underline | Mark.Highlight;
        var full = new Ink(emphasis | Mark.Code, Url);
        foreach (bool shift in new[] { false, true })
        {
            var doc = new Document([new Block(Kind.Body, Rich.Plain("가나다라", full), "")], "\n");
            var editor = new Editor(doc);
            editor.Move(2);
            editor.Enter(lineBreak: shift);
            var expected = new Ink(shift ? emphasis : Mark.Plain);
            Eq(editor.Style, expected, "줄바꿈 직후의 입력 서식");
            editor.Undo();
            Eq((editor.Doc, editor.Caret, editor.Style), (doc, 2, full), "줄바꿈 취소로 원래 경계 복원");
            editor.Redo();
            editor.Insert("한");
            var read = Markdown.Read(Markdown.Write(editor.Doc));
            Eq(read.Text, "가나\n한다라", "줄바꿈 이후 저장하고 다시 열기");
            Eq(read.Blocks.Count, shift ? 1 : 2, "문단 구분 유지");
            Eq(read.Blocks[0].Content.Styles[1], full, "앞쪽 기존 서식 유지");
            Eq(read.Blocks[^1].Content.Styles[^3], expected, "줄바꿈 직후 표시한 서식으로 새 글자 저장");
            Eq(read.Blocks[^1].Content.Styles[^2], full, "뒤쪽 기존 서식 유지");
        }

        foreach (var (source, kind, next) in new[]
        {
            ("# 제목", Kind.H1, Kind.Body), ("- 항목", Kind.Bullet, Kind.Bullet),
            ("5. 번호", Kind.Number, Kind.Number), ("- [x] 완료", Kind.Task, Kind.Task),
            ("> 인용", Kind.Quote, Kind.Quote), ("```cs\n코드\n```", Kind.Code, Kind.Code)
        })
        {
            foreach (bool shift in new[] { false, true })
            {
                var editor = new Editor(Markdown.Read(source));
                editor.Move(editor.Current.Length);
                editor.Toggle(Mark.Bold);
                editor.Toggle(Mark.Code);
                editor.Enter(lineBreak: shift);
                editor.Insert("한");
                var read = Markdown.Read(Markdown.Write(editor.Doc));
                var last = read.Blocks[^1];
                Eq(read.Blocks.Count, shift || kind == Kind.Code ? 1 : 2, $"{kind}의 문단 수");
                Eq(last.Kind, shift ? kind : next, $"{kind} 다음 줄의 블록 종류");
                Eq(last.Done, shift && kind == Kind.Task, "새 체크 항목만 체크 해제");
                Eq(last.Content.Styles[^1].Marks, shift && kind != Kind.Code ? Mark.Bold : Mark.Plain,
                    $"{kind} 줄바꿈 후 직접 켠 서식 처리");
            }
        }
        foreach (string prefix in new[] { "- ", "1. ", "[] ", "> " })
        {
            var empty = Type(prefix);
            empty.Toggle(Mark.Italic);
            empty.Enter();
            Eq((empty.Current.Kind, empty.Style), (Kind.Body, default(Ink)), "빈 항목과 인용에서 본문으로 복귀");
        }
        var quote = new Editor(Markdown.Read("> 인용"));
        quote.Enter();
        Eq(Markdown.Write(quote.Doc), "> &nbsp;\n>\n> 인용", "인용 시작에서 나눠도 한 인용 안에 두 문단 유지");
    }

    private static void Tasks()
    {
        const string task = "- [ ] 검토 ~~보류~~ [기록](https://example.org)";
        var checklist = new Editor(Markdown.Read(task));
        var normal = EditorSurface.StyleFor(checklist.Current, default);
        checklist.Check(0);
        var done = checklist.Current;
        var plain = EditorSurface.StyleFor(done, default);
        Eq(plain.Color, normal.Color, "완료해도 본문 색 유지");
        Eq(plain.Decoration, TextDecorationLine.None, "완료한 항목에 자동 취소선 없음");
        TextDecorationLine DecorationAt(string text) =>
            EditorSurface.StyleFor(done, done.Content.Styles[done.Text.IndexOf(text, StringComparison.Ordinal)]).Decoration;
        // 취소선만 있을 때는 위치를 고정하려고 밑줄 장식을 기준선 위로 올려 긋는다.
        Eq(DecorationAt("보류"), TextDecorationLine.Underline, "직접 지정한 취소선 유지");
        Eq(DecorationAt("기록"), TextDecorationLine.Underline, "완료 항목의 링크 밑줄 유지");
        Eq(Markdown.Write(checklist.Doc), task.Replace("[ ]", "[x]"), "체크 상태만 변경해 저장");
        checklist.Check(0);
        Eq(Markdown.Write(checklist.Doc), task, "체크 해제 후 원문 복원");
    }

    private static void Decorations()
    {
        // 공백과 한글은 다른 글꼴로 그려져도 밑줄·취소선이 같은 높이에 있어야 한다.
        TextStyle Style(string source, int at = 0)
        {
            var block = Markdown.Read(source).Blocks[0];
            return EditorSurface.StyleFor(block, block.Content.Styles[at]);
        }
        var link = Style($"[가 나]({Url})");
        Eq((link.Decoration, link.UnderlineOffset, link.DecorationThickness),
            (TextDecorationLine.Underline, 1.6f, 1f), "링크 밑줄 위치와 굵기 고정");
        Eq(Style("<ins>가 나</ins>").UnderlineOffset, link.UnderlineOffset, "ins 밑줄도 링크와 같은 높이");
        var strike = Style("~~가 나~~");
        Eq((strike.Decoration, Math.Abs(strike.UnderlineOffset + 3.98f) < 0.001f, strike.DecorationThickness),
            (TextDecorationLine.Underline, true, 1f), "취소선 위치와 굵기 고정");
        var both = Style($"~~[가 나]({Url})~~");
        Eq((both.Decoration, both.UnderlineOffset, both.DecorationThickness),
            (TextDecorationLine.Underline | TextDecorationLine.LineThrough, 1.6f, 1f),
            "밑줄과 취소선이 함께 있어도 밑줄 위치와 굵기 고정");
        // 인라인 코드와 첨자는 글자가 작아도 같은 줄의 밑줄 높이를 따른다.
        Eq(Style($"[가 `나` 다]({Url})", 2).UnderlineOffset, 1.6f, "링크 안 인라인 코드 밑줄 높이");
        Eq(Style($"[가 <sup>나</sup>]({Url})", 2).UnderlineOffset, 1.6f, "링크 안 위첨자 밑줄 높이");
        var heading = Style($"# [제목]({Url})");
        Eq((heading.UnderlineOffset, heading.DecorationThickness), (3.2f, 2f), "제목 밑줄은 글자 크기에 비례");
    }

    public static void Window(MainWindow window, Action<string> open,
        Action<PhysicalKey, KeyModifiers> key, KeyModifiers ctrl)
    {
        foreach (var (source, button, shortcut, extra, mark) in new[]
        {
            ("**가**나", "BoldButton", PhysicalKey.KeyB, KeyModifiers.None, Mark.Bold),
            ("가**나**", "BoldButton", PhysicalKey.KeyB, KeyModifiers.None, Mark.Bold),
            ("*가*나", "ItalicButton", PhysicalKey.KeyI, KeyModifiers.None, Mark.Italic),
            ("<ins>가</ins>나", "UnderlineButton", PhysicalKey.KeyU, KeyModifiers.None, Mark.Underline),
            ("~~가~~나", "StrikeButton", PhysicalKey.KeyX, KeyModifiers.Shift, Mark.Strike),
            ("<mark>가</mark>나", "HighlightButton", PhysicalKey.KeyH, KeyModifiers.Shift, Mark.Highlight),
            ("`가`나", "CodeButton", PhysicalKey.KeyE, KeyModifiers.None, Mark.Code)
        })
        {
            open(source);
            key(PhysicalKey.KeyA, ctrl);
            bool Active() => window.Get(button).HasClass("linked");
            Eq(Active(), false, $"혼합 선택에서 {mark} 버튼 꺼짐");
            key(shortcut, ctrl | extra);
            Eq(window.Surface.Editor.Current.Content.Styles.All(s => s.Has(mark)), true, $"단축키로 전체에 {mark} 적용");
            Eq(Active(), true, $"전체에 적용된 {mark} 버튼 켜짐");
            window.Click(button);
            Eq(Markdown.Write(window.Surface.Editor.Doc), "가나", $"도구 모음으로 전체의 {mark} 해제");
            key(PhysicalKey.KeyZ, ctrl);
            Eq(Active(), true, $"실행 취소로 {mark} 버튼 복원");
        }

        open("~~~\n코드\n~~~\n\n**본문**");
        key(PhysicalKey.KeyA, ctrl);
        Eq(window.Get("BoldButton").HasClass("linked"), true, "코드 블록을 빼고 본문의 굵기 표시");
        key(PhysicalKey.KeyB, ctrl);
        Eq(Markdown.Write(window.Surface.Editor.Doc), "~~~\n코드\n~~~\n\n본문", "코드 블록 뒤의 굵게 해제");

        UnderlineAndHighlight(window, open, key, ctrl);
        DecorationLines(window, open);
        open($"앞[**가나**]({Url})뒤");
        var editor = window.Surface.Editor;
        foreach (var (direction, inside) in new[]
        {
            (PhysicalKey.ArrowRight, false), (PhysicalKey.ArrowRight, true), (PhysicalKey.ArrowRight, false),
            (PhysicalKey.ArrowLeft, true), (PhysicalKey.ArrowLeft, false)
        })
        {
            key(direction, KeyModifiers.None);
            Eq(window.Get("BoldButton").HasClass("linked"), inside, "이동 방향에 무관하게 굵게 표시");
            Eq(window.Get("LinkButton").HasClass("linked"), false, "링크 편집은 서식 토글로 표시하지 않음");
            Eq(window.Get("LinkButton").AriaLabel!.StartsWith("링크 편집"), true, "링크 양 끝과 내부에서 주소 편집 안내");
        }
        key(PhysicalKey.KeyK, ctrl);
        Eq(window.Input("LinkAddress").Value, Url, "경계에서도 기존 링크 주소 편집 가능");
        key(PhysicalKey.Escape, KeyModifiers.None);
        var box = window.Surface.GetTextBounds(2, 1);
        var point = ToWindow(window.Surface, new Point(box.X + box.Width * 0.9f, box.Center.Y));
        window.MouseDown(point);
        window.MouseUp(point);
        Eq(editor.Caret, 3, "마지막 글자 오른쪽을 클릭해 링크 끝으로 이동");
        Eq(editor.Style, default, "마우스로 이동해도 링크 끝에서 평문으로 입력");
        key(PhysicalKey.ArrowLeft, KeyModifiers.None);
        key(PhysicalKey.KeyE, ctrl);
        key(PhysicalKey.Enter, KeyModifiers.Shift);
        Eq(window.Get("BoldButton").HasClass("linked"), true, "Shift+Enter 뒤 굵게 표시");
        Eq(window.Get("CodeButton").HasClass("linked"), false, "Shift+Enter 뒤 인라인 코드 종료");
        Eq(window.Get("LinkButton").HasClass("linked"), false, "Shift+Enter 뒤 링크 종료");
        window.TextInput("한");
        Eq(editor.Current.Content.Styles[3], new Ink(Mark.Bold), "표시와 같은 서식으로 입력");
        key(PhysicalKey.Enter, KeyModifiers.None);
        Eq(window.Get("BoldButton").HasClass("linked"), false, "Enter 뒤 굵게 해제");
        window.TextInput("글");
        Eq(editor.Current.Content.Styles[0], default, "Enter 뒤 남은 굵은 링크 앞에서 평문 입력");

        open("앞`aaa`, `bbb`을 사용합니다.");
        var surface = window.Surface;
        editor = surface.Editor;
        double Width(int i) => surface.GetTextBounds(i, 1).Width;
        double left = Width(1) - Width(2), right = Width(3) - Width(2);
        Eq(left is > 5 and < 6.5 && Math.Abs(left - right) < 0.1, true, "인라인 코드 양끝에 같은 너비의 여백");
        Eq(Math.Abs(Width(6) - Width(1)) < 0.1, true, "두 번째 코드에도 같은 여백");
        Eq(editor.Doc.Text, "앞aaa, bbb을 사용합니다.", "화면 여백은 원문에 미포함");
        foreach (var (at, delta) in new[] { (1, 2), (4, -2), (6, 2), (9, -2), (10, 1) })
        {
            var caret = surface.GetTextBounds(at);
            var hit = ToWindow(surface, new Point(caret.X + delta, caret.Center.Y));
            window.MouseDown(hit);
            window.MouseUp(hit);
            Eq(editor.Caret, at, $"인라인 코드 주변 클릭 위치 {at}");
        }
        editor.Select(1, 9);
        Eq(editor.SelectedText, "aaa, bbb", "코드와 쉼표 선택에 화면 여백을 넣지 않음");

        // 글자 배치와 별개로 그리는 배경이 실제로 해당 줄을 덮는지 검사한다.
        bool HasBackground(Bitmap frame, Rect bounds, Color color)
        {
            var start = ToWindow(surface, new Point(bounds.Left, bounds.Center.Y));
            double scale = window.Native.RenderScale;
            for (int x = (int)Math.Ceiling(start.X * scale); x < (start.X + bounds.Width) * scale; x++)
                if (frame.GetPixel(x, (int)(start.Y * scale)) == color) return true;
            return false;
        }
        bool HasCodeBackground(Bitmap frame, Rect bounds) => HasBackground(frame, bounds, Color.FromRgb(0xF0, 0xF1, 0xF2));

        open("앞<mark>" + new string('가', 180) + "</mark>뒤");
        key(PhysicalKey.End, KeyModifiers.None);
        int secondLine = surface.Editor.Caret;
        using (var frame = window.Capture())
        {
            var yellow = Color.FromRgb(0xFF, 0xF8, 0xC5);
            Eq(HasBackground(frame, surface.GetTextBounds(0, 1), yellow), false, "앞 글자에 하이라이트 없음");
            Eq(HasBackground(frame, surface.GetTextBounds(1, 5), yellow), true, "첫 줄 하이라이트");
            Eq(HasBackground(frame, surface.GetTextBounds(secondLine, 5), yellow), true, "자동 줄바꿈된 둘째 줄 하이라이트");
            Eq(HasBackground(frame, surface.GetTextBounds(181, 1), yellow), false, "뒤 글자에 하이라이트 없음");
        }

        open("첫 줄  \n파일명에 `.assets`를 붙인다.  \n다음 줄");
        using (var frame = window.Capture())
        {
            int at = surface.Editor.Doc.Text.IndexOf(".assets", StringComparison.Ordinal);
            var code = surface.GetTextBounds(at, 7);
            Eq(HasCodeBackground(frame, code), true, "둘째 줄에서 시작하는 인라인 코드 배경");
            Eq(HasCodeBackground(frame, code.Offset(0, code.Height)), false, "다음 줄에 배경이 남지 않음");
        }

        open("`" + new string('x', 180) + "`끝");
        key(PhysicalKey.End, KeyModifiers.None);
        int wrap = surface.Editor.Caret;
        Eq(wrap > 0 && wrap < 180, true, "긴 인라인 코드 자동 줄바꿈");
        Eq(surface.GetTextBounds(wrap, 1).Top > surface.GetCaretRect().Top, true, "첫 줄 끝과 다음 줄 시작 위치 공유");
        key(PhysicalKey.ArrowRight, KeyModifiers.None);
        key(PhysicalKey.Home, KeyModifiers.None);
        Eq(surface.Editor.Caret, wrap, "줄 시작으로 이동할 때 코드 여백을 제외");
        using (var frame = window.Capture())
            Eq(HasCodeBackground(frame, surface.GetTextBounds(wrap, 5)), true, "자동 줄바꿈된 코드의 둘째 줄 배경");

        open("내용 <kbd>Enter</kbd> 키를 누르세요.\n\n<kbd>Ctrl</kbd>+<kbd>S</kbd>로 저장합니다.");
        editor = surface.Editor;
        Eq(editor.Doc.Blocks[0].Text, "내용 Enter 키를 누르세요.", "키 표시에는 태그와 화면 여백을 포함하지 않음");
        using (var frame = window.Capture())
        {
            var bounds = surface.GetTextBounds(3, 5);
            Eq(HasCodeBackground(frame, bounds), false, "키 표시와 인라인 코드 배경 구별");
            var p = ToWindow(surface, new Point(bounds.Left + 3, bounds.Center.Y));
            double scale = window.Native.RenderScale;
            Eq(frame.GetPixel((int)(p.X * scale), (int)(p.Y * scale)), Color.FromRgb(0xF6, 0xF8, 0xFA), "키 안쪽 배경");
        }
        foreach (var (at, delta) in new[] { (3, 2), (8, -2) })
        {
            var caret = surface.GetTextBounds(at);
            var hit = ToWindow(surface, new Point(caret.X + delta, caret.Center.Y));
            window.MouseDown(hit);
            window.MouseUp(hit);
            Eq(editor.Caret, at, "키 표시 양쪽 여백을 클릭하면 해당 글자 경계로 이동");
        }
        editor.Select(3, 8);
        Eq(editor.SelectedText, "Enter", "키 이름만 선택");

        open("A 8 <sup>8</sup> <sub>8</sub> B");
        using (var frame = window.Capture())
        {
            // 같은 숫자를 그린 위치로 실제 렌더러가 기준선을 옮겼는지 확인한다.
            double scale = window.Native.RenderScale;
            var line = surface.GetTextBounds(2, 1);
            double Bottom(int at)
            {
                var bounds = surface.GetTextBounds(at, 1);
                var p = ToWindow(surface, new Point(bounds.Left, line.Center.Y));
                for (int y = (int)((p.Y + 14) * scale); y >= (p.Y - 14) * scale; y--)
                    for (int x = (int)Math.Ceiling(p.X * scale); x < (p.X + bounds.Width) * scale; x++)
                        if (frame.GetPixel(x, y).R < 0.5f) return y / scale;
                throw new Exception("첨자 위치를 확인할 숫자가 없습니다.");
            }
            double normal = Bottom(2), upper = Bottom(4), lower = Bottom(6);
            Eq(upper < normal && normal < lower, true, $"위첨자 {upper}, 본문 {normal}, 아래첨자 {lower}의 위치");
            Eq(Width(4) < Width(2) && Width(6) < Width(2), true, "첨자는 본문보다 작은 글자 사용");
        }
    }

    private static void UnderlineAndHighlight(MainWindow window, Action<string> open,
        Action<PhysicalKey, KeyModifiers> key, KeyModifiers ctrl)
    {
        open("앞가 나뒤");
        var surface = window.Surface;
        var editor = surface.Editor;
        editor.Select(1, 4);
        window.Click("UnderlineButton");
        window.Click("HighlightButton");
        Eq((editor.SelectedText, editor.Style.Marks), ("가 나", Mark.Underline | Mark.Highlight), "도구 모음에서 선택을 유지하며 두 서식 적용");
        Eq(window.Get("UnderlineButton").HasClass("linked") && window.Get("HighlightButton").HasClass("linked"),
            true, "밑줄과 하이라이트 활성 표시");
        var space = surface.GetTextBounds(2, 1);
        var p = ToWindow(surface, space.Center);
        float scale = (float)window.Native.RenderScale;
        Color Sample(Bitmap frame, float dy = 0) => frame.GetPixel((int)(p.X * scale), (int)((p.Y + dy) * scale));
        using (var frame = window.Capture())
            Eq(Sample(frame), Color.FromRgb(0xBC, 0xE6, 0xDA), "하이라이트 위에 선택 표시");
        key(PhysicalKey.KeyH, ctrl | KeyModifiers.Shift);
        Eq((window.Model.Search.IsOpen, editor.Style.Marks), (false, Mark.Underline), "Ctrl+Shift+H로 하이라이트만 해제");
        key(PhysicalKey.KeyU, ctrl);
        Eq(editor.Style.Marks, Mark.Plain, "Ctrl+U로 밑줄 해제");
        key(PhysicalKey.KeyZ, ctrl);
        key(PhysicalKey.KeyZ, ctrl);
        key(PhysicalKey.KeyX, ctrl | KeyModifiers.Shift);
        editor.Move(0);
        Eq(surface.GetTextBounds(2, 1), space, "밑줄과 하이라이트가 글자 배치에 영향을 주지 않음");
        using (var frame = window.Capture())
        {
            // 글자 획이 없는 공백에서 취소선과 밑줄을 따로 확인한다.
            bool Line(int top, int count) => Enumerable.Range(top, count).Any(y => Sample(frame, y).R < 0.75f);
            Eq((Line(-4, 9), Line(5, 7)), (true, true), "취소선과 밑줄 동시 표시");
            Eq(Sample(frame, -6), Color.FromRgb(0xFF, 0xF8, 0xC5), "실행 취소로 하이라이트 복원");
        }
        key(ReplaceKey, ReplaceModifiers);
        Eq(window.Model.Search.ShowReplace, true, "바꾸기 단축키는 계속 바꾸기 열기");
        key(PhysicalKey.Escape, KeyModifiers.None);
    }

    private static void DecorationLines(MainWindow window, Action<string> open)
    {
        // 한글과 공백이 다른 글꼴로 그려져도 밑줄이 한 줄로 이어지는지 픽셀로 확인한다.
        window.SetScale(2);
        try
        {
            open($"[가 나 다]({Url}) ~~라 마 바~~");
            var surface = window.Surface;
            surface.Editor.Move(0);
            using var frame = window.Capture();
            float scale = (float)window.Native.RenderScale;
            // 글자 아래쪽에서 가장 낮은 선이 칠해진 행을 모은다. 밑줄은 글자 획보다 아래에 있다.
            int[] Rows(int at, Func<Color, bool> ink)
            {
                var bounds = surface.GetTextBounds(at, 1);
                var p = ToWindow(surface, new Point(bounds.Center.X, bounds.Center.Y));
                var rows = Enumerable.Range((int)((p.Y + 3) * scale), (int)(11 * scale))
                    .Where(y => ink(frame.GetPixel((int)(p.X * scale), y))).ToArray();
                int start = rows.Length - 1;
                while (start > 0 && rows[start - 1] == rows[start] - 1) start--;
                return rows[start..];
            }
            bool Blue(Color c) => c.B > 0.6f && c.R < 0.3f;
            var hangul = Rows(0, Blue);
            Eq(hangul.Length > 0, true, "한글 아래 링크 밑줄 표시");
            Eq(Rows(1, Blue).SequenceEqual(hangul), true, $"공백 아래 밑줄이 한글과 같은 행 {string.Join(",", Rows(1, Blue))} 대 {string.Join(",", hangul)}");
            Eq(Rows(2, Blue).SequenceEqual(hangul), true, "다음 한글 아래 밑줄도 같은 행");
            Eq(Rows(3, Blue).SequenceEqual(hangul), true, "두 번째 공백 아래 밑줄도 같은 행");
            // 취소선은 획이 없는 공백 열에서 행을 재고, 밑줄 행보다 위에 한 줄로 그어졌는지 본다.
            var bounds = surface.GetTextBounds(7, 1);
            var p = ToWindow(surface, bounds.Center);
            var strike = Enumerable.Range((int)((p.Y - 10) * scale), (int)(20 * scale))
                .Where(y => frame.GetPixel((int)(p.X * scale), y).R < 0.75f).ToArray();
            Eq(strike.Length is >= 1 and <= 3 && strike[^1] < hangul[0] - 4 * scale, true,
                $"취소선 행 {string.Join(",", strike)}, 밑줄 행 {string.Join(",", hangul)}");
        }
        finally { window.SetScale(1); }
    }
}
