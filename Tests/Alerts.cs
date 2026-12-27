using System.IO.Compression;
using Oonmo;
using static Checks;

internal static class Alerts
{
    internal static void Window()
    {
        var w = new MainWindow(new RemoteImageSource()) { CheckRecovery = false };
        var model = w.Model;
        var files = new TestDialogs();
        model.Dialogs = files;
        w.Show();
        w.Native.SetClientSize(new(640, 380));
        void Key(PhysicalKey key)
        {
            w.KeyDown(key);
            w.KeyUp(key);
        }
        foreach (var kind in Enum.GetValues<AlertKind>())
        {
            files.NextOpen = new MemoryFile("알림.md", "**설정** 확인");
            model.LoadFixture();
            w.Surface.Focus();
            w.TextInput("/" + kind.ToString().ToLowerInvariant());
            Eq(w.Visible("Slash" + kind), true, "영문 이름으로 알림 검색");
            Key(PhysicalKey.Enter);
            var editor = model.Editor;
            Eq(editor.Current.Alert, kind, "키보드로 알림 선택");
            Eq(Markdown.Write(editor.Doc), $"> [!{kind.ToString().ToUpperInvariant()}]\n> **설정** 확인",
                "기존 문단과 서식을 유지하고 첫 줄에 표식 삽입");
            using var frame = w.Capture();
            var block = w.Surface.GetBlockBounds(0);
            var bar = ToWindow(w.Surface, new Point(block.Left - 18, block.Top - 28));
            Eq(frame.GetPixel((int)bar.X, (int)bar.Y), AlertStyle.For(kind).Ink, "알림 제목 옆 색상 막대");
            model.Undo();
            Eq((model.Dirty, editor.CanUndo, editor.Doc.Text), (false, false, "설정 확인"), "삽입 한 번에 취소");
        }

        model.Blank();
        w.Surface.Focus();
        w.TextInput("/알림");
        Eq(Enum.GetValues<AlertKind>().All(k => w.Visible("Slash" + k)), true, "한글로 다섯 종류 찾기");
        w.Click("SlashTip");
        Eq((model.Editor.Current.Alert, model.Editor.Doc.Text), ((AlertKind?)AlertKind.Tip, ""), "빈 알림에서 입력 대기");
        w.TextInput("첫째");
        Key(PhysicalKey.Enter);
        w.TextInput("둘째");
        w.Surface.Focus();
        var body = w.Surface.GetBlockBounds(0);
        void ClickTitle()
        {
            var title = ToWindow(w.Surface, new Point(body.Left + 30, body.Top - 28));
            w.MouseMove(title);
            Eq(w.Surface.Cursor, "pointer", "알림 제목 위의 손 모양 포인터");
            w.MouseDown(title);
            w.MouseUp(title);
            Eq(w.Visible("AlertMenu"), true, "제목을 클릭해 종류 변경 메뉴 열기");
            Eq(w.Get("AlertMenu").GetBoundingClientRect().Bottom <= 380, true, "최소 높이에서도 메뉴 전체 표시");
        }
        ClickTitle();
        Eq(w.Get("AlertTip").HasClass("linked"), true, "현재 알림 강조");
        Key(PhysicalKey.Escape);
        Eq((w.Visible("AlertMenu"), w.Surface.IsFocused), (false, true), "취소 후 본문으로 복귀");
        ClickTitle();
        w.Click("AlertImportant");
        Eq(Markdown.Write(model.Editor.Doc), "> [!IMPORTANT]\n> 첫째\n>\n> 둘째", "알림 전체 종류 변경");
        model.Undo();
        Eq(model.Editor.Current.Alert, AlertKind.Tip, "종류 변경 취소");
        model.Editor.Move(0);
        w.TextInput("/주의");
        Key(PhysicalKey.Enter);
        Eq(model.Editor.Current.Alert, AlertKind.Caution, "블록 메뉴로 기존 알림 종류 변경");
        ClickTitle();
        w.Click("AlertQuote");
        Eq(Markdown.Write(model.Editor.Doc), "> 첫째\n>\n> 둘째", "제목 메뉴로 일반 인용문 전환");
        model.Blank();
        w.Close();
    }

    internal static void Model()
    {
        foreach (var kind in Enum.GetValues<AlertKind>())
        {
            string header = $"> [!{kind.ToString().ToUpperInvariant()}]\n";
            const string body = "> 설치 전 **버전** 확인\n>\n> 두 번째 문단";
            var e = new Editor(Markdown.Read(header + body));
            Eq(e.Doc.Text, "설치 전 버전 확인\n두 번째 문단", "알림 표식은 본문에서 제외");
            Eq(e.Doc.Blocks.All(b => b.Alert == kind), true, "여러 문단에 같은 알림 속성");
            Eq(e.Current.Content.Styles[5].Has(Mark.Bold), true, "첫 줄 인라인 서식");
            Eq(Markdown.Write(e.Doc), header + body, "표식 단독 줄과 인용 원문 유지");
            e.Move(e.Doc.Start(1));
            e.SetAlert(e.Row, null);
            Eq(Markdown.Write(e.Doc), body, "뒤 문단에서 전체 알림을 일반 인용으로 변환");
            e.SetAlert(e.Row, kind);
            Eq(Markdown.Write(e.Doc), header + body, "전체 인용을 알림으로 변환");
            e.Select(0, 2);
            e.Toggle(Mark.Italic);
            var reopened = Markdown.Read(Markdown.Write(e.Doc));
            Eq(reopened.Blocks[0].Alert, kind, "알림 종류 재열기");
            Eq(reopened.Blocks[0].Content.Styles[0].Has(Mark.Italic), true, "알림 본문 서식 편집");
            e.Undo();
            e.Select(0, e.Doc.Text.Length);
            var copy = new Editor(Markdown.Read(""));
            copy.Paste(e.CopySelection());
            Eq(Markdown.Write(copy.Doc), header + body, "알림 전체 복사와 붙여넣기");
        }

        foreach (string raw in new[]
        {
            "> [!NOTE]", "> [!TIP]\n>", "> [!TIP] 같은 줄\n> 다음", "> [!other]\n> 내용",
            "> 평범한 인용\n> [!TIP]\n> 내용", "> [!NOTE]\n> ---", "> `[!NOTE]`\n> 내용",
            "- > [!TIP]\n  > 내용", "> > [!TIP]\n> > 내용", "    > [!TIP]\n    > 코드",
            "```md\n> [!WARNING]\n> 내용\n```", "<details>\n<summary>제목</summary>\n\n> [!NOTE]\n> 내용\n\n</details>"
        })
        {
            var doc = Markdown.Read(raw);
            Eq(doc.Blocks.All(b => b.Alert == null), true, "알림이 아닌 경우 " + raw);
            Eq(Markdown.Write(doc), raw, "일반 인용과 예제의 원문 보존");
        }

        foreach (string raw in new[]
        {
            "> [!cAuTiOn]  \r\n> Caution\r\n", "> [!NOTE]\n>\n> 한 문단", "> [!NOTE]\n> - 가\n> - 나",
            "> [!NOTE]\n> | 열 |\n> | --- |\n> | 값 |", "> [!TIP]\n> ```\n> 코드\n> ```",
            "> [!NOTE]\n> > 인용", "> [!NOTE]\n> 본문\n> [!TIP]\n> 하나의 알림", "> [!TIP]\n그대로"
        })
        {
            var doc = Markdown.Read(raw);
            Eq(doc.Blocks.Count(b => b.AlertStart != null), 1, "본문 구조와 무관하게 알림 한 개");
            Eq(Markdown.Write(doc), raw, "알림 공백, 대소문자, 줄바꿈 유지");
        }

        foreach (string parent in new[] { "- 항목", "> 인용" })
        {
            var nested = new Editor(Markdown.Read(parent));
            nested.Move(nested.Doc.Text.Length);
            nested.Paste("> [!TIP]\n> **강조**");
            var read = Markdown.Read(Markdown.Write(nested.Doc));
            Eq(read.Blocks.Last().Alert, null, "중첩된 알림은 일반 인용으로 표시");
            Eq(read.Blocks.Last().Text, "[!TIP] 강조", "중첩할 때 종류 표식을 평문으로 보존");
            Eq(read.Blocks.Last().Content.Styles[^1].Has(Mark.Bold), true, "중첩한 인용의 서식 보존");
            Eq((nested.Doc.Text, nested.Caret), (read.Text, read.Text.Length), "붙여넣기 이후 표시 글자와 캐럿");
        }
        var lazy = new Editor(Markdown.Read("> [!TIP]\n계속"));
        lazy.SetAlert(0, null);
        Eq(Markdown.Write(lazy.Doc), "> 계속", "인용 기호를 생략한 줄도 일반 인용으로 유지");
        var rule = new Editor(Markdown.Read("> [!NOTE]\n>\n> ---"));
        rule.SetAlert(0, AlertKind.Tip);
        Eq(Markdown.Write(rule.Doc), "> [!TIP]\n>\n> ---", "구분선 위의 빈 줄을 유지해 밑줄 제목 방지");

        const string sample = "> [!note]\r\n> NOTE\r\n\r\n> [!TIP]\r\n> 둘";
        var edit = new Editor(Markdown.ReadFile(sample));
        edit.SetSourceMode(true);
        Eq(edit.Caret, edit.Doc.Text.IndexOf("NOTE", StringComparison.Ordinal), "소스에서 표식 다음의 본문으로 이동");
        edit.SetSourceMode(false);
        edit.Move(4);
        edit.Insert("!");
        edit.SetAlert(0, AlertKind.Warning);
        var saved = sample.Replace("[!note]", "[!WARNING]").Replace("NOTE", "NOTE!");
        Eq(Markdown.Write(edit.Doc), saved, "종류와 본문 수정 후에도 인접 알림 분리");
        edit.Undo();
        Eq(Markdown.Write(edit.Doc), sample.Replace("NOTE", "NOTE!"), "종류만 실행 취소");
        edit.Redo();
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true)) RecoveryFormat.Write(zip, edit.Doc);
        using var archive = new ZipArchive(data, ZipArchiveMode.Read);
        Eq(Markdown.Write(RecoveryFormat.Read(archive)), saved, "복구한 알림의 종류와 본문");
    }
}
