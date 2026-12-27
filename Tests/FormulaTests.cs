using System.IO.Compression;
using System.Text;
using AwAUI.Desktop;
using Oonmo;
using static Checks;

internal static class FormulaTests
{
    private const string MixedDelimiters = "$$\nx+y=1$$\n\n$$x+y=1\n$$\n\n$$\nx+y=1\n$$";

    private const string Sample = """
        면적은 $a^2 + b^2$입니다.

        인라인 대체 문법 $`x_1 + y_2`$

        $$
        \frac{a}{b} + c^2
        $$

        ```math
        \sum_{i=1}^{n} i
        ```
        """;

    private static string[] Inline(Document doc) => doc.Blocks.SelectMany(b => b.Content.Styles)
        .Select(s => s.Label?.Formula).OfType<string>().ToArray();

    public static void Model()
    {
        var doc = Markdown.ReadFile(Sample);
        Eq(doc.Blocks.Count, 4, "수식이 있는 네 문단");
        Eq(doc.Blocks[0].Text, "면적은 \uFFFC입니다.", "첫 식은 한 글자");
        Eq(string.Join(';', Inline(doc)), "a^2 + b^2;x_1 + y_2", "두 인라인 문법");
        Eq(doc.Blocks[2].IsMath && doc.Blocks[3].IsMath, true, "두 독립 수식 문법");
        Eq(doc.Blocks[2].Text, @"\frac{a}{b} + c^2", "달러 울타리");
        Eq(doc.Blocks[3].Text, @"\sum_{i=1}^{n} i", "코드 울타리");
        Eq(Markdown.Write(doc), Sample, "열기만 한 수식 원문 유지");
        var edit = new Editor(doc);
        edit.Move(4);
        Eq(edit.Step(true), 5, "수식을 한 번에 이동");
        edit.Select(4, 5);
        Eq(edit.SelectedText, "$a^2 + b^2$", "수식 원문 복사");
        var clip = edit.CopySelection();
        edit.ApplyMath(@"\frac{x_1}{y_{2}}", false);
        Eq(edit.SelectedLabel?.Formula, @"\frac{x_1}{y_{2}}", "수식 원문 변경");
        edit.Undo();
        Eq(edit.Doc, doc, "원문 변경 한 번에 취소");
        edit.Redo();
        edit.Move(0);
        edit.Insert("이 ");
        var saved = Markdown.Write(edit.Doc);
        Eq(saved, Sample.Replace("면적은 $a^2 + b^2$", @"이 면적은 $\frac{x_1}{y_{2}}$"), "같은 줄 변경 후 수식 보존");
        Eq(Inline(Markdown.ReadFile(saved))[0], @"\frac{x_1}{y_{2}}", "TeX 재열기");
        edit.Select(6, 7);
        edit.SetSourceMode(true);
        Eq(edit.SelectedText, @"$\frac{x_1}{y_{2}}$", "소스 모드 대응");
        edit.SetSourceMode(false);
        edit.Move(edit.Doc.Start(2));
        Eq(edit.Step(true), edit.Doc.Start(2) + doc.Blocks[2].Length, "독립 수식 한 번에 이동");
        edit.ApplyMath("\\frac{\n", true);
        Eq(Markdown.Read(Markdown.Write(edit.Doc)).Blocks[2].Text, "\\frac{\n", "오류가 있는 독립 수식도 저장");
        edit.ApplyMath(@"\sqrt{x}", true);
        Eq(edit.Current.Text, @"\sqrt{x}", "오류 수정");
        edit.Undo();
        Eq(edit.Current.Text, "\\frac{\n", "독립 수식 실행 취소");
        var insert = new Editor(Markdown.Read("가나"));
        insert.Move(1);
        insert.ApplyMath("x", false);
        insert.Paste(clip);
        Eq(string.Join(';', Inline(Markdown.Read(Markdown.Write(insert.Doc)))), "x;a^2 + b^2", "연속 수식 복사와 재열기");
        insert.ApplyMath("y", true);
        Eq(insert.Doc.Blocks[1].IsMath, true, "본문 중간에 독립 수식 삽입");
        Eq(insert.Doc.Blocks[2].Text, "나", "수식 뒤 문단 보존");
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, insert.Doc);
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        Eq(Markdown.Write(RecoveryFormat.Read(archive)), Markdown.Write(insert.Doc), "수식 복구본");

        foreach (var text in new[] { "$10, $20, $30", "$10~$20", "총 $1,234.50입니다.", "$5 - $7", @"\$x\$", "$ x $", "$미완성" })
        {
            Eq(Inline(Markdown.Read(text)).Length, 0, "금액과 이스케이프 읽기 " + text);
            Eq(Inline(Type(text).Doc).Length, 0, "금액과 이스케이프 입력 " + text);
        }
        foreach (var text in new[] { "`$a_b$`", "    $x$", "```text\n$$\nx\n$$\n```", "<!-- $x$ -->" })
            Eq(Markdown.Read(text).Blocks.Any(b => b.IsMath) || Inline(Markdown.Read(text)).Length > 0, false, "코드와 주석 제외");
        Eq(Markdown.Read("가격 $5, 예시 `$x$`").Text, "가격 $5, 예시 $x$", "금액과 인라인 코드 분리");
        var adjacent = new Editor(Markdown.Read("바로"));
        adjacent.Move(2);
        adjacent.ApplyMath("x", false);
        Eq(Markdown.Write(adjacent.Doc), "바로$`x`$", "GitHub에서 한글에 붙은 수식 보호");
        adjacent.Select(2, 3);
        adjacent.ApplyMath("x`y", false);
        Eq(Markdown.Write(adjacent.Doc), "바로$``x`y``$", "식 안의 백틱 보호");
        Eq(Inline(Markdown.Read(Markdown.Write(adjacent.Doc))).Single(), "x`y", "백틱이 있는 원문 재열기");
        var escape = new Editor(Markdown.Read(@"\$x$"));
        escape.Move(3);
        escape.Insert("!");
        Eq(Markdown.Read(Markdown.Write(escape.Doc)).Text, "$x$!", "일반 달러 보존");
        LiteralDollars();
        foreach (var raw in new[] { "$a*b*c$", "$`x_1 + y_2`$", @"$\frac{a_1}{b^2}$", @"$\$5$", "$[x](z)$" })
        {
            var typed = Type(raw);
            Eq(typed.Doc.Text, "\uFFFC", "한 글자씩 수식 입력 " + raw);
            var tex = Inline(typed.Doc).Single();
            Eq(Inline(Markdown.Read(Markdown.Write(typed.Doc))).Single(), tex, "입력한 수식의 표시 유지");
        }
        Eq(Type("$$x^2$$").Current.IsMath, true, "한 줄 독립 수식 입력");
        Eq(Markdown.Read("$$x^2$$").Blocks.Single().Text, "x^2", "한 줄 독립 수식 읽기");
        Eq(Markdown.Read("$$\n닫히지 않음\n\n# 뒤").Blocks[^1].Kind, Kind.H1, "뒤 문단 보호");
        Eq(Markdown.Read("> $$\n> x_1\n> $$").Blocks.Single().Text, "x_1", "인용 안의 독립 수식");
        DisplayDelimiters();
        Eq(Inline(Markdown.Read("| 값 |\n| --- |\n| $a\\|b$ |")).Single(), "a|b", "표 안의 수식");
        var inside = new Editor(Markdown.Read("**앞 $a*b*c + [x](z) + `code`$ 뒤**"));
        Eq(inside.Doc.Text, "앞 \uFFFC 뒤", "수식 내부의 강조·링크·코드 격리");
        Eq(inside.Current.Content.Styles.All(s => s.Has(Mark.Bold)), true, "수식 바깥 서식 유지");
        Eq(Markdown.Write(Type("$a*b*c$").Doc), "$`a*b*c`$", "GitHub 강조와 충돌하지 않는 대체 문법");
    }

    private static void LiteralDollars()
    {
        Eq(Markdown.Write(Type("$a $$").Doc), "$a <span>$</span>$", "연속된 달러의 GitHub 저장 표기");
        foreach (string text in new[] { "$a $$", "$a $$$", "$a $$ 코드", "$$ $a", "$$$", "$5 $10" })
        {
            Eq(Markdown.ReadFile(Markdown.Write(Type(text).Doc)).Text, text, "달러 평문 입력 후 재열기 " + text);
            var paste = new Editor(Markdown.Read(""));
            paste.Paste(text);
            Eq(Markdown.ReadFile(Markdown.Write(paste.Doc)).Text, text, "달러 평문 붙여넣기 후 재열기 " + text);
        }

        foreach (string raw in new[]
        {
            "# $a $$", "- $a $$", "1. $a $$", "- [ ] $a $$", "> $a $$", "> > $a $$", "> [!NOTE]\n> $a $$",
            "<details>\n<summary>제목</summary>\n\n$a $$\n\n</details>", "| 값 |\n| --- |\n| $a $$ |", "[^a]: $a $$",
            "**$a $$**", "_$a $$_", "~~$a $$~~", "[$a $$](url)", "`$a $$`", "$a $$x$$"
        })
        {
            var edit = new Editor(Markdown.ReadFile(raw));
            edit.Move(edit.Doc.Text.Length);
            edit.Insert("!");
            var read = Markdown.ReadFile(Markdown.Write(edit.Doc));
            Eq(read.Text, edit.Doc.Text, "달러가 있는 문단 편집 후 재열기 " + raw);
            Eq(read.Blocks[^1].Content.Styles.SequenceEqual(edit.Doc.Blocks[^1].Content.Styles), true, "서식과 수식 유지 " + raw);
        }
        Eq(Inline(Markdown.Read("$a <span>$</span>$ 뒤 $x$")).Single(), "x", "평문 달러 뒤의 수식만 인식");
        Eq(Inline(Markdown.Read("$`<span>$</span>`$")).Single(), "<span>$</span>", "백틱 안의 수식 원문 보존");
    }

    private static void DisplayDelimiters()
    {
        foreach (var raw in new[] { "$$\nx+y=1$$", "$$x+y=1\n$$", "$$\nx+y=1\n$$", "$$x+y=1$$" })
        {
            var block = Markdown.Read(raw).Blocks.Single();
            Eq((block.IsMath, block.Text), (true, "x+y=1"), "구분 기호와 수식의 줄 배치 " + raw);
        }
        foreach (string gap in new[] { "\n", "\n\n", "\r\n\r\n" })
        {
            string raw = MixedDelimiters.Replace("\n\n", gap);
            var doc = Markdown.Read(raw);
            Eq(doc.Blocks.Count, 3, "같은 수식 세 개를 각각 인식");
            Eq(doc.Blocks.All(b => b.IsMath && b.Text == "x+y=1"), true, "수식 본문에 달러 기호 없음");
            Eq(Markdown.Write(doc), raw, "편집하지 않은 수식의 구분 기호와 개행 유지");
            var editor = new Editor(doc);
            int offset = 0;
            for (int i = 0; i < 3; i++)
            {
                int start = doc.Start(i);
                editor.Select(start, start + doc.Blocks[i].Length);
                editor.SetSourceMode(true);
                offset = editor.Doc.Text.IndexOf("x+y=1", offset, StringComparison.Ordinal);
                Eq((editor.Anchor, editor.SelectedText), (offset, "x+y=1"), "소스에서 해당 수식만 선택");
                // 선택 방향을 바꿔 직전 모드의 선택을 그대로 복원하는 경로를 피한다.
                editor.Select(editor.Caret, editor.Anchor);
                offset = editor.Anchor;
                editor.SetSourceMode(false);
                Eq((editor.Anchor, editor.Caret), (start + doc.Blocks[i].Length, start), "본문에서 같은 수식을 역방향 선택");
            }
        }

        var multi = Markdown.Read("> $$a\r\n>  + b\r\n>  = c$$  \r\n> 다음");
        Eq((multi.Blocks[0].Quoted, multi.Blocks[0].Text, multi.Blocks[1].Text),
            (true, "a\n + b\n = c", "다음"), "인용 안에서 첫 줄과 마지막 줄의 수식 내용 유지");
        foreach (var gap in new[] { "\n\n", "\n \t\n" })
        {
            var broken = Markdown.Read("$$미완성" + gap + "$$\nx\n$$");
            Eq((broken.Blocks[0].Kind, broken.Blocks[1].IsMath, broken.Blocks[1].Text),
                (Kind.Body, true, "x"), "미완성 수식이 빈 줄 뒤의 수식을 삼키지 않음");
            Eq(Markdown.Read("$$\nx" + gap + "y\n$$").Blocks.Any(b => b.IsMath), false, "빈 줄을 넘어 닫지 않음");
        }
        Eq(Markdown.Read("$$x\n```txt\ny$$\n```").Blocks[^1].Language, "txt", "닫는 기호를 코드 블록에서 찾지 않음");
        Eq(Markdown.Read("가격\n$$100").Blocks.Single().Kind, Kind.Body, "미완성 달러 기호가 문단을 나누지 않음");
        Eq(Markdown.Read("$$미완성\n$$y$$").Blocks[^1].Text, "y", "다음 수식의 구분 기호를 가져오지 않음");
    }

    private static readonly Dictionary<DiagramRequest, DiagramResult> native = [];

    public static async Task Native()
    {
        using var renderer = new DiagramRenderer();
        foreach (var request in new DiagramRequest[]
        {
            new("a^2 + b^2", DisplayMath: false), new("x_1 + y_2", DisplayMath: false),
            new(@"\frac{a}{b} + c^2", DisplayMath: true), new(@"\sum_{i=1}^{n} i", DisplayMath: true),
            new(@"\frac{", DisplayMath: false), new(@"\mathbb{C}", DisplayMath: false),
            new(@"\def\oonmo{x}\oonmo", DisplayMath: false), new(@"\oonmo", DisplayMath: false),
            new(@"\sqrt{x}", DisplayMath: false), new("x+y=1", DisplayMath: true)
        })
        {
            var result = native[request] = await renderer.GetAsync(request, false, default);
            if (request.Source is @"\frac{" or @"\oonmo") Eq(result.Error != null, true, "잘못된 수식과 매크로 격리");
            else
            {
                var math = FormulaPicture.Read(result.MathJson ?? throw new Exception(result.Error));
                Eq(math.Width > 0 && math.Height > 0 && (request.DisplayMath == true || math.Baseline > 0), true, "워커 SVG 치수");
            }
        }
        Eq(renderer.Starts, 1, "오류 후에도 워커 재사용");
    }

    private sealed class Renderer : IDiagramRenderer
    {
        public List<DiagramRequest> Requests { get; } = [];
        private const string Example = """
            {"svg":"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"60\" height=\"34\" viewBox=\"0 0 60 34\"><path d=\"M2 1H58V33H2Z\"/></svg>","width":60,"height":34,"baseline":21}
            """;
        public Task<DiagramResult> GetAsync(DiagramRequest request, bool preview, CancellationToken token)
        {
            Requests.Add(request);
            if (native.TryGetValue(request, out var result)) return Task.FromResult(result);
            return Task.FromResult(request.Source == @"\frac{" ? DiagramResult.Failure("닫는 괄호 누락") :
                new DiagramResult(null, MathJson: Encoding.UTF8.GetBytes(Example)));
        }
        public void Dispose() { }
    }

    private static void CheckSelection(MainWindow window, Action<string> save)
    {
        var doc = Markdown.Read("두 식 $a^2 + b^2$와 $x_1 + y_2$를 비교합니다.\n\n$$x+y=1$$\n\n" +
            "```mermaid\n```\n\n![직선](line.svg)\n\n| 항목 | 수식 |\n| --- | --- |\n| 제곱합 | $a^2 + b^2$ |\n| 합 | $x_1 + y_2$ |");
        const string svg = """
            <svg xmlns="http://www.w3.org/2000/svg" width="180" height="96" viewBox="0 0 180 96">
              <rect width="180" height="96" fill="#f6f8fa"/>
              <path d="M38 8V86M10 72H170" stroke="#59636e"/>
              <path d="M18 10L158 84" stroke="#0969da" stroke-width="2"/>
            </svg>
            """;
        var image = doc.Blocks[3].Content.OnlyImage! with { Data = [.. Encoding.UTF8.GetBytes(svg)] };
        window.Model.Edit(() => window.Model.SetDocument(null, doc.Change(3, 1, doc.Blocks[3].WithImage(0, image))));
        PumpUi();
        var surface = window.Surface;
        var editor = surface.Editor;
        int first = editor.Doc.Text.IndexOf('\uFFFC');
        int second = editor.Doc.Text.IndexOf('\uFFFC', first + 1);
        int display = editor.Doc.Start(1);
        int cell = editor.Doc.Text.LastIndexOf('\uFFFC');
        WaitForUi(() => surface.GetTextBounds(first, 1).Width > 42 && surface.GetTextBounds(second, 1).Width > 42 &&
            surface.GetBlockBounds(1).Height != 62 && surface.GetTextBounds(editor.Doc.Start(3), 1).Width == 180);
        Rect[] Bounds() => [surface.GetTextBounds(first, 1), surface.GetTextBounds(second, 1),
            surface.GetBlockBounds(1), surface.GetBlockBounds(2), surface.GetTextBounds(editor.Doc.Start(3), 1),
            surface.GetTextBounds(cell, 1)];
        var original = Bounds();
        var accent = Color.FromRgb(0x12, 0x76, 0x69);
        var fill = Color.FromRgb(0xBC, 0xE6, 0xDA);
        bool Contains(Bitmap frame, Rect box, Color color)
        {
            var origin = ToWindow(surface, box.TopLeft);
            double scale = window.Native.RenderScale;
            // 한글 가로획이 가운데 한 줄을 모두 덮을 수 있어 안쪽 여러 줄을 검사한다.
            int left = (int)Math.Ceiling(origin.X * scale);
            int right = (int)Math.Floor((origin.X + box.Width) * scale);
            int top = (int)Math.Ceiling((origin.Y + box.Height * 0.25f) * scale);
            int bottom = (int)Math.Floor((origin.Y + box.Height * 0.75f) * scale);
            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++)
                    if (frame.GetPixel(x, y) == color) return true;
            return false;
        }

        void Check(string name, params int[] selected)
        {
            using var frame = window.Capture();
            Eq(Bounds().SequenceEqual(original), true, name + " 수식 크기와 문단 위치 유지");
            for (int i = 0; i < original.Length; i++)
            {
                var box = original[i];
                Eq(Contains(frame, box, fill), false, name + " 배경 유지 " + i);
                // 빈 Mermaid 블록의 안내 문구도 청록색이라 왼쪽 테두리만 확인한다.
                var edge = new Rect(box.Left - 1, box.Top, 2, box.Height);
                Eq(Contains(frame, edge, accent), selected.Contains(i), name + " 개체 테두리 " + i);
            }
            foreach (int at in new[] { first - 1, second - 2, second - 1, second + 1 })
                Eq(Contains(frame, surface.GetTextBounds(at, 1), fill), editor.Start <= at && at < editor.End,
                    $"{name} 수식 주변 {at} 위치의 글자 선택");
        }

        editor.Select(first, first + 1);
        Check("인라인 수식만 선택", 0);
        editor.Select(second - 2, second + 2);
        save("partial");
        Check("두 번째 수식과 양옆 글자 선택", 1);
        editor.Select(display, display + editor.Doc.Blocks[1].Length);
        Check("독립 수식만 선택", 2);
        editor.Select(editor.Doc.Text.Length, 0);
        Check("문장과 여러 블록 역방향 선택", 0, 1, 2, 3, 4, 5);
        save("selection");
        editor.Move(0);
        Check("선택 해제");
        save("unselected");

        foreach (var (id, start, length, title) in new[] {
            ("InlineMath", first, 1, "인라인 수식 편집"),
            ("DisplayMath", display, editor.Doc.Blocks[1].Length, "독립 수식 편집"),
            ("Image", editor.Doc.Start(3), 1, "이미지 편집") })
        {
            editor.Select(start, start + length);
            window.Click("InsertButton");
            var item = window.Get(id + "Item");
            Eq((item.TextContent, item.IsDisabled), (title, false), "선택한 개체 편집 명령");
            if (id == "Image") Eq(window.Get("ImageButton").AriaLabel, title, "이미지 바로가기도 편집으로 변경");
            else Eq(window.Get("ImageButton").AriaLabel, "이미지로 교체", "선택한 수식은 이미지로 교체");
            save("menu-" + id);
            window.KeyDown(PhysicalKey.Escape);
            window.KeyUp(PhysicalKey.Escape);
            Eq((editor.Start, editor.End), (start, start + length), "메뉴를 닫아도 선택한 개체 유지");
        }
    }

    public static void Window(DesktopApplicationLifetime lifetime)
    {
        var window = new MainWindow();
        window.Model.Dialogs = new TestDialogs();
        var surface = window.Surface;
        var renderer = new Renderer();
        surface.DiagramRenderer.Dispose();
        surface.DiagramRenderer = renderer;
        window.Show();
        void Load(string text)
        {
            window.Model.Edit(() => window.Model.SetDocument(null, Markdown.ReadFile(text)));
            PumpUi();
        }
        void Save(WindowView view, string file)
        {
            if (Environment.GetEnvironmentVariable("OONMO_MATH_IMAGES") is not { } folder || native.Count == 0) return;
            using var shot = view.Capture();
            PngCodec.Save(shot, Path.Combine(folder, file + ".png"));
        }
        Load("본문");
        Eq(renderer.Requests.Count, 0, "일반 문서에서는 워커 호출 안 함");
        Load(Sample + "\n\n다시 $a^2 + b^2$");
        WaitForUi(() => renderer.Requests.Count >= 4 && surface.GetTextBounds(4, 1).Width > 48 &&
            surface.GetBlockBounds(2).Height != 62 && surface.GetBlockBounds(3).Height != 62);
        Eq(renderer.Requests.Count, 4, "같은 인라인 수식은 한 번만 변환");
        Eq(renderer.Requests.Count(r => r.DisplayMath == true), 2, "독립 수식 조판 요청");
        var editor = surface.Editor;
        Save(window, "body");
        window.Resize(730);
        window.SetScale(1.5);
        Eq(renderer.Requests.Count, 4, "배율과 폭을 변경해도 SVG 재사용");
        var point = ToWindow(surface, surface.GetTextBounds(4, 1).Center);
        window.MouseMove(point);
        window.MouseDown(point);
        window.MouseUp(point);
        Eq(editor.SelectedText, "$a^2 + b^2$", "수식 선택");
        window.MouseDown(point);
        window.MouseUp(point);
        FormulaDialog Modal() => lifetime.Windows.Select(w => w.Content).OfType<FormulaDialog>().Single();
        var dialog = Modal();
        Eq(dialog.Input("SourceBox").Value, "a^2 + b^2", "더블클릭으로 원문 열기");
        WaitForUi(() => dialog.Get("Status").TextContent == "미리보기 갱신 완료");
        Save(dialog, "dialog");
        dialog.Fill("SourceBox", @"\frac{");
        dialog.Click("ApplyButton");
        WaitForUi(() => !window.Model.Busy && surface.GetTextBounds(4, 1).Width >= 80);
        Eq(editor.SelectedLabel?.Formula, @"\frac{", "오류가 나도 저장");
        window.KeyDown(PhysicalKey.F2);
        dialog = Modal();
        Eq(dialog.Input("SourceBox").Value, @"\frac{", "실패한 원문 다시 열기");
        dialog.Fill("SourceBox", @"\sqrt{x}");
        dialog.Click("ApplyButton");
        WaitForUi(() => !window.Model.Busy);
        Eq(editor.SelectedLabel?.Formula, @"\sqrt{x}", "수식 오류 복구");
        int start = editor.Doc.Start(2);
        editor.Select(start, start + editor.Doc.Blocks[2].Length);
        window.KeyDown(PhysicalKey.Enter);
        dialog = Modal();
        Eq(dialog.Input("SourceBox").Value, @"\frac{a}{b} + c^2", "독립 수식 편집");
        dialog.Click("Cancel");
        WaitForUi(() => !window.Model.Busy);

        Load("");
        surface.Focus();
        var ctrl = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        window.KeyDown(PhysicalKey.Slash, ctrl);
        window.TextInput(MixedDelimiters);
        window.KeyDown(PhysicalKey.Slash, ctrl);
        editor = surface.Editor;
        Eq((editor.SourceMode, editor.Doc.Blocks.Count), (false, 3), "소스 모드에서 입력한 세 수식 분리");
        WaitForUi(() => surface.GetBlockBounds(0).Height != 62);
        Save(window, "mixed-delimiters");
        for (int i = 0; i < 3; i++)
        {
            int at = editor.Doc.Start(i);
            editor.Select(at, at + editor.Doc.Blocks[i].Length);
            window.KeyDown(PhysicalKey.Enter);
            dialog = Modal();
            Eq(dialog.Input("SourceBox").Value, "x+y=1", "구분 기호 없이 수식 하나만 열기");
            dialog.Fill("SourceBox", $"x+y={i + 2}");
            dialog.Click("ApplyButton");
            WaitForUi(() => !window.Model.Busy);
            var reopened = Markdown.ReadFile(Markdown.Write(editor.Doc));
            Eq(reopened.Blocks.Count, 3, "한 식을 편집하고 다시 열어도 세 수식 유지");
            for (int j = 0; j < 3; j++)
                Eq((reopened.Blocks[j].IsMath, reopened.Blocks[j].Text), (true, j <= i ? $"x+y={j + 2}" : "x+y=1"),
                    "편집한 식만 변경");
        }

        const string equation = "$$\nx+y=1\n$$";
        foreach (bool before in new[] { true, false })
        {
            Load("");
            editor = surface.Editor;
            editor.SetSourceMode(true);
            editor.Insert(equation);
            editor.SetSourceMode(false);
            editor.Move(before ? 0 : editor.Doc.Text.Length);
            window.KeyDown(PhysicalKey.Enter);
            Eq(window.Model.Busy, false, "수식 경계에서 편집기를 열지 않음");
            Eq((editor.Row, editor.Current.Kind, editor.Current.Length), (before ? 0 : 1, Kind.Body, 0), "수식 옆 빈 문단");
            window.TextInput("본문");
            Eq(Markdown.Write(editor.Doc), before ? "본문\n\n" + equation : equation + "\n\n본문", "바로 입력해도 수식 원문 유지");
            editor.Undo();
            editor.Undo();
            Eq((editor.Doc.Blocks.Count, editor.Current.IsMath, editor.Caret), (1, true, before ? 0 : editor.Doc.Text.Length),
                "입력과 Enter를 취소하면 수식과 커서 위치 복구");
        }

        foreach (bool reverse in new[] { false, true })
        {
            Load("앞&nbsp;\n\n" + equation + "\n\n&nbsp;뒤");
            editor = surface.Editor;
            int end = editor.Doc.Text.Length - 1;
            editor.Select(reverse ? end : 1, reverse ? 1 : end);
            window.Click("InsertButton");
            window.Click("DisplayMathItem");
            dialog = Modal();
            Eq(dialog.Input("SourceBox").Value, "x+y=1", "개행이 포함된 선택에서도 삽입 메뉴로 독립 수식 편집");
            dialog.Close();
            WaitForUi(() => !window.Model.Busy);
            editor.Select(reverse ? end : 1, reverse ? 1 : end);
            window.KeyDown(PhysicalKey.NumpadEnter);
            dialog = Modal();
            Eq(dialog.Input("SourceBox").Value, "x+y=1", "양쪽 공백과 개행을 포함해도 수식만 편집");
            dialog.Fill("SourceBox", "x=2");
            dialog.Click("ApplyButton");
            WaitForUi(() => !window.Model.Busy);
            Eq(editor.Doc.Text, "앞 \nx=2\n 뒤", "수식 밖 공백과 개행 보존");
            editor.Undo();
            Eq(editor.Doc.Text, "앞 \nx+y=1\n 뒤", "수식 변경 한 번에 취소");

            foreach (var text in new[] { "글\n\n" + equation, equation + "\n\n글", equation + "\n\n$$z$$" })
            {
                Load(text);
                editor = surface.Editor;
                int length = editor.Doc.Text.Length;
                editor.Select(reverse ? length : 0, reverse ? 0 : length);
                window.KeyDown(PhysicalKey.Enter);
                Eq(window.Model.Busy, false, "다른 글자나 수식이 함께 선택되면 편집기를 열지 않음");
                Eq(editor.Doc.Text, "\n", "두 방향 모두 선택 범위를 일반 문단 나눔으로 교체");
                editor.Undo();
                Eq(Markdown.Write(editor.Doc), text, "범위 교체 한 번에 취소");
            }
        }

        Load("앞뒤");
        surface.Editor.Move(1);
        window.Click("InsertButton");
        window.Click("InlineMathItem");
        dialog = Modal();
        dialog.Fill("SourceBox", "x_1");
        dialog.Click("ApplyButton");
        WaitForUi(() => !window.Model.Busy);
        Eq(surface.Editor.Doc.Text, "앞\uFFFC뒤", "삽입 메뉴로 문장 사이에 수식 추가");
        surface.Editor.Undo();
        Eq(surface.Editor.Doc.Text, "앞뒤", "수식 삽입 취소");
        Load("| 항목 | 수식 |\n| --- | --- |\n| 합 | 값 |");
        editor = surface.Editor;
        editor.Move(editor.Doc.Start(3));
        window.Click("InsertButton");
        window.Click("InlineMathItem");
        dialog = Modal();
        dialog.Fill("SourceBox", "a+b");
        dialog.Click("ApplyButton");
        WaitForUi(() => !window.Model.Busy);
        Eq((editor.Current.Kind, editor.Current.Text, Inline(editor.Doc).Single()),
            (Kind.Cell, "\uFFFC값", "a+b"), "표 셀에서 삽입 메뉴로 인라인 수식 입력");
        editor.Select(editor.Doc.Start(3), editor.Doc.Start(3) + 1);
        window.Click("InsertButton");
        window.Click("InlineMathItem");
        dialog = Modal();
        Eq(dialog.Input("SourceBox").Value, "a+b", "선택한 셀의 인라인 수식 원문 편집");
        dialog.Fill("SourceBox", "a-b");
        dialog.Click("ApplyButton");
        WaitForUi(() => !window.Model.Busy);
        Eq(Inline(Markdown.ReadFile(Markdown.Write(editor.Doc))).Single(), "a-b", "표의 인라인 수식 편집 후 저장과 재열기");
        Load("");
        surface.Focus();
        window.TextInput("/");
        window.KeyDown(PhysicalKey.ArrowUp);
        float titleLeft = window.Get("SlashImage").FirstChild!.NextSibling!.GetBoundingClientRect().Left;
        void CheckMathItems()
        {
            foreach (var (id, title, syntax) in new[] {
                ("SlashDisplayMath", "독립 수식", "$$"), ("SlashInlineMath", "인라인 수식", "$") })
            {
                var item = window.Get(id);
                var icon = item.FirstChild!;
                var label = icon.NextSibling!;
                var shortcut = label.NextSibling!;
                Eq((item.IsVisible, icon.TextContent, label.TextContent, shortcut.TextContent),
                    (true, "", title, syntax), $"{title} 내부 식별자 없이 항목명과 문법 표시");
                var bounds = label.GetBoundingClientRect();
                Eq(bounds.Left, titleLeft, $"{title} 이름을 다른 항목과 정렬");
                Eq(icon.FirstChild is { } glyph && glyph.GetBoundingClientRect().Right < bounds.Left &&
                    bounds.Right < shortcut.GetBoundingClientRect().Left, true, $"{title} 아이콘과 문법 사이에 이름 배치");
            }
        }
        CheckMathItems();
        window.TextInput("수식");
        CheckMathItems();
        window.KeyDown(PhysicalKey.Enter);
        dialog = Modal();
        dialog.Fill("SourceBox", @"\sum_{i=1}^n i");
        dialog.Click("ApplyButton");
        WaitForUi(() => !window.Model.Busy);
        Eq(surface.Editor.Current.IsMath, true, "슬래시 메뉴로 독립 수식 삽입");
        surface.Editor.Undo();
        Eq(surface.Editor.Doc.Text, "", "한 번에 슬래시 명령까지 취소");
        CheckSelection(window, name => Save(window, name));
        window.Close();
        WaitForUi(() => window.Window.IsClosed);
    }
}
