using System.Diagnostics;
using System.Text;
using Oonmo;
using static Checks;

static class ImagePlayback
{
    private const string Svg = """
        <svg xmlns="http://www.w3.org/2000/svg" width="96" height="48">
          <title>구성도</title><rect width="96" height="48" fill="#00ff00"/>
        </svg>
        """;

    // 빨강과 파랑 두 프레임의 지연 시간 단위는 1/100초다. 반복 확장이 없으면 한 번만 재생한다.
    private const string Header = "47494638396101000100800000FF00000000FF";
    private const string Blue = "21F90404190000002C00000000010001000002024C0100";
    private static byte[] Gif(int? repeat = null, int delay = 8) => Convert.FromHexString(
        Header + (repeat == null ? "" : $"21FF0B4E45545343415045322E300301{repeat:X2}0000") +
        $"21F90404{delay:X2}0000002C0000000001000100000202440100" + Blue + "3B");

    public static void Model() => Task.Run(Playback).GetAwaiter().GetResult();

    private static async Task Playback()
    {
        async Task Reject(string name, byte[] data)
        {
            try
            {
                using var bitmap = await ImageStore.Load(new("오류", name) { Data = [.. data] }, null);
            }
            catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException)
            {
                Eq(true, true, name + " 거부");
                return;
            }
            throw new Exception(name + " 거부 실패");
        }
        await Reject("script.svg", "<svg><script>1</script></svg>"u8.ToArray());
        await Reject("embed.svg", "<svg><image href='https://example.org/sample.png'/></svg>"u8.ToArray());
        await Reject("external.svg", "<svg><rect fill='url(file:///tmp/other)'/></svg>"u8.ToArray());
        await Reject("dtd.svg", "<!DOCTYPE svg><svg/>"u8.ToArray());
        await Reject("large.svg", "<svg width='4097' height='1'/>"u8.ToArray());
        await Reject("broken.gif", Gif()[..^3]);
        await Reject("many.gif", Convert.FromHexString(Header + string.Concat(Enumerable.Repeat(Blue, 1001)) + "3B"));
        var large = Gif();
        large[6] = large[8] = 0;
        large[7] = large[9] = 8;
        await Reject("large.gif", large);
        var outside = Gif();
        outside[28] = 1;
        await Reject("outside.gif", outside);

        var (first, _, playback) = await ImageStore.LoadForDisplay(
            new("움직임", "demo.gif") { Data = [.. Gif(1)] }, null, default, null);
        using (first) Eq(first.GetPixel(0, 0), Color.FromRgb(255, 0, 0), "첫 프레임");
        var ticks = Stopwatch.StartNew();
        var frames = new List<(Color Color, long Time)>();
        await playback!.Play(bitmap =>
        {
            using (bitmap) frames.Add((bitmap!.GetPixel(0, 0), ticks.ElapsedMilliseconds));
        }).WaitAsync(TimeSpan.FromSeconds(5));
        Eq(frames.Count, 3, "최초 재생 뒤 한 번 반복");
        Eq(frames.Select(f => f.Color).SequenceEqual([Color.FromRgb(0, 0, 255), Color.FromRgb(255, 0, 0),
            Color.FromRgb(0, 0, 255)]), true, "반복 경계에서 프레임 순서 유지");
        Eq(frames[0].Time >= 70 && frames[1].Time >= 320 && frames[2].Time >= 400, true, "80ms와 250ms 지연 누적");
    }

    public static void Window(DesktopApplicationLifetime lifetime)
    {
        var root = Directory.CreateTempSubdirectory("Oonmo-Playback-");
        var server = new RemoteImages.Server((_, _) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Gif(0, delay: 20))
        }));
        var window = new MainWindow(new RemoteImageSource(handler: server));
        var surface = window.Surface;
        var model = window.Model;
        var dialogs = new TestDialogs();
        model.Dialogs = dialogs;
        window.Show();
        void Wait() => WaitForUi(() => !model.Busy);
        void Draw() { using (window.Capture()) { } }
        Rect Box(int at) => surface.GetTextBounds(at, 1);
        Color Pixel(int at)
        {
            using var frame = window.Capture();
            var point = ToWindow(surface, Box(at).Center);
            return frame.GetPixel((int)(point.X * window.Native.RenderScale), (int)(point.Y * window.Native.RenderScale));
        }
        StorageFile Source(string name, byte[] data)
        {
            var path = Path.Combine(root.FullName, name);
            File.WriteAllBytes(path, data);
            var file = window.Native.StorageProvider!.TryGetFileFromPathAsync(path);
            WaitForUi(() => file.IsCompleted);
            return file.Result!;
        }
        MemoryFile FileFor(string name, string text = "") => new(name, text, Path.Combine(root.FullName, name));
        var svg = Encoding.UTF8.GetBytes(Svg);
        var gif = Gif(delay: 100);
        void Verify(string folder)
        {
            var assets = Path.Combine(root.FullName, folder + ".assets");
            Eq(File.ReadAllBytes(Path.Combine(assets, "diagram.SVG")).SequenceEqual(svg), true, folder + " SVG 원문 보존");
            Eq(File.ReadAllBytes(Path.Combine(assets, "demo.gif")).SequenceEqual(gif), true, folder + " GIF 원본 보존");
        }
        try
        {
            Wait();
            model.DropImages([Source("diagram.SVG", svg), Source("demo.gif", gif)], 0);
            Wait();
            dialogs.NextSave = FileFor("guide.md");
            model.SaveDocument(true);
            Wait();
            Verify("guide");
            dialogs.NextOpen = dialogs.NextSave;
            model.LoadFixture();
            Wait();
            Draw();
            WaitForUi(() => Box(0).Size == new Size(96, 48));
            Eq(Pixel(0), Color.FromRgb(0, 255, 0), "다시 연 문서의 로컬 SVG");
            dialogs.NextSave = FileFor("copy.md");
            model.SaveDocument(true);
            Wait();
            Verify("copy");
            var saved = Encoding.UTF8.GetString(dialogs.NextSave.ReadAllBytes());
            Eq(saved.Contains("copy.assets/diagram.SVG") && saved.Contains("copy.assets/demo.gif"), true, "사본의 상대 경로");

            const string raw = """
                <img src="guide.assets/demo.gif" alt="설명" width="48">

                <img src="guide.assets/demo.gif" alt="다른 설명" width="24">

                <img src="guide.assets/diagram.SVG" alt="구성도" width="192">
                """;
            dialogs.NextOpen = FileFor("guide.md", raw + string.Concat(Enumerable.Repeat("\n\n본문", 80)));
            model.LoadFixture();
            Wait();
            Draw();
            int second = model.Editor.Doc.Start(1), third = model.Editor.Doc.Start(2);
            WaitForUi(() => Box(0).Size == new Size(48, 48) && Box(third).Size == new Size(192, 96));
            Eq(Pixel(third), Color.FromRgb(0, 255, 0), "로컬 SVG 확대와 종횡비");
            var red = Color.FromRgb(255, 0, 0);
            var blue = Color.FromRgb(0, 0, 255);
            Eq((Pixel(0), Pixel(second)), (red, red), "크기가 다른 같은 GIF의 첫 프레임");
            surface.ScrollOffset = surface.ScrollMaximum;
            Draw();
            var time = Stopwatch.StartNew();
            WaitForUi(() => time.ElapsedMilliseconds > 1100);
            surface.ScrollOffset = 0;
            WaitForUi(() => Pixel(0) == red);
            Eq(Pixel(second), red, "화면 밖에 있는 동안 재생 정지");
            WaitForUi(() => Pixel(0) == blue);
            Eq(Pixel(second), blue, "다시 보이면 같은 프레임으로 재생");
            surface.ScrollOffset = surface.ScrollMaximum;
            Draw();
            surface.ScrollOffset = 0;
            Color restored = default;
            WaitForUi(() => (restored = Pixel(0)) == red || restored == blue);
            Eq(restored, blue, "멀리 스크롤했다가 돌아와도 마지막 프레임 유지");
            Eq((model.Dirty, model.Editor.CanUndo), (false, false), "재생은 편집 기록을 남기지 않음");

            dialogs.NextOpen = FileFor("remote.md", """<img src="https://example.org/demo.gif" alt="외부" width="48">""");
            model.LoadFixture();
            Wait();
            Draw();
            Eq(server.Count, 0, "외부 로딩을 켜기 전에는 GIF를 요청하지 않음");
            model.LoadRemoteImages = true;
            Draw();
            WaitForUi(() => Box(0).Size == new Size(48, 48) && Pixel(0) == blue);
            WaitForUi(() => Pixel(0) == red);
            Eq(server.Count, 1, "무한 반복 GIF는 다시 내려받지 않음");
            model.LoadRemoteImages = false;
            Draw();
            Eq(Box(0).Size != new Size(48, 48), true, "자동 로딩을 끄면 재생 중인 외부 GIF 해제");

            // 첫 프레임과 블록 길이는 정상이고 두 번째 프레임의 압축 데이터만 손상됐다.
            var damaged = Gif();
            damaged[^4] = damaged[^3] = 0xff;
            File.WriteAllBytes(Path.Combine(root.FullName, "bad.gif"), damaged);
            File.WriteAllText(Path.Combine(root.FullName, "bad.svg"), "<svg><script/></svg>");
            dialogs.NextOpen = FileFor("bad.md", "![손상](bad.gif)\n\n![차단](bad.svg)");
            model.LoadFixture();
            Wait();
            Draw();
            WaitForUi(() => Box(0).Height > 62 && Box(model.Editor.Doc.Start(1)).Height > 62);
            model.Editor.Insert("계속");
            Eq(model.Editor.Doc.PlainText.Contains("계속"), true, "대체 표시 후 편집");
            model.Blank();
            Wait();
        }
        finally
        {
            window.Close();
            PumpUi();
            lifetime.MainWindow!.Activate();
            ((MainWindow)lifetime.MainWindow.Content!).Surface.Focus();
            root.Delete(true);
        }
    }
}
