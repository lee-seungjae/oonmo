using System.IO.Compression;
using System.Text;
using AwAUI.Desktop;
using Oonmo;
using static Checks;

internal static class FormulaTests
{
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
        Eq(Inline(Markdown.Read("| 값 |\n| --- |\n| $a\\|b$ |")).Single(), "a|b", "표 안의 수식");
        var inside = new Editor(Markdown.Read("**앞 $a*b*c + [x](z) + `code`$ 뒤**"));
        Eq(inside.Doc.Text, "앞 \uFFFC 뒤", "수식 내부의 강조·링크·코드 격리");
        Eq(inside.Current.Content.Styles.All(s => s.Has(Mark.Bold)), true, "수식 바깥 서식 유지");
        Eq(Markdown.Write(Type("$a*b*c$").Doc), "$`a*b*c`$", "GitHub 강조와 충돌하지 않는 대체 문법");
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
            new(@"\sqrt{x}", DisplayMath: false)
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
        window.Click("ParagraphButton");
        window.Click("InlineMath");
        dialog = Modal();
        dialog.Fill("SourceBox", "x_1");
        dialog.Click("ApplyButton");
        WaitForUi(() => !window.Model.Busy);
        Eq(surface.Editor.Doc.Text, "앞\uFFFC뒤", "문단 메뉴로 삽입");
        surface.Editor.Undo();
        Eq(surface.Editor.Doc.Text, "앞뒤", "수식 삽입 취소");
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
        window.Close();
        WaitForUi(() => window.Window.IsClosed);
    }
}
