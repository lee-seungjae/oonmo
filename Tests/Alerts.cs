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
        void Key(PhysicalKey key)
        {
            w.KeyDown(key);
            w.KeyUp(key);
        }
        var kinds = Enum.GetValues<AlertKind>();
        bool AllAlerts() => kinds.All(k => w.Visible("Slash" + k)) && !w.Visible("SlashAlerts");
        w.Surface.Focus();
        w.TextInput("/");
        Eq(w.Visible("SlashAlerts") && !kinds.Any(k => w.Visible("Slash" + k)), true, "기본 목록에 알림 한 행만 표시");
        var title = w.Get("SlashAlerts").FirstChild!.NextSibling!;
        Eq((title.TextContent, title.NextSibling == null), ("알림 ›", true), "펼침 표시는 단축 문법 칸을 비우고 항목명 옆에 배치");
        foreach (var kind in kinds)
        {
            w.Click("SlashAlerts");
            Eq((AllAlerts(), w.Visible("SlashCode"), model.Editor.Doc.Text), (true, false, "/"),
                "본문을 바꾸지 않고 알림 다섯 종류만 펼침");
            w.Click("Slash" + kind);
            Eq(model.Editor.Current.Alert, kind, "마우스로 알림 선택");
            model.Undo();
            Eq((model.Dirty, model.Editor.CanUndo), (false, false), "하위 메뉴에서 삽입한 알림을 한 번에 취소");
            w.TextInput("/");
        }
        w.Click("SlashAlerts");
        Key(PhysicalKey.Escape);
        Eq((w.Visible("SlashMenu"), model.Editor.Doc.Text), (false, "/"), "알림 목록에서 Esc는 입력을 남기고 메뉴 닫기");

        files.NextOpen = new MemoryFile("알림.md", "본문");
        model.LoadFixture();
        w.Surface.Focus();
        w.TextInput("/");
        w.Click("SlashAlerts");
        w.Native.SetClientSize(new(640, 380));
        Key(PhysicalKey.ArrowLeft);
        var group = w.Get("SlashAlerts");
        Eq((group.HasClass("linked"), model.Editor.Doc.Text), (true, "/본문"), "왼쪽 키로 알림 행에 복귀");
        Eq(w.Get("SlashMenu").GetBoundingClientRect().Contains(Center(group)), true, "좁은 창에서도 복귀한 행이 보임");
        Key(PhysicalKey.ArrowRight);
        Eq(AllAlerts() && w.Get("SlashNote").HasClass("linked"), true, "오른쪽 키로 열면 첫 번째 알림 선택");
        Eq((model.Editor.Doc.Text, model.Editor.Caret), ("/본문", 1), "하위 메뉴를 열어도 본문과 커서 위치 유지");
        Key(PhysicalKey.ArrowLeft);
        Eq(w.Get("SlashAlerts").HasClass("linked"), true, "오른쪽 키로 연 뒤에도 왼쪽 키로 알림 행에 복귀");
        Key(PhysicalKey.ArrowDown);
        Eq(w.Get("SlashCode").HasClass("linked"), true, "알림 행을 한 번에 지나감");
        Key(PhysicalKey.ArrowUp);
        Key(PhysicalKey.Enter);
        Eq(AllAlerts() && w.Get("SlashNote").HasClass("linked"), true, "Enter로 열면 첫 번째 알림 선택");
        Key(PhysicalKey.ArrowUp);
        Key(PhysicalKey.Enter);
        Eq(model.Editor.Current.Alert, AlertKind.Caution, "좁은 창에서 키보드로 마지막 알림 선택");

        model.Blank();
        w.TextInput("/");
        Key(PhysicalKey.ArrowRight);
        Eq((w.Visible("SlashMenu"), model.Editor.Doc.Text), (false, "/"), "일반 항목에서 오른쪽 키는 메뉴만 닫음");
        model.Blank();
        w.TextInput("/alert");
        Eq(AllAlerts(), true, "영어로 다섯 종류 찾기");
        Key(PhysicalKey.ArrowRight);
        Eq((w.Visible("SlashMenu"), model.Editor.Doc.Text), (false, "/alert"), "검색 결과에서 오른쪽 키로 알림을 적용하지 않음");
        model.Blank();
        w.TextInput("/경고");
        Key(PhysicalKey.Enter);
        Eq(model.Editor.Current.Alert, AlertKind.Warning, "한글로 검색한 종류는 바로 적용");
        files.NextOpen = new MemoryFile("목록.md", "- 목록");
        model.LoadFixture();
        w.TextInput("/");
        Eq(w.Visible("SlashAlerts"), false, "알림을 삽입할 수 없는 목록에서는 알림 행 숨김");
        w.TextInput("tip");
        Eq(w.Visible("SlashTip"), false, "검색으로도 삽입할 수 없는 알림 숨김");

        foreach (var kind in kinds)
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
        Eq(AllAlerts(), true, "한글로 다섯 종류 찾기");
        w.Click("SlashTip");
        Eq((model.Editor.Current.Alert, model.Editor.Doc.Text), ((AlertKind?)AlertKind.Tip, ""), "빈 알림에서 입력 대기");
        files.NextSave = new MemoryFile("빈 팁.md", "");
        model.Save();
        files.NextOpen = files.NextSave;
        model.LoadFixture();
        Eq((model.Editor.Current.Alert, model.Editor.Doc.Text), ((AlertKind?)AlertKind.Tip, ""), "빈 팁을 저장하고 다시 열어도 입력 대기");
        w.Surface.Focus();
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

        var numbered = new MemoryFile("번호 목록.md", "> [!NOTE]\n> 가");
        files.NextOpen = numbered;
        model.LoadFixture();
        w.Surface.Focus();
        model.Editor.Select(0, 1);
        Key(PhysicalKey.Backspace);
        foreach (char c in "2. 둘째") w.TextInput(c.ToString());
        model.Save();
        files.NextOpen = numbered;
        model.LoadFixture();
        Eq((model.Editor.Current.Alert, model.Editor.Current.Kind, model.Editor.Current.Number, model.Editor.Doc.Text),
            ((AlertKind?)AlertKind.Note, Kind.Number, 2, "둘째"), "알림 첫 줄에 입력한 2번 목록을 저장하고 다시 열기");

        files.NextOpen = new MemoryFile("구분선.md", "---");
        model.LoadFixture();
        w.Click("ParagraphButton");
        Eq(w.Get("Alerts").IsDisabled, true, "구분선에서는 문단 스타일의 알림 명령 비활성화");
        Key(PhysicalKey.Escape);
        files.NextOpen = new MemoryFile("인용.md", "> ---\n>\n> 다음 문단");
        model.LoadFixture();
        model.Editor.Move(model.Editor.Doc.Start(1));
        w.Click("ParagraphButton");
        Eq(w.Get("Alerts").IsDisabled, true, "구분선으로 시작한 인용의 뒤 문단에서도 알림 명령 비활성화");
        Key(PhysicalKey.Escape);
        w.TextInput("/");
        Eq((w.Visible("SlashMenu"), w.Visible("SlashAlerts")), (true, false), "다른 슬래시 명령은 유지하고 알림은 숨김");
        w.TextInput("경고");
        Eq(w.Visible("SlashWarning"), false, "인용의 뒤 문단에서도 알림 종류를 검색해 우회할 수 없음");
        model.Blank();
        w.Close();
    }

    internal static void Model()
    {
        foreach (var (raw, row, leaf) in new[]
        {
            ("본문[^1]\n\n[^1]: 설명", 1, Kind.Footnote),
            ("---", 0, Kind.Rule),
            ("[글][ref]\n\n[ref]: https://example.org", 1, Kind.Definition),
            ("> ---\n>\n> 다음 문단", 1, Kind.Body),
            ("> [^1]: 설명\n>\n> 다음 문단", 1, Kind.Body),
            ("> [ref]: https://example.org\n>\n> 다음 문단", 1, Kind.Body)
        })
        {
            var doc = Markdown.ReadFile(raw);
            var editor = new Editor(doc);
            editor.Move(doc.Start(row));
            Eq(editor.Current.Leaf, leaf, "알림 적용 대상 확인 " + raw);
            Eq(editor.CanSetAlert, false, "새 알림을 만들 수 없는 블록 " + raw);
            editor.SetAlert(row, AlertKind.Warning);
            Eq((editor.Doc, editor.CanUndo), (doc, false), "직접 호출해도 문서와 실행 취소 기록 유지 " + raw);
            Eq(Markdown.Write(editor.Doc), raw, "알림 변환을 거부한 원문 보존 " + raw);
        }

        foreach (var kind in Enum.GetValues<AlertKind>())
        {
            string header = $"> [!{kind.ToString().ToUpperInvariant()}]\n";
            var cleared = new Editor(Markdown.ReadFile(header + "> 가"));
            cleared.Select(0, 1);
            cleared.Delete(true);
            string empty = Markdown.Write(cleared.Doc);
            Eq(empty, header + "> &nbsp;", "마지막 글자를 지운 알림의 빈 본문 보존");
            var resumed = new Editor(Markdown.ReadFile(empty));
            Eq((resumed.Current.Alert, resumed.Doc.Text), ((AlertKind?)kind, ""), "빈 알림의 종류와 본문 복원");
            Eq(Markdown.Write(resumed.Doc), empty, "재저장해도 빈 본문 표기는 하나만 유지");
            resumed.Insert("나");
            Eq(Markdown.Write(resumed.Doc), header + "> 나", "다시 입력하면 빈 본문 표기 제거");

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
            "> [!NOTE]", "> [!TIP]\n>", "> [!NOTE]\n> ", "> [!TIP] 같은 줄\n> 다음", "> [!other]\n> 내용",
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
            "> [!NOTE]\n> 1. 첫째", "> [!NOTE]\n> 2. 평문", "> [!NOTE]\n> - 2. 안쪽",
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

        foreach (var (header, list) in new[]
        {
            ("> [!WARNING]\n", "> - 첫째\n> - 둘째"),
            ("> [!tip]  \r\n", "> 1. 첫째\r\n> 2. 둘째"),
            ("> [!NOTE]\n", "> + 첫째\n>   - 자식"),
            ("> [!IMPORTANT]\n", "> * 첫째")
        })
        {
            var editList = new Editor(Markdown.ReadFile(header + list));
            editList.Select(0, 2);
            editList.Delete(true);
            string savedList = header + ">" + editList.Doc.NewLine + list.Replace("첫째", "");
            Eq(Markdown.Write(editList.Doc), savedList, "알림 표식과 비운 첫 항목 사이에 빈 인용 줄 추가");
            var readList = Markdown.Read(savedList);
            Eq(readList.Blocks.Select(b => (b.Alert, b.Kind, b.Depth, b.Text)).SequenceEqual(
                editList.Doc.Blocks.Select(b => (b.Alert, b.Kind, b.Depth, b.Text))), true, "알림과 목록 구조 복원");
            Eq(Markdown.Write(readList), savedList, "다시 저장해도 빈 인용 줄은 하나만 유지");
            editList.SetSourceMode(true);
            Eq(editList.Row, 2, "소스 모드에서 빈 인용 줄 다음의 첫 항목으로 이동");
            editList.SetSourceMode(false);
            editList.Undo();
            Eq(Markdown.Write(editList.Doc), header + list, "삭제 취소 시 원래 알림과 목록 복원");
        }
        // #170. 알림 표식에 바로 이어지는 번호 목록은 1부터 시작할 때만 문단을 끊는다.
        foreach (string item in new[] { "2. 둘째", "0. 시작", "2) 둘째", "2. [ ] 할 일", "2) [x] 완료", "2. " })
        {
            var editor = new Editor(Markdown.ReadFile("> [!tip]  \r\n> 가"));
            editor.Select(0, 1);
            editor.Delete(true);
            foreach (char c in item) editor.Insert(c.ToString());
            string savedList = Markdown.Write(editor.Doc);
            Eq(savedList, "> [!tip]  \r\n>\r\n> " + item, $"알림 표식과 첫 번호 사이에 빈 인용 줄 추가 {item}");
            var read = Markdown.ReadFile(savedList);
            var first = read.Blocks.Single();
            Eq((first.Alert, first.Marker, first.Text), (editor.Current.Alert, editor.Current.Marker, editor.Current.Text),
                $"알림과 첫 번호, 구분자, 체크 상태 복원 {item}");
            Eq(Markdown.Write(read), savedList, "다시 저장해도 빈 인용 줄은 하나만 유지");
            editor.SetSourceMode(true);
            Eq(editor.Row, 2, "소스 모드에서 빈 인용 줄 다음의 번호 항목으로 이동");
            editor.SetSourceMode(false);
            Eq(editor.Current.Marker, first.Marker, "본문 모드로 돌아와도 첫 번호 유지");
        }

        var rule = new Editor(Markdown.Read("> [!NOTE]\n>\n> ---"));
        Eq(rule.CanSetAlert, true, "구분선으로 시작하는 기존 알림은 종류 변경 가능");
        rule.SetAlert(0, AlertKind.Tip);
        Eq(Markdown.Write(rule.Doc), "> [!TIP]\n>\n> ---", "구분선 위의 빈 줄을 유지해 밑줄 제목 방지");
        rule.SetAlert(0, null);
        Eq(Markdown.Write(rule.Doc), "> ---", "구분선으로 시작하는 기존 알림을 일반 인용으로 전환");

        var quote = new Editor(Markdown.Read("> 본문\n>\n> ---"));
        quote.SetAlert(0, AlertKind.Warning);
        var readQuote = Markdown.ReadFile(Markdown.Write(quote.Doc));
        Eq((readQuote.Blocks[0].Alert, readQuote.Blocks[1].Kind), ((AlertKind?)AlertKind.Warning, Kind.Rule),
            "본문 뒤의 구분선은 알림 변환과 재열기 후에도 유지");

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
