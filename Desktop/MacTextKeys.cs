namespace Oonmo;

// 맥 본문 키 규칙. ⌥는 단어·문단, ⌘는 줄·문서, ⌃는 맥 텍스트 입력 기본 키다.
internal enum MacTextKey
{
    None,
    LineStart, LineEnd, DocumentStart, DocumentEnd, ParagraphStart, ParagraphEnd,
    WordLeft, WordRight, CharLeft, CharRight, LineUp, LineDown,
    WordDeleteBackward, WordDeleteForward, LineDeleteBackward, LineDeleteForward,
    CharDeleteBackward, CharDeleteForward, KillLineEnd
}

internal static class MacTextKeys
{
    internal static MacTextKey Classify(PhysicalKey key, KeyModifiers modifiers, out bool extend)
    {
        extend = modifiers.HasFlag(KeyModifiers.Shift);
        bool alt = modifiers.HasFlag(KeyModifiers.Alt);
        bool control = modifiers.HasFlag(KeyModifiers.Control);
        bool meta = modifiers.HasFlag(KeyModifiers.Meta);
        if (control && !alt && !meta && !extend)
            return key switch
            {
                PhysicalKey.KeyA => MacTextKey.LineStart,
                PhysicalKey.KeyE => MacTextKey.LineEnd,
                PhysicalKey.KeyF => MacTextKey.CharRight,
                PhysicalKey.KeyB => MacTextKey.CharLeft,
                PhysicalKey.KeyN => MacTextKey.LineDown,
                PhysicalKey.KeyP => MacTextKey.LineUp,
                PhysicalKey.KeyD => MacTextKey.CharDeleteForward,
                PhysicalKey.KeyH => MacTextKey.CharDeleteBackward,
                PhysicalKey.KeyK => MacTextKey.KillLineEnd,
                _ => MacTextKey.None
            };
        if (meta && !alt && !control)
            return key switch
            {
                PhysicalKey.ArrowLeft => MacTextKey.LineStart,
                PhysicalKey.ArrowRight => MacTextKey.LineEnd,
                PhysicalKey.ArrowUp => MacTextKey.DocumentStart,
                PhysicalKey.ArrowDown => MacTextKey.DocumentEnd,
                PhysicalKey.Backspace => MacTextKey.LineDeleteBackward,
                PhysicalKey.Delete => MacTextKey.LineDeleteForward,
                _ => MacTextKey.None
            };
        if (alt && !meta && !control)
            return key switch
            {
                PhysicalKey.ArrowLeft => MacTextKey.WordLeft,
                PhysicalKey.ArrowRight => MacTextKey.WordRight,
                PhysicalKey.ArrowUp => MacTextKey.ParagraphStart,
                PhysicalKey.ArrowDown => MacTextKey.ParagraphEnd,
                PhysicalKey.Backspace => MacTextKey.WordDeleteBackward,
                PhysicalKey.Delete => MacTextKey.WordDeleteForward,
                _ => MacTextKey.None
            };
        return MacTextKey.None;
    }
}
