namespace Oonmo;

internal static class DocumentWindowLayout
{
    private const float Step = 32;

    // 창 위치는 바깥 테두리 기준이고 크기는 본문 영역 기준이다.
    // Windows에서 제목 표시줄을 통합하면 좌우와 아래쪽에만 기본 테두리가 남는다.
    private static Rect Available(Rect work) => OperatingSystem.IsWindows()
        ? new(work.X, work.Y, work.Width - 16, work.Height - 8) : work;

    // 창이 있는 화면의 작업 영역. 화면을 모르면 null이다.
    internal static Rect? WorkArea(Window window) =>
        window.CurrentScreen is { } screen ? Available(screen.WorkingArea) : null;

    private static Size Fit(Window window, Size size, Rect area)
    {
        if (window.MinWidth > area.Width) window.MinWidth = area.Width;
        if (window.MinHeight > area.Height) window.MinHeight = area.Height;
        return new(Math.Clamp(size.Width, (float)(window.MinWidth ?? 0), area.Width),
            Math.Clamp(size.Height, (float)(window.MinHeight ?? 0), area.Height));
    }

    internal static void Restore(Window window, WindowPlacement saved, Screens screens)
    {
        var bounds = new Rect(saved.Position.X, saved.Position.Y, saved.Size.Width, saved.Size.Height);
        var screen = screens.Primary;
        float largest = 0;
        foreach (var candidate in screens.All)
        {
            var overlap = candidate.WorkingArea.Intersect(bounds);
            float area = overlap.Width * overlap.Height;
            if (area <= largest) continue;
            largest = area;
            screen = candidate;
        }
        if (screen == null) return;
        var work = Available(screen.WorkingArea);
        if (work.Width <= 0 || work.Height <= 0) return;

        var size = Fit(window, saved.Size, work);
        // 원래 화면이 사라졌으면 주 화면 중앙에, 일부만 벗어났으면 가장 가까운 위치에 둔다.
        var position = largest == 0
            ? new Point(work.Left + (work.Width - size.Width) / 2, work.Top + (work.Height - size.Height) / 2)
            : new Point(Math.Clamp(bounds.X, work.Left, work.Left + (work.Width - size.Width)),
                Math.Clamp(bounds.Y, work.Top, work.Top + (work.Height - size.Height)));
        window.ApplyPlacement(new(position, size, saved.State));
    }

    internal static void PlaceNext(Window source, Window next)
    {
        if (source.CurrentScreen is not { } screen) return;
        var area = Available(screen.WorkingArea);
        if (area.Width <= 0 || area.Height <= 0) return;

        bool normal = source.WindowState == WindowState.Normal;
        var origin = normal ? source.Position : area.TopLeft;
        var size = Fit(next, normal ? source.ClientSize : next.ClientSize, area);
        float x = Math.Max(area.Left, origin.X + Step);
        float y = Math.Max(area.Top, origin.Y + Step);
        if (x + size.Width > area.Right || y + size.Height > area.Bottom)
        {
            x = area.Left;
            y = area.Top;
            // 왼쪽 가장자리에서 되감으면 이전 창의 제목까지 가릴 수 있다.
            float offset = Math.Min(Step, area.Width / 4);
            if (Math.Abs(origin.X - x) < offset / 2)
            {
                x += offset;
                size = Fit(next, size, new(x, y, area.Width - offset, area.Height));
            }
        }
        next.ApplyPlacement(new(new(x, y), size, WindowState.Normal));
    }
}
