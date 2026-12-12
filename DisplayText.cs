using System.Globalization;
using System.Text;
using Duxel.App;
using Duxel.Core;
using Duxel.Platform.Windows;

namespace DiskCanopy;

internal static class DisplayText
{
    private static readonly DuxelFontOptions Fonts = new();
    private static readonly Dictionary<Rune, bool> Coverage = [];

    // DirectText rejects a whole line when one character is missing. Only escape
    // unsupported code points in labels, never change the path sent to the OS.
    internal static string Safe(string value)
    {
        StringBuilder? result = null;
        int index = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (rune.Value is >= 32 and <= 126 || Supported(rune))
                result?.Append(rune);
            else
            {
                result ??= new StringBuilder(value[..index]);
                result.Append($"[U+{rune.Value:X4}]");
            }
            index += rune.Utf16SequenceLength;
        }
        return result?.ToString() ?? value;
    }

    // Duxel keeps edit positions in the original UTF-16 string. Replace whole
    // text elements so a missing glyph never splits a surrogate pair or a mark.
    internal static IReadOnlyList<UiTextDisplayEdit> EditorGlyphs(string source)
    {
        if (source.AsSpan().IndexOfAnyExceptInRange(' ', '~') < 0) return [];
        List<UiTextDisplayEdit>? edits = null;
        for (int offset = 0; offset < source.Length;)
        {
            int length = StringInfo.GetNextTextElementLength(source.AsSpan(offset));
            if (length != 1 || source[offset] is < ' ' or > '~')
            {
                var original = source.Substring(offset, length);
                var replacement = Safe(original);
                if (original != replacement) (edits ??= []).Add(new(offset, length, replacement));
            }
            offset += length;
        }
        return edits ?? [];
    }

    private static bool Supported(Rune code)
    {
        if (Coverage.TryGetValue(code, out bool supported)) return supported;
        try
        {
            var request = new PlatformTextMeasureRequest(Fonts.PrimaryFontPath, Fonts.SecondaryFontPath, code.ToString(), 14);
            supported = !Rune.IsControl(code) && WindowsPlatformTextBackend.Instance.TryLayout(request, out _);
        }
        catch (NotSupportedException e) when (e.Message.StartsWith("No selected font contains U+", StringComparison.Ordinal))
        {
            supported = false;
        }
        Coverage.Add(code, supported);
        return supported;
    }
}
