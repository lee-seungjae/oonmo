using System.Text;
using System.Text.Json;
using AwAUI.Svg;

namespace Oonmo;

// 워커가 16px에서 잰 치수를 SVG와 함께 보관한다. 창 배율이 바뀌어도 TeX를 다시 변환하지 않는다.
internal sealed record FormulaPicture(SvgDocument Svg, float Width, float Height, float Baseline)
{
    internal static FormulaPicture Read(byte[] data)
    {
        using var doc = JsonDocument.Parse(data);
        var result = doc.RootElement;
        float width = result.GetProperty("width").GetSingle();
        float height = result.GetProperty("height").GetSingle();
        float baseline = result.GetProperty("baseline").GetSingle();
        if (!(width is > 0 and <= 4096 && height is > 0 and <= 4096 && Math.Abs(baseline) <= 4096))
            throw new InvalidDataException();
        var xml = result.GetProperty("svg").GetString() ?? throw new InvalidDataException();
        var svg = StaticSvg.Parse(StaticSvg.Sanitize(Encoding.UTF8.GetBytes(xml)));
        return new(svg, width, height, baseline);
    }

    internal Size Fit(float width, float em = 16)
    {
        float scale = Math.Min(em / 16, width / Width);
        return new(Width * scale, Height * scale);
    }

    // 위나 아래로 치우친 식도 줄 상자 안에 넣고 큰 식이 서로 맞닿지 않게 한다.
    internal (Size Size, float Offset, float Top) Inline(float width, float em)
    {
        var size = Fit(Math.Max(1, width - 4), em);
        float baseline = Baseline * size.Width / Width;
        float gap = size.Height > em * 1.5f ? em / 8 : 0;
        float top = gap + Math.Max(0, -baseline);
        float bottom = gap + Math.Max(0, baseline - size.Height);
        return (new(size.Width + 4, top + size.Height + bottom), top + baseline, top);
    }
}
