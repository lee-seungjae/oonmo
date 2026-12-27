using Oonmo;
using static Checks;

internal static class ToolbarCommands
{
    internal static void Window()
    {
        var w = new MainWindow(new RemoteImageSource()) { CheckRecovery = false };
        var files = new TestDialogs();
        w.Model.Dialogs = files;
        w.Show();
        Editor Open(string text)
        {
            files.NextOpen = new MemoryFile("제주 여행.md", text);
            w.Model.LoadFixture();
            w.Surface.Focus();
            return w.Model.Editor;
        }
        void Save(string name)
        {
            if (Environment.GetEnvironmentVariable("OONMO_TOOLBAR_IMAGES") is not { } folder) return;
            using var frame = w.Capture();
            PngCodec.Save(frame, Path.Combine(folder, name + ".png"));
        }
        void Escape()
        {
            w.KeyDown(PhysicalKey.Escape);
            w.KeyUp(PhysicalKey.Escape);
        }
        void CheckShortcuts()
        {
            foreach (string id in new[] { "Link", "Image", "Table" })
            {
                var tool = w.Get(id + "Button");
                var item = w.Get(id + "Item");
                Eq((tool.AriaLabel, tool.IsDisabled, tool.HasClass("linked")),
                    (item.AriaLabel, item.IsDisabled, false), id + " 바로가기와 삽입 메뉴가 같은 동작을 안내");
            }
        }

        using var sample = new StreamReader(typeof(Checks).Assembly.GetManifestResourceStream("jeju.md")!);
        var editor = Open(sample.ReadToEnd());
        editor.Move(editor.Doc.Start(1));
        Save("toolbar");
        w.Click("InsertButton");
        Save("insert");
        CheckShortcuts();
        foreach (string id in new[] { "Footnote", "InlineMath", "DisplayMath", "Mermaid", "Rule", "Details", "Front" })
            Eq(w.Get(id + "Item").IsDisabled, false, id + " 삽입 가능");
        Escape();
        w.Click("ParagraphButton");
        Save("styles");
        Eq(w.Visible("InlineMathItem") || w.Visible("DisplayMathItem") || w.Visible("MermaidItem"), false, "문단 메뉴와 삽입 분리");
        w.Click("Alerts");
        Save("alerts");
        Eq(w.Visible("AlertQuote"), false, "새 알림에 일반 인용문 변환을 표시하지 않음");
        w.Click("AlertTip");
        Eq(editor.Current.Alert, AlertKind.Tip, "문단 스타일에서 알림 적용");
        w.Model.Undo();
        Eq(editor.Current.Alert, null, "알림 적용을 한 번에 취소");
        w.Click("InsertButton");
        w.Click("DetailsItem");
        Eq(editor.Current.Kind, Kind.Summary, "접기 제목 아래에 기존 문단 보존");
        w.Model.Undo();
        editor.Select(editor.Doc.Start(1), editor.Doc.Start(1) + 5);
        w.Click("InsertButton");
        Save("text");
        CheckShortcuts();
        Eq((w.Get("ImageItem").TextContent, w.Get("TableItem").TextContent), ("이미지로 교체", "표로 교체"), "선택 영역 교체 안내");
        var title = w.Get("LinkItem").FirstChild!.NextSibling!;
        Eq(title.GetBoundingClientRect().Right < title.NextSibling!.GetBoundingClientRect().Left,
            true, "선택한 글자에 링크를 적용할 때도 단축키와 간격 유지");
        Eq(w.Get("InlineMathItem").IsDisabled && w.Get("DetailsItem").IsDisabled, true, "선택한 글자에 삽입할 수 없는 항목");
        w.Click("LinkItem");
        Eq(w.Visible("LinkAddress") && !w.Visible("LinkLabel"), true, "선택한 글자에 링크 적용");
        Escape();
        w.Click("InsertButton");
        w.Click("TableItem");
        Eq(w.Get("SizeLabel").TextContent.StartsWith("표로 교체"), true, "표 크기 선택 중에도 교체임을 안내");
        Escape();
        editor.Move(editor.Doc.Start(1));
        w.Native.SetClientSize(new(640, 380));
        PumpUi();
        Save("narrow");
        w.Click("InsertButton");
        Save("narrow-menu");
        var menu = w.Get("Insert").GetBoundingClientRect();
        Eq(menu.Top >= w.Get("InsertButton").GetBoundingClientRect().Bottom && menu.Bottom < 380 && menu.Right <= 640 &&
            menu.Bottom > w.Get("FrontItem").GetBoundingClientRect().Bottom,
            true, "최소 창에서도 도구 모음 아래에 삽입 메뉴의 마지막 항목까지 표시");
        Escape();
        w.Native.SetClientSize(new(1040, 820));
        editor = Open("앞뒤");
        editor.Move(1);
        w.Click("InsertButton");
        Eq(w.Get("DetailsItem").IsDisabled, true, "접기는 문단 맨 앞에서만 삽입");
        Eq(w.Get("DetailsItem").TextContent.Contains("문단 맨 앞에서"), true, "접기 명령을 쓸 수 있는 위치 안내");
        w.Click("RuleItem");
        Eq((editor.Doc.Blocks[0].Text, editor.Doc.Blocks[1].Kind, editor.Doc.Blocks[2].Text),
            ("앞", Kind.Rule, "뒤"), "문단 중간에 구분선을 삽입해도 양쪽 글자가 남음");
        w.Model.Undo();
        Eq(editor.Doc.Text, "앞뒤", "구분선 삽입 한 번에 취소");
        editor = Open("| 항목 | 값 |\n| --- | --- |\n| 거리 | 3 km |");
        w.Click("InsertButton");
        CheckShortcuts();
        Eq((w.Get("TableItem").TextContent, w.Get("InlineMathItem").IsDisabled, w.Get("DisplayMathItem").IsDisabled,
            w.Get("MermaidItem").IsDisabled), ("표 편집", false, true, true), "표에서 인라인 수식만 삽입 가능");
        w.Click("TableItem");
        Eq(w.Visible("AddAbove"), true, "삽입 메뉴에서 표 편집");
        Escape();
        editor = Open("본문[^a]\n\n[^a]: $x$");
        editor.Move(editor.Doc.Text.Length);
        w.Click("InsertButton");
        Eq((w.Get("InlineMathItem").IsDisabled, w.Get("DisplayMathItem").IsDisabled),
            (true, true), "각주에서는 두 수식 삽입 명령 모두 비활성화");
        Escape();
        w.Close();
    }
}
