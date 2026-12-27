using Oonmo;
using static Checks;
using Tone = Oonmo.CodeHighlight.Tone;

internal static class CodeHighlighting
{
    private const string Python = "# 인사말\ndef greet(name):\n    return \"안녕하세요, \" + name";
    private const string Fence = "~~~Py title=example.py\n" + Python + "\n~~~";

    internal static void Model()
    {
        foreach (var group in new[]
        {
            "python py", "javascript js", "typescript ts", "cpp c c++", "c# cs csharp cake", "f# fs fsharp",
            "java", "json", "xml xaml axml", "html htm", "css", "sql", "yaml yml", "bash sh shell",
            "markdown md", "php php3 php4 php5", "powershell ps1 pwsh posh", "vb.net vb vbnet visualbasic",
            "haskell hs", "fortran", "matlab m mat", "koka kk kki", "asax", "ashx", "aspx",
            "aspx(c#) aspx-cs aspx(cs)", "aspx(vb.net) aspx-vb"
        })
        {
            var names = group.Split(' ');
            foreach (string name in names)
                Eq(CodeHighlight.Resolve(name.ToUpperInvariant())?.Id, names[0], "언어 이름과 별칭 " + name);
        }

        void Check(string raw, params (string Part, Tone Expected)[] tokens)
        {
            var doc = Markdown.Read(raw);
            var block = doc.Blocks.Single();
            var colors = CodeHighlight.Analyze(block);
            Eq(colors.Length, block.Text.Length, "원문과 강조 범위의 UTF-16 길이 " + block.Language);
            int index = 0;
            foreach (var (part, expected) in tokens)
            {
                index = block.Text.IndexOf(part, index, StringComparison.Ordinal);
                if (index < 0) throw new Exception("예제에 없는 구문 " + part);
                Eq(colors[index], expected, block.Language + " 색상 " + part);
                Eq(colors.Skip(index).Take(part.Length).All(c => c == expected), true, "구문 전체에 적용 " + part);
                index += part.Length;
            }
            Eq(Markdown.Write(doc), raw, "강조 후 원문 보존 " + block.Language);
        }

        Check(Fence, ("# 인사말", Tone.Comment), ("def", Tone.Keyword), ("greet", Tone.Plain),
            ("return", Tone.Keyword), ("\"안녕하세요, \"", Tone.String));
        Check("~~~YML\n---\n제목: '문자 # 그대로'\nitems:\n  - count: 23\n    test: false # 설명\n~~~",
            ("제목", Tone.Constant), ("'문자 # 그대로'", Tone.String), ("items", Tone.Constant),
            ("count", Tone.Constant), ("23", Tone.Constant), ("test", Tone.Constant), ("false", Tone.Constant),
            ("# 설명", Tone.Comment));
        Check("~~~sh\n#!/bin/bash\nname='한글'\nif test -n \"$name\"; then\n  echo \"안녕 $name 👋\" | cat # 끝\nfi\n~~~",
            ("#!/bin/bash", Tone.Comment), ("name", Tone.Constant), ("'한글'", Tone.String),
            ("if", Tone.Keyword), ("test", Tone.Function), ("$name", Tone.Constant), ("then", Tone.Keyword),
            ("echo", Tone.Function), ("안녕 ", Tone.String), ("$name", Tone.Constant), (" 👋", Tone.String),
            ("cat", Tone.Function), ("# 끝", Tone.Comment), ("fi", Tone.Keyword));
        Check("~~~bash\necho '$a' $# abc#def $HOME\n~~~", ("echo", Tone.Function), ("'$a'", Tone.String),
            ("$#", Tone.Constant), ("abc#def", Tone.Plain), ("$HOME", Tone.Constant));
        Check("~~~json\n{\"ok\": true, \"text\": \"한글\"}\n~~~", ("ok", Tone.Constant), ("한글", Tone.String));
        Check("~~~cs\npublic class A {\n\t// 주석\n\n}\n~~~", ("public", Tone.Keyword), ("// 주석", Tone.Comment));
        foreach (string info in new[] { "", "nosuchlanguage", "text", "mermaid" })
        {
            var block = Markdown.Read($"~~~{info}\ndef x\n~~~").Blocks.Single();
            Eq(CodeHighlight.Analyze(block).Length, 0, "일반 구문 강조 생략 " + info);
            Eq(block.IsMermaid, info == "mermaid", "Mermaid 구분 유지");
        }
    }

    internal static void Window(MainWindow window, Action<string> open)
    {
        var surface = window.Surface;
        int at = Python.IndexOf("return", StringComparison.Ordinal);
        bool RedKeyword()
        {
            using var frame = window.Capture();
            var rect = surface.GetTextBounds(at, 6);
            var start = ToWindow(surface, rect.TopLeft);
            double scale = window.Native.RenderScale;
            for (int y = (int)(start.Y * scale); y < (start.Y + rect.Height) * scale; y++)
                for (int x = (int)(start.X * scale); x < (start.X + rect.Width) * scale; x++)
                {
                    var c = frame.GetPixel(x, y);
                    if (c.R > c.G + 0.3 && c.R > c.B + 0.3) return true;
                }
            return false;
        }

        open("");
        foreach (char c in "```python") window.TextInput(c.ToString());
        window.KeyDown(PhysicalKey.Enter);
        window.KeyUp(PhysicalKey.Enter);
        window.TextInput(Python);
        Eq((surface.Editor.Current.Language, surface.Editor.Current.Text), ("python", Python),
            "펜스 단축키 뒤에 입력한 첫 줄부터 코드로 표시");
        Eq(RedKeyword(), true, "직접 입력한 언어의 구문 강조를 즉시 표시");

        open(Fence);
        var editor = surface.Editor;
        Eq(RedKeyword(), true, "본문에 Python 키워드 색상 표시");
        Eq((window.Model.Dirty, editor.CanUndo), (false, false), "강조로 문서 상태를 바꾸지 않음");
        editor.Select(at + 6, at);
        Eq(editor.SelectedText, "return", "한글과 개행 뒤의 역방향 선택");
        window.TextInput("result");
        Eq(RedKeyword(), false, "편집하면 키워드 색상 해제");
        // 편집한 블록은 기존 저장 규칙에 따라 백틱 펜스를 쓴다.
        Eq(Markdown.Write(editor.Doc), Fence.Replace("~~~", "```").Replace("return", "result"),
            "언어와 추가 정보, 들여쓰기 보존");
        window.Model.Undo();
        editor.Move(0);
        Eq(RedKeyword(), true, "실행 취소 후 키워드 색상 복원");
        open(Fence.Replace("Py title=example.py", "unknown"));
        Eq(RedKeyword(), false, "미지원 언어는 평문으로 표시");
        window.Click("LanguageButton");
        window.TextInput("py");
        window.Click("LanguageOption0");
        Eq(RedKeyword(), true, "도구 모음에서 언어를 바꾸면 즉시 구문 강조 적용");
        window.Model.Undo();
        Eq(RedKeyword(), false, "언어 변경을 취소하면 이전 색상 복원");
        surface.Editor.Move(at);
        window.TextInput("x");
        Eq(surface.Editor.Current.Text, Python.Insert(at, "x"), "미지원 언어의 코드도 편집 가능");
    }
}
