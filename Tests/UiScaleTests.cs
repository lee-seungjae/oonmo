using Oonmo;
using static Checks;

internal static class UiScaleTests
{
    internal static void Model()
    {
        string folder = Path.Combine(Path.GetTempPath(), "oonmo-ui-scale-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "ui-scale");
        try
        {
            UiScale.Configure(path);
            Eq(UiScale.Current, 1d, "저장된 배율이 없으면 100%");
            UiScale.Step(1);
            Eq(UiScale.Current, 1.1d, "한 단계 확대");
            UiScale.Step(-1);
            Eq(UiScale.Current, 1d, "한 단계 축소");
            UiScale.Wheel(-30);
            Eq(UiScale.Current, 1d, "작은 휠 델타는 모아 둠");
            UiScale.Wheel(-30);
            Eq(UiScale.Current, 1.1d, "모인 휠 델타로 확대");
            UiScale.Wheel(120);
            Eq(UiScale.Current, 0.9d, "아래로 두 칸 굴리면 두 단계 축소");
            UiScale.Set(10);
            Eq(UiScale.Current, 3d, "최대 배율 300%");
            UiScale.Step(1);
            Eq(UiScale.Current, 3d, "최대 배율에서 더 확대되지 않음");
            UiScale.Set(0.1);
            Eq(UiScale.Current, 0.5d, "최소 배율 50%");
            UiScale.Set(1.5);
            Eq(File.ReadAllText(path), "1.5", "배율을 설정 파일에 저장");
            UiScale.Configure(path);
            Eq(UiScale.Current, 1.5d, "다시 읽으면 저장된 배율 유지");
            File.WriteAllText(path, "깨진 값");
            UiScale.Configure(path);
            Eq(UiScale.Current, 1d, "깨진 설정값은 100%로");
        }
        finally
        {
            UiScale.Configure(null);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    internal static void Window(MainWindow window, KeyModifiers ctrl, DesktopApplicationLifetime lifetime)
    {
        string folder = Path.Combine(Path.GetTempPath(), "oonmo-ui-scale-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "ui-scale");
        try
        {
            UiScale.Configure(path);
            window.Model.Blank();
            window.TextInput("가나다라마");
            window.Surface.Editor.Move(2);
            PumpUi();
            bool dirty = window.Model.Dirty;
            Eq(window.Get("ZoomLabel").TextContent, "100%", "상태 표시줄에 현재 배율 표시");

            window.KeyDown(PhysicalKey.Equal, ctrl);
            Eq((UiScale.Current, window.Host.ContentScale), (1.1d, 1.1d), "Ctrl+=로 UI 전체 확대");
            Eq(window.Get("ZoomLabel").TextContent, "110%", "확대 후 배율 표시 갱신");
            window.KeyDown(PhysicalKey.Equal, ctrl | KeyModifiers.Shift);
            Eq(UiScale.Current, 1.25d, "Ctrl++로도 확대");
            window.KeyDown(PhysicalKey.Minus, ctrl);
            Eq(UiScale.Current, 1.1d, "Ctrl+-로 축소");
            window.KeyDown(PhysicalKey.Digit0, ctrl);
            Eq(UiScale.Current, 1d, "Ctrl+0으로 기본 크기 복귀");
            Eq((window.Surface.Editor.Doc.Text, window.Surface.Editor.Caret, window.Model.Dirty),
                ("가나다라마", 2, dirty), "배율 변경이 문서와 캐럿과 저장 상태를 바꾸지 않음");

            var center = Center(window.Get("Editor"));
            window.Wheel(center, -100, 0, ctrl);
            WaitForUi(() => UiScale.Current == 1.1d);
            Eq(UiScale.Current, 1.1d, "편집기 위 Ctrl+휠로 확대");
            Eq(window.Surface.ScrollOffset, 0f, "배율 휠은 문서를 스크롤하지 않음");
            window.Wheel(center, 100, 0, ctrl);
            WaitForUi(() => UiScale.Current == 1d);
            Eq(UiScale.Current, 1d, "편집기 위 Ctrl+휠 아래로 축소");

            UiScale.Set(1.5);
            PumpUi();
            Eq(window.Host.ContentScale, 1.5d, "설정한 배율이 창에 적용");
            Eq(Math.Abs(window.Surface.Bounds.Width - window.Window.ClientSize.Width / 1.5f) < 2, true,
                "확대하면 논리 화면 너비가 줄어듦");
            Eq(File.ReadAllText(path), "1.5", "창에서 바꾼 배율도 저장");
            // 확대한 상태에서도 보이는 글자를 누르면 그 위치로 캐럿이 간다.
            var text = window.Surface.GetTextBounds(0, 1);
            var point = window.Host.ContentToWindow(ToWindow(window.Surface, text.Center));
            window.MouseDown(point);
            window.MouseUp(point);
            Eq(window.Surface.Editor.Caret <= 1, true, "확대 상태에서 클릭 위치와 캐럿 일치");
            window.Model.Undo();
            PumpUi();
            Eq(window.Surface.Editor.Doc.Text, "", "배율 변경은 실행 취소 기록에 남지 않음");

            var other = new MainWindow(new RemoteImageSource()) { CheckRecovery = false };
            other.Show();
            Eq(other.Host.ContentScale, 1.5d, "새 창도 같은 배율로 열림");
            UiScale.Reset();
            PumpUi();
            Eq((window.Host.ContentScale, other.Host.ContentScale), (1d, 1d), "배율 변경이 모든 창에 동기화");
            other.Close();

            window.Model.Edit(() => window.Model.SetDocument(null,
                Markdown.Read(string.Join("\n\n", Enumerable.Range(1, 80).Select(i => $"문단 {i}")))));
            window.Surface.Editor.Move(window.Surface.Length);
            PumpUi();
            Eq(window.Surface.ScrollOffset > 0, true, "긴 문서 끝으로 이동하면 스크롤됨");
            UiScale.Set(1.5);
            PumpUi();
            var caret = window.Surface.GetCaretRect();
            Eq(caret.Top >= 0 && caret.Bottom <= window.Surface.Bounds.Height, true,
                "확대해도 캐럿이 화면 안에 유지됨");
            Minimum(window, lifetime, path);
        }
        finally
        {
            UiScale.Configure(null);
            PumpUi();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    // 최소 창 크기도 배율에 비례해야 확대해도 상단 버튼이 잘리지 않는다.
    private static void Minimum(MainWindow window, DesktopApplicationLifetime lifetime, string path)
    {
        var screens = (HeadlessScreens)lifetime.PlatformBackend!.Screens!;
        var original = screens.All.ToArray();
        var entrySize = window.Window.ClientSize;
        var entryPosition = window.Window.Position;
        var big = new Screen("큰 화면", new(0, 0, 2560, 1440), new(0, 0, 2560, 1400), 1, true);
        bool MinIs(WindowView view, double width, double height) =>
            view.Window.MinWidth == width && view.Window.MinHeight == height;
        try
        {
            screens.SetScreens([big]);
            UiScale.Reset();
            PumpUi();
            window.Window.Position = new(2000, 1000);
            window.Native.SetClientSize(new(640, 380));
            PumpUi();
            Eq(MinIs(window, 640, 380), true, "100%에서 최소 크기 640x380");

            UiScale.Set(1.5);
            PumpUi();
            Eq(MinIs(window, 960, 570), true, "150%에서 최소 크기도 1.5배");
            Eq(window.Window.ClientSize, new Size(960, 570), "확대하면 최소 크기까지 창이 함께 커짐");
            float areaWidth = 2560 - (OperatingSystem.IsWindows() ? 16 : 0);
            float areaHeight = 1400 - (OperatingSystem.IsWindows() ? 8 : 0);
            Eq(window.Window.Position, new Point(areaWidth - 960, areaHeight - 570),
                "커진 창이 작업 영역 안에 들어오게 위치 조정");

            UiScale.Set(0.5);
            PumpUi();
            Eq(MinIs(window, 320, 190), true, "50%에서 최소 크기도 절반");
            Eq(window.Window.ClientSize, new Size(960, 570), "축소해도 창 크기를 강제로 줄이지 않음");

            UiScale.Set(3);
            PumpUi();
            Eq(MinIs(window, 1920, 1140), true, "300%에서 최소 크기도 3배");
            Eq(window.Window.ClientSize, new Size(1920, 1140), "300%에서도 최소 크기까지 창이 커짐");

            // 최소 크기가 작업 영역보다 크면 작업 영역까지로 제한한다.
            screens.SetScreens([new Screen("작은 화면", new(0, 0, 1280, 720), new(0, 0, 1280, 680), 1, true)]);
            UiScale.Set(2.5);
            PumpUi();
            Eq(MinIs(window, 1280, 680), true, "작은 화면에서는 최소 크기가 작업 영역으로 제한됨");

            // 저장된 배율로 시작하면 최소 크기와 초기 창 크기에 바로 반영된다.
            screens.SetScreens([big]);
            UiScale.Reset();
            PumpUi();
            File.WriteAllText(path, "1.5");
            UiScale.Configure(path);
            PumpUi();
            var fresh = new MainWindow(new RemoteImageSource()) { CheckRecovery = false };
            Eq(MinIs(fresh, 960, 570), true, "저장된 배율로 열면 최소 크기에 반영");
            fresh.Show();
            Eq(fresh.Window.ClientSize, new Size(1560, 1230), "저장된 배율로 열면 초기 창 크기도 비례");
            fresh.Close();

            var dialog = new DiscardDialog();
            dialog.Show();
            Eq(MinIs(dialog, 525, 216), true, "대화상자 최소 크기도 배율에 비례");
            Eq(dialog.Window.ClientSize, new Size(570, 216), "대화상자 초기 크기도 배율에 비례");
            dialog.Close();
        }
        finally
        {
            screens.SetScreens(original);
            UiScale.Reset();
            PumpUi();
            window.Native.SetClientSize(entrySize);
            window.Window.Position = entryPosition;
            PumpUi();
        }
    }
}
