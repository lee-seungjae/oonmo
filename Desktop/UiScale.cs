using System.Globalization;

namespace Oonmo;

// 화면 배율은 모든 창이 공유한다. 문서 내용이나 편집 기록과는 무관한 표시 설정이다.
internal static class UiScale
{
    // 브라우저와 비슷한 단계로 오간다. 핀치처럼 연속으로 바꾸면 단계 사이의 값도 허용한다.
    private static readonly double[] Steps =
        [0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3];
    private static string? preference;
    private static double wheelRemainder;

    internal static double Current { get; private set; } = 1;
    internal static event Action<double>? Changed;
    internal static string Label => $"{Math.Round(Current * 100)}%";

    internal static string? UserPreferencePath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        return string.IsNullOrEmpty(root) ? null : Path.Combine(root, "Oonmo", "ui-scale");
    }

    // 저장 위치를 정하고 이전 배율을 읽는다. 위치가 없으면 저장하지 않는다.
    internal static void Configure(string? path)
    {
        preference = path;
        double loaded = 1;
        if (path != null)
        {
            try
            {
                if (double.TryParse(File.ReadAllText(path), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double value))
                    loaded = Normalize(value);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        wheelRemainder = 0;
        if (loaded != Current)
        {
            Current = loaded;
            Changed?.Invoke(Current);
        }
    }

    internal static double Normalize(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, Steps[0], Steps[^1]) : 1;

    internal static void Set(double value)
    {
        double next = Normalize(value);
        if (next == Current) return;
        Current = next;
        Save();
        Changed?.Invoke(Current);
    }

    internal static void Step(int direction)
    {
        wheelRemainder = 0;
        StepCore(direction);
    }

    private static void StepCore(int direction)
    {
        double next = direction > 0
            ? Steps.FirstOrDefault(step => step > Current + 0.001, Steps[^1])
            : Steps.LastOrDefault(step => step < Current - 0.001, Steps[0]);
        Set(next);
    }

    internal static void Reset() => Set(1);

    // 휠 한 칸이 한 단계가 되도록 작은 델타는 모아 둔다. 위로 굴리면 확대한다.
    internal static void Wheel(float deltaY)
    {
        if (!float.IsFinite(deltaY) || deltaY == 0) return;
        // 방향이 바뀌면 이전 잔량은 버린다. 한 칸 올리고 한 칸 내리면 제자리로 돌아와야 한다.
        if (Math.Sign(deltaY) != Math.Sign(wheelRemainder)) wheelRemainder = 0;
        wheelRemainder += deltaY;
        while (wheelRemainder <= -60 && Current < Steps[^1])
        {
            wheelRemainder += 60;
            StepCore(1);
        }
        while (wheelRemainder >= 60 && Current > Steps[0])
        {
            wheelRemainder -= 60;
            StepCore(-1);
        }
        if (Current is <= 0.5 or >= 3) wheelRemainder = 0;
    }

    internal static bool ZoomModifier(KeyModifiers modifiers) =>
        modifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control) &&
        !modifiers.HasFlag(KeyModifiers.Alt) && !modifiers.HasFlag(KeyModifiers.AltGraph);

    // Windows·Linux는 Ctrl, macOS는 Safari처럼 Cmd를 쓴다.
    internal static bool TryKey(KeyEvent e)
    {
        if (!ZoomModifier(e.Modifiers)) return false;
        bool shift = e.Modifiers.HasFlag(KeyModifiers.Shift);
        if (e.PhysicalKey is PhysicalKey.Equal or PhysicalKey.NumpadAdd || e.Key is "+" or "=")
            Step(1);
        else if (!shift && (e.PhysicalKey is PhysicalKey.Minus or PhysicalKey.NumpadSubtract || e.Key == "-"))
            Step(-1);
        else if (!shift && (e.PhysicalKey is PhysicalKey.Digit0 or PhysicalKey.Numpad0 || e.Key == "0"))
            Reset();
        else return false;
        return true;
    }

    private static void Save()
    {
        if (preference == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preference)!);
            File.WriteAllText(preference, Current.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"화면 배율을 저장할 수 없습니다. {e.Message}");
        }
    }
}
