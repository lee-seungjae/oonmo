namespace Oonmo;

// 단축키 표시는 한곳에서 정한다. 맥은 ⌥⇧⌘ 순서로 기호만 쓰고, 나머지는 Ctrl+Shift+키 순서로 쓴다.
internal static class ShortcutLabel
{
    internal static string Primary(string key, bool shift = false, bool alt = false) =>
        Format(key, shift, alt, OperatingSystem.IsMacOS());

    internal static string Format(string key, bool shift, bool alt, bool mac) => mac
        ? $"{(alt ? "⌥" : "")}{(shift ? "⇧" : "")}⌘{key}"
        : $"Ctrl+{(alt ? "Alt+" : "")}{(shift ? "Shift+" : "")}{key}";

    // 바꾸기 열기는 맥에서만 키 자체가 다르다(⌥⌘F). 나머지는 Ctrl+H다.
    internal static string Replace => OperatingSystem.IsMacOS() ? Primary("F", alt: true) : Primary("H");
}
