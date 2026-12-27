namespace Oonmo;

// 링크 편집과 마우스 안내, 실제 열기에서 같은 주소 규칙을 사용한다.
internal readonly record struct LinkAddress(Uri? Web = null, Uri? Mail = null, string? RelativePath = null, string? Anchor = null)
{
    internal static LinkAddress? Parse(string address)
    {
        if (PlainUrl.WebAddress(address) is { } uri) return new(Web: uri);
        if (PlainUrl.MailAddress(address) is { } mail) return new(Mail: mail);
        if (address.IndexOfAny(['<', '>']) >= 0 || address.Any(char.IsControl)) return null;
        // 파일 이름 안의 %23은 경로의 일부이므로 디코딩하기 전에 앵커를 분리한다.
        string? anchor = null;
        int hash = address.IndexOf('#');
        if (hash >= 0)
        {
            if (hash + 1 == address.Length) return null;
            anchor = Uri.UnescapeDataString(address[(hash + 1)..]);
            if (hash == 0) return new(Anchor: anchor);
            address = address[..hash];
        }

        // 디코딩한 뒤에도 절대 경로, 네트워크 경로와 다른 URI 스킴은 허용하지 않는다.
        if (address.Contains('?')) return null;
        string path = Uri.UnescapeDataString(address).Replace('\\', '/');
        if (path.StartsWith('/') || path.Contains(':') || path.Any(char.IsControl) ||
            !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;
        return new(RelativePath: path, Anchor: anchor);
    }
}
