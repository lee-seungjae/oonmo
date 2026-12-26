using Oonmo;
using static Checks;

static class GitHubLayout
{
    private static void Near(float actual, float expected, string name) =>
        Eq(Math.Abs(actual - expected) < 0.05f, true, $"{name} (기대 {expected}, 실제 {actual})");

    internal static void Document(MainWindow window, Action<string> open)
    {
        var view = window.Surface;
        float original = window.Native.ClientSize.Width;
        open("# Title\n\nFirst  \nSecond\n\n## Heading\n\n> Quote\n\n- one\n- two\n\n```\ntext\n```");
        Rect Box(int i) => view.GetBlockBounds(i);
        foreach (var (width, margin, content) in new[] { (640, 32, 576), (1040, 32, 976), (1440, 214, 1012) })
        {
            window.Resize(width);
            Near(Box(0).Left, margin, "문서 가운데 정렬");
            Near(Box(0).Width, content, "문서 폭과 좌우 여백");
            Near(Box(0).Top, 32, "문서 상단 여백");
            Near(Box(0).Height, 50.6f, "제목 1과 아래 구분선");
            Near(Box(1).Top - Box(0).Bottom, 16, "제목 다음 문단 간격");
            Near(Box(1).Height, 48, "문단 내 강제 개행");
            Near(Box(2).Top - Box(1).Bottom, 24, "문단과 제목 사이 여백 합치기");
            Near(Box(2).Height, 38.2f, "제목 2와 아래 구분선");
            Near(Box(3).Left, margin + 20, "인용선과 왼쪽 여백");
            Near(Box(4).Left, margin + 32, "글머리 들여쓰기");
            Near(Box(5).Top - Box(4).Bottom, 4, "형제 항목 간격");
            Near(Box(6).Top - Box(5).Bottom, 16, "목록 다음 코드 블록 간격");
            Near(Box(6).Height, 51.72f, "코드 블록의 줄 높이와 안쪽 여백");
        }

        const string mixed = "한글 ABC def 123";
        window.Resize(1040);
        open($"ABC def 123\n\n한글 본문\n\n{mixed}\n\n> 인용 문단\n\n" +
            string.Join("  \n", Enumerable.Repeat(mixed, 100)));
        void CheckLineHeight(int index, string name, int lines = 1)
        {
            float height = Box(index).Height / lines;
            Eq(Math.Abs(height - 24) < 1, true, $"{name} 줄 높이 (기대 24px, 실제 {height}px)");
        }
        CheckLineHeight(0, "영문과 숫자");
        CheckLineHeight(1, "한글 본문");
        CheckLineHeight(2, "한글과 영문 혼합");
        CheckLineHeight(3, "한글 인용문");
        CheckLineHeight(4, "혼합 문장 100줄 평균", 100);

        open("앞 문단\n\n" + Details.Example + "\n\n뒤 문단");
        CheckLineHeight(1, "접기 제목");
        Near(Box(1).Left - Box(0).Left, 16, "접기 제목에만 펼침 표시 자리 확보");
        Near(Box(2).Top - Box(1).Bottom, 0, "접기 제목 바로 아래에 첫 문단 배치");
        Near(Box(2).Left, Box(0).Left, "접기 안팎의 본문 왼쪽 정렬");
        Near(Box(3).Left - Box(0).Left, 32, "접기 안에서도 글머리 들여쓰기만 적용");
        Eq(EditorSurface.StyleFor(view.Editor.Doc.Blocks[1], default).FontWeight,
            EditorSurface.StyleFor(view.Editor.Doc.Blocks[0], default).FontWeight, "접기 제목은 일반 본문 굵기");
        using (var frame = window.Capture())
        {
            var origin = ToWindow(view, new Point(Box(0).Left, Box(1).Center.Y));
            float scale = (float)window.Native.RenderScale;
            float Red(float x, float y) => frame.GetPixel((int)((origin.X + x) * scale), (int)((origin.Y + y) * scale)).R;
            Eq(Red(2, -3) < 0.5f && Red(5, 2) < 0.5f && Red(2, 2) > 0.95f, true, "펼쳐진 상태를 표시하는 아래쪽 삼각형");
            Eq(Red(300, 0) > 0.99f && Red(7, Box(3).Center.Y - Box(1).Center.Y) > 0.99f, true,
                "접기 제목 배경과 글머리표 왼쪽 여백을 흰색으로 유지");
        }

        const string summary = "<details>\n<summary>더보기</summary>\n\n";
        open(summary + "하나\n\n둘\n\n</details>\n\n하나\n\n둘");
        Near(Box(1).Top - Box(0).Bottom, 0, "접기 제목 뒤 원문의 빈 줄은 화면 여백으로 처리하지 않음");
        Near(Box(2).Top - Box(1).Bottom, 16, "접기 안쪽 문단 간격");
        Near(Box(3).Top - Box(2).Bottom, 16, "접기에서 바깥 문단으로 이어지는 간격");
        Near(Box(4).Top - Box(3).Bottom, 16, "접기 바깥 문단 간격");

        open(summary + "- 항목\n\n</details>");
        Near(Box(1).Top - Box(0).Bottom, 0, "접기 제목 다음 목록");
        open(summary + "| 열 |\n| --- |\n| 값 |\n\n</details>");
        Near(Box(1).Top - Box(0).Bottom, 0.5f, "접기 제목 다음 표는 테두리 두께의 절반만 포함");
        open(summary + "## 소제목\n\n</details>");
        Near(Box(1).Top - Box(0).Bottom, 24, "접기 제목 다음 헤딩의 위쪽 여백 유지");
        open(summary + "</details>\n\n바깥 문단");
        Near(Box(1).Top - Box(0).Bottom, 16, "빈 접기 다음 바깥 문단 간격 유지");

        DetailsGuide(window, open);
        window.Resize(original);
    }

    private static void DetailsGuide(MainWindow window, Action<string> open)
    {
        var view = window.Surface;
        Rect Box(int i) => view.GetBlockBounds(i);
        void MoveTo(int i) => view.Editor.Move(view.Editor.Doc.Start(i));
        void Hover(int i) => window.MouseMove(ToWindow(view, Box(i).Center));
        bool Mark(Bitmap frame, float y, bool foot = false)
        {
            var p = ToWindow(view, new Point(Box(0).Left - (foot ? 8 : 13), y));
            float scale = (float)window.Native.RenderScale;
            return frame.GetPixel((int)(p.X * scale), (int)(p.Y * scale)).R < 0.8f;
        }

        const string outer = "앞 문단\n\n<details>\n<summary>바깥 제목</summary>\n\n" + Details.Example +
            "\n\n| 종류 |\n| --- |\n| 문서 |\n\n</details>\n\n뒤 문단";
        open(outer);
        view.Focus();
        Hover(3);
        Near(Box(2).Top - Box(1).Bottom, 0, "접기 제목 직후 시작하는 중첩 접기");
        var before = (Box(2), Box(5), Box(7), Box(8));
        float innerEnd = MathF.Round(Box(5).Bottom + 6);
        float outerEnd = MathF.Round(Box(7).Bottom + 6);
        using (var frame = window.Capture())
            Eq(Mark(frame, Box(3).Center.Y), false, "접기 본문에 마우스만 올리면 범위선 숨김");
        MoveTo(5);
        using (var frame = window.Capture())
        {
            Eq(Mark(frame, Box(3).Center.Y) && Mark(frame, innerEnd, true), true, "안쪽 목록 편집 시 마지막 항목 아래에서 범위선 꺾기");
            Eq(Mark(frame, Box(1).Center.Y) || Mark(frame, Box(6).Center.Y), false, "안쪽 범위선은 바깥 제목과 표까지 이어지지 않음");
        }
        Hover(1);
        using (var frame = window.Capture())
            Eq(Mark(frame, Box(7).Center.Y) && Mark(frame, outerEnd, true) && !Mark(frame, innerEnd, true),
                true, "바깥 제목을 가리키면 표가 끝나는 곳까지 표시");
        Hover(0);
        using (var frame = window.Capture())
            Eq(Mark(frame, innerEnd, true), true, "마우스가 제목을 떠나면 캐럿의 범위로 복귀");
        MoveTo(7);
        using (var frame = window.Capture())
            Eq(Mark(frame, outerEnd, true) && !Mark(frame, Box(8).Center.Y), true, "표 안에 캐럿이 있어도 다음 문단 전에서 범위선 종료");
        MoveTo(8);
        using (var frame = window.Capture())
            Eq(Mark(frame, Box(3).Center.Y), false, "다음 문단에서 범위선 숨김");
        Eq((Box(2), Box(5), Box(7), Box(8)), before, "범위선 표시 전후 제목과 본문 배치 유지");
        Eq((window.Model.Dirty, Markdown.Write(view.Editor.Doc)), (false, outer), "범위선 표시 전후 원문 유지");

        open(outer.Replace("문서 |", new string('m', 160) + " |"));
        Hover(0);
        MoveTo(7);
        using (var frame = window.Capture())
            Eq(view.TableThumb(6) is { } bar && Mark(frame, bar.Center.Y) && !Mark(frame, Box(8).Center.Y),
                true, "넓은 표로 끝나면 가로 스크롤 막대까지 범위에 포함");

        open("앞 문단\n\n" + Details.Example.Replace("문서별 설정", new string('가', 3000)));
        int last = view.Editor.Doc.Blocks.Count - 1;
        MoveTo(last);
        Hover(last);
        using (var frame = window.Capture())
            Eq(Box(1).Bottom < 0 && Mark(frame, 10) && Mark(frame, MathF.Round(Box(last).Bottom + 6), true),
                true, "제목이 화면 위로 넘어가도 문서 끝까지 범위선 표시");
    }

    internal static void Bullets(MainWindow window, Action<string> open, Action<PhysicalKey, KeyModifiers> key)
    {
        var surface = window.Surface;
        // 실제 화면에서 테두리, 가운데, 모서리의 색으로 세 모양을 구분한다.
        char Shape(Bitmap frame, int index, int outer = 0)
        {
            var box = surface.GetBlockBounds(index);
            var center = ToWindow(surface, new Point(box.Left - 15 - outer * 32, box.Center.Y));
            float scale = (float)window.Native.RenderScale;
            bool Ink(float dx, float dy) =>
                frame.GetPixel((int)((center.X + dx) * scale), (int)((center.Y + dy) * scale)).R < 0.5f;
            if (!Ink(2.5f, 0)) return '?';
            if (!Ink(0, 0)) return '○';
            // 한글 줄 높이로 중심이 소수점에 놓이면 모서리 한 픽셀은 배경과 섞인다.
            // 오른쪽 변의 위아래가 모두 채워진 경우만 사각형으로 본다.
            return Ink(2.5f, -2) && Ink(2.5f, 2) ? '■' : '●';
        }

        open("- 하나\n  - 둘\n    - 셋\n      - 넷");
        using (var frame = window.Capture())
            Eq(string.Concat(Enumerable.Range(0, 4).Select(i => Shape(frame, i))), "●○■■", "깊이에 따른 글머리표");

        open("> - - 인용\n\n1. 번호\n   - 자식\n\n- [ ] 작업\n  - 자식");
        using (var frame = window.Capture())
        {
            Eq((Shape(frame, 0, 1), Shape(frame, 0)), ('●', '○'), "한 줄의 두 글머리는 인용 깊이를 제외");
            Eq((Shape(frame, 2), Shape(frame, 4)), ('○', '○'), "번호와 체크 항목도 부모 목록으로 계산");
        }

        const string original = "+ 하나\n+ 둘\n  + 셋";
        open(original);
        surface.Editor.Move(surface.Editor.Doc.Start(1));
        key(PhysicalKey.Tab, KeyModifiers.None);
        using (var frame = window.Capture())
            Eq((Shape(frame, 1), Shape(frame, 2)), ('○', '■'), "Tab으로 부모와 자식 글머리표 갱신");
        Eq(Markdown.Write(surface.Editor.Doc), "+ 하나\n  + 둘\n    + 셋", "들여쓴 뒤에도 원래 목록 기호 저장");
        key(PhysicalKey.Tab, KeyModifiers.Shift);
        using (var frame = window.Capture())
            Eq((Shape(frame, 1), Shape(frame, 2)), ('●', '○'), "Shift+Tab으로 부모와 자식 글머리표 복원");
        Eq(Markdown.Write(surface.Editor.Doc), original, "내어쓴 뒤 마크다운 원문 복원");
    }

    internal static void Resize(MainWindow window, Action<string> open)
    {
        var view = window.Surface;
        var original = window.Native.ClientSize;
        window.Resize(1440);
        string paragraph = new('한', 130);
        open(string.Join("\n\n", Enumerable.Repeat(paragraph, 30)));
        var editor = view.Editor;
        int end = editor.Doc.Text.Length;
        editor.Select(end - 3, end);
        var before = view.GetCaretRect();
        window.Resize(640);
        Near(view.GetCaretRect().Top, before.Top, "창 폭을 줄여도 선택 끝의 캐럿 위치 유지");
        Eq((editor.Anchor, editor.Caret), (end - 3, end), "줄바꿈은 문서 선택에 영향 없음");
        window.Native.SetClientSize(new(640, 480));
        PumpUi();
        var caret = view.GetCaretRect();
        Eq(caret.Top >= 0 && caret.Bottom <= view.Bounds.Height, true, "창 높이를 줄여도 캐럿 노출");
        Near(window.Ime.Client!.GetCaretRect().Top, view.Bounds.Top + caret.Top, "입력기에 새 캐럿 위치 전달");
        window.Native.SetClientSize(original);
        PumpUi();

        // 캐럿을 둔 곳에서 벗어나 긴 셀을 읽는 중에는 해당 셀의 화면 첫 줄을 따라간다.
        string cell = string.Concat(Enumerable.Repeat("일이삼사 오육칠팔 아홉 열", 250));
        window.Resize(1440);
        open($"첫 문단\n\n| A | B |\n| --- | --- |\n| 셀 | {cell} |\n\n끝");
        int at = view.Editor.Doc.Start(4) + cell.Length / 4;
        Rect Word() => view.GetTextBounds(at, 1);
        view.ScrollOffset = Word().Top - 8;
        foreach (int width in new[] { 1040, 768, 640 })
        {
            window.Resize(width);
            Eq(Word().Bottom > 0 && Word().Top < view.Bounds.Height, true, "표에서 읽던 글자가 화면에 남음");
            Eq(view.GetCaretRect().Bottom < 0, true, "문서 처음의 캐럿으로 돌아가지 않음");
        }
        window.Resize(1440);
        Near(Word().Top, 8, "창을 다시 넓히면 읽던 줄의 높이가 복원됨");
        window.Resize(original.Width);
    }

    internal static void Table(MainWindow window, Action<string> open, Action<PhysicalKey, KeyModifiers> key)
    {
        var view = window.Surface;
        float original = window.Native.ClientSize.Width;
        Rect Cell(int i) => view.GetBlockBounds(i);
        Rect Text(int i) => view.GetTextBounds(view.Editor.Doc.Start(i), 1);
        window.Resize(1040);
        open("0123456789ABCDEF\n\n| I | Note | # |\n| --- | --- | ---: |\n| 1 | 긴 설명이 있는 셀입니다 | 123 |\n| 2 | x | 7 |\n\n뒤");
        Eq(Cell(2).Width > Cell(1).Width * 2 && Cell(3).Right < 540, true, "짧은 표는 열별 내용 폭에 맞춤");
        Near(Cell(1).Left, 32.5f, "표 바깥 테두리");
        Near(Cell(1).Height, 37, "한 줄짜리 머리글 높이");
        Near(Cell(1).Right, Cell(2).Left, "테두리 공유");
        Near(Cell(2).Width, Cell(5).Width, "행마다 동일한 열 너비");
        Near(Text(1).Center.X, Cell(1).Center.X, "기본 머리글 가운데 정렬");
        Near(Text(8).Left, Cell(8).Left + 13.5f, "기본 본문 왼쪽 정렬");
        Near(Text(9).Right, Cell(9).Right - 13.5f, "오른쪽 정렬");
        var e = view.Editor;
        e.Move(12);
        Eq(view.GetCaretRect().X > Cell(1).Right + Cell(1).Width && view.GetCaretRect().X < Cell(2).Right,
            true, "첫 열 폭 두 배보다 오른쪽에서 두 번째 열 진입");
        key(PhysicalKey.ArrowDown, KeyModifiers.None);
        Eq(e.Row, 2, "표 밖에서 실제 열 경계에 맞춰 아래로 이동");
        key(PhysicalKey.ArrowDown, KeyModifiers.None);
        Eq(e.Row, 5, "같은 열 아래로 이동");
        var oldWidth = Cell(2).Width;
        e.Move(e.Doc.Start(5));
        e.Insert(string.Concat(Enumerable.Repeat("more words ", 15)));
        Eq(Cell(2).Width > oldWidth, true, "입력 직후 가장 긴 셀을 반영");
        window.Resize(640);
        Near(Cell(3).Right, 607.5f, "좁은 창 가용 너비까지 축소");
        Eq(Cell(4).Height > Cell(1).Height, true, "긴 내용이 다음 줄까지 차지");
        Near(Text(4).Center.Y, Cell(4).Center.Y, "여러 줄 옆 짧은 글자 세로 가운데 배치");
        Eq(Cell(7).Top >= Cell(5).Bottom - 0.01f, true, "다음 행과 겹치지 않음");
        window.Resize(1040);
        e.Undo();
        Near(Cell(2).Width, oldWidth, "실행 취소로 원래 열 너비 복구");

        window.Resize(640);
        open("| A | B | C |\n| :--- | --- | --- |\n| " + new string('m', 30) + " | " +
            new string('n', 40) + " | " + new string('o', 50) + " |");
        Near(Text(0).Left, Cell(0).Left + 13.5f, "명시적으로 왼쪽 정렬한 머리글");
        e = view.Editor;
        e.Move(e.Doc.Start(5));
        Eq(view.GetCaretRect().X is > 32 and < 608, true, "표가 넘쳐도 마지막 열 캐럿 표시");
        e.Move(0);
        Near(Cell(0).Left, 32.5f, "첫 열 복귀 시 가로 위치 원상 복구");
        WideCells(window, open, key);
        window.Resize(original);
    }

    private static void WideCells(MainWindow window, Action<string> open, Action<PhysicalKey, KeyModifiers> key)
    {
        var view = window.Surface;
        const string segment = "abcdefghijklmnopqrstuvwxyz0123456789";
        const string url = "https://example.org/" + segment + segment + segment;
        const string single = "| 주소 |\n| --- |\n| " + url + " |";
        const string pair = "| 주소 | 설명 |\n| --- | --- |\n| " + url + " | 내용 |";
        bool Visible() => view.GetCaretRect() is { Left: >= 32, Right: <= 608 };
        Point At(int at) => ToWindow(view, view.GetTextBounds(at).Center);

        foreach (string raw in new[] { single, pair })
        {
            open(raw);
            var editor = view.Editor;
            int row = raw == single ? 1 : 2;
            int start = editor.Doc.Start(row), end = start + url.Length;
            editor.Move(start);
            Eq(view.GetBlockBounds(row).Width > 576 && view.TableThumb(0) != null, true, "긴 주소 한 셀만으로도 가로 스크롤");
            Near(At(start).Y, At(end).Y, "주소의 슬래시나 경로 중간에서 줄을 바꾸지 않음");
            editor.Move(end - 1);
            key(PhysicalKey.ArrowRight, KeyModifiers.None);
            Eq((editor.Caret, Visible()), (end, true), "넓은 셀 끝의 캐럿을 따라 오른쪽으로 이동");
            editor.Move(start + 1);
            key(PhysicalKey.ArrowLeft, KeyModifiers.None);
            Eq((editor.Caret, Visible()), (start, true), "넓은 셀 시작의 캐럿을 따라 왼쪽으로 이동");
            if (raw == pair)
            {
                key(PhysicalKey.Tab, KeyModifiers.None);
                Eq((editor.Row, Visible()), (3, true), "넓은 셀 다음 열도 화면에 표시");
            }
        }

        string document = "본문\n\n" + single + "\n\n" + pair;
        open(document);
        var e = view.Editor;
        int first = e.Doc.Start(2);
        float other = view.GetBlockBounds(5).Left;
        window.Wheel(At(first + 1), 0, 85);
        Eq(view.GetBlockBounds(2).Left < 0, true, "첫 번째 표만 가로 이동");
        Near(view.GetBlockBounds(5).Left, other, "다른 표의 가로 위치 유지");
        Near(view.GetBlockBounds(0).Width, 576, "본문 폭 유지");
        var from = At(first + 12);
        var to = At(first + 38);
        window.MouseDown(from);
        window.MouseMove(to);
        window.MouseUp(to);
        Eq(e.SelectedText, url[12..38], "가로 이동한 셀에서 슬래시를 가로질러 드래그");
        key(PhysicalKey.KeyC, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        Eq(window.Clipboard!.GetTextAsync().GetAwaiter().GetResult(), url[12..38], "표시한 범위와 복사한 주소 일치");
        window.Resize(900);
        window.Resize(640);
        Eq((Markdown.Write(e.Doc), e.CanUndo, window.Model.Dirty), (document, false, false), "표 이동과 창 크기 변경은 원문과 편집 기록을 유지");

        foreach (var text in new[]
        {
            new string('x', 128), $"<{url}>", $"[{url}](https://example.net)",
            $"[https://example.org/**{segment}{segment}{segment}**](https://example.net)"
        })
        {
            open(single.Replace(url, text));
            Eq(view.GetBlockBounds(1).Width > 576 && view.TableThumb(0) != null, true, "표시 문자열의 최소 폭 보존");
            Near(At(view.Editor.Doc.Start(1)).Y, At(view.Length).Y, "서식이나 링크 종류와 무관하게 표시 문자열을 한 줄로 유지");
        }
        foreach (var text in new[] { $"[제주]({url})", string.Concat(Enumerable.Repeat("일반 문장 ", 30)),
            string.Join("-", Enumerable.Repeat(segment[..8], 16)) })
        {
            open(single.Replace(url, text));
            Eq(view.GetBlockBounds(1).Width <= 576 && view.TableThumb(0) == null, true, "짧은 표시 글자와 줄바꿈 가능한 문장은 본문 폭 안에 배치");
        }
    }
}
