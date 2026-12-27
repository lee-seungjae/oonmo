using System.Diagnostics;
using AwAUI.Imaging;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Oonmo;

internal sealed class GifPlayback
{
    // DecodeAnimation에는 크기 제한 인수가 없다. 픽셀 버퍼와 프레임 목록을 만들기 전에
    // 색상표와 압축 데이터는 건너뛰고 화면 크기와 각 프레임의 경계만 검사한다.
    internal static void Inspect(ReadOnlySpan<byte> data)
    {
        static int PaletteBytes(byte flags) => (flags & 128) == 0 ? 0 : 3 << ((flags & 7) + 1);
        static InvalidDataException Invalid() => new("손상된 GIF입니다.");

        if (data.Length < 13) throw Invalid();
        int width = ReadUInt16LittleEndian(data[6..]), height = ReadUInt16LittleEndian(data[8..]);
        ImageStore.CheckSize(width, height);
        int pos = 13 + PaletteBytes(data[10]), frames = 0;
        while (pos < data.Length)
        {
            switch (data[pos++])
            {
                case 0x3B when frames > 0:
                    return;
                case 0x21:
                    pos++; // 확장 블록 종류
                    break;
                case 0x2C when pos + 9 <= data.Length:
                    int x = ReadUInt16LittleEndian(data[pos..]), y = ReadUInt16LittleEndian(data[(pos + 2)..]);
                    int w = ReadUInt16LittleEndian(data[(pos + 4)..]), h = ReadUInt16LittleEndian(data[(pos + 6)..]);
                    if (w == 0 || h == 0 || x + w > width || y + h > height) throw Invalid();
                    if (++frames > 1000 || frames > 1 && (long)width * height > 4_000_000)
                        throw new InvalidDataException("움직이는 GIF는 400만 픽셀, 1,000프레임까지 지원합니다.");
                    pos += 9 + PaletteBytes(data[pos + 8]) + 1; // 이미지 설명자, 지역 색상표, LZW 코드 크기
                    break;
                default:
                    throw Invalid();
            }
            while (pos < data.Length && data[pos] != 0) pos += 1 + data[pos];
            pos++;
        }
        throw Invalid();
    }

    internal readonly record struct Position(int Index, int Loop, TimeSpan Remaining);

    private readonly AnimatedImage animation;
    private readonly Stopwatch clock = new();
    private CancellationTokenSource? waiting;
    private bool running;
    private int loop;
    private TimeSpan deadline;
    internal int Index { get; private set; }

    internal GifPlayback(AnimatedImage animation, Position? resume)
    {
        this.animation = animation;
        if (resume is { } pos && pos.Index < animation.FrameCount)
        {
            Index = pos.Index;
            loop = pos.Loop;
            deadline = pos.Remaining;
        }
        else deadline = Delay(animation.Frames[0]);
    }

    private static TimeSpan Delay(AnimationFrame frame) =>
        frame.Duration > TimeSpan.Zero ? frame.Duration : TimeSpan.FromMilliseconds(100);

    internal Position Pause()
    {
        clock.Stop();
        waiting?.Cancel();
        var remaining = deadline - clock.Elapsed;
        return new(Index, loop, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
    }

    internal async Task Play(Action<Bitmap?> display)
    {
        clock.Start();
        // 화면에 바로 돌아와도 같은 합성기에서 두 프레임을 동시에 풀지 않는다.
        if (running) return;
        running = true;
        try
        {
            // 다음 프레임에 오류가 나도 그리는 도중에 레이아웃을 바꾸지 않는다.
            await Task.Yield();
            while (clock.IsRunning)
            {
                int next = (Index + 1) % animation.FrameCount;
                if (next == 0 && animation.LoopCount > 0 && loop + 1 >= animation.LoopCount) return;

                // 현재 그림을 표시하는 동안 다음 한 장만 준비한다. 합성 시간은 대기 시간에서 뺀다.
                Bitmap? bitmap;
                try { bitmap = await Task.Run(() => animation.RenderFrame(next)); }
                catch (Exception)
                {
                    // 뒤쪽 프레임의 압축 데이터가 손상된 경우에도 편집은 계속할 수 있다.
                    if (clock.IsRunning) display(null);
                    return;
                }
                try
                {
                    if (!clock.IsRunning) return;
                    var remaining = deadline - clock.Elapsed;
                    if (remaining > TimeSpan.Zero)
                    {
                        using var delay = new CancellationTokenSource();
                        waiting = delay;
                        try { await Task.Delay(remaining, delay.Token); }
                        catch (OperationCanceledException) { continue; }
                        finally { waiting = null; }
                    }
                    if (!clock.IsRunning) return;
                    if (next == 0) loop++;
                    Index = next;
                    deadline += Delay(animation.Frames[Index]);
                    display(bitmap);
                    bitmap = null;
                }
                finally { bitmap?.Dispose(); }
            }
        }
        finally
        {
            clock.Stop();
            running = false;
        }
    }
}
