using System.Globalization;
using System.Text;

namespace RhythmBmsViewer.Core.Parsers;

/// <summary>
/// Sixtar Gate: STARTRAIL의 SXGTBIN_* 텍스트 에셋을 복호화한다.
/// 알고리즘 (Lyrebird.Encrypter 실측):
///   RemovePrettyPrint(\r/\n) -> BoxInvert(8) -> Trim('F') -> DecodeAscii('X') -> InvertString
/// </summary>
public static class LyrebirdDecrypter
{
    private const int BoxSize = 8;

    public static bool LooksEncrypted(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var head = text.AsSpan(0, Math.Min(text.Length, 40));
        return !head.Contains("#MKV::", StringComparison.Ordinal)
            && !head.Contains("#BPM", StringComparison.Ordinal)
            && head.Contains('X');
    }

    public static string Decrypt(string raw) => Decrypt(raw, maxCode: 127);

    /// <summary>곡 표처럼 한글·일본어가 든 글을 푼다. 채보는 ASCII만 받는 <see cref="Decrypt(string)"/>를 쓴다.</summary>
    public static string DecryptUnicode(string raw) => Decrypt(raw, maxCode: char.MaxValue);

    private static string Decrypt(string raw, int maxCode)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;

        var trimmed = raw.TrimStart('\uFEFF');
        var noNl = trimmed.Replace("\r", "", StringComparison.Ordinal)
                          .Replace("\n", "", StringComparison.Ordinal);

        var boxed = BoxInvert(noNl, BoxSize).Trim('F');
        var ascii = DecodeCharCodes(boxed, maxCode);
        var chars = ascii.ToCharArray();
        Array.Reverse(chars);
        return new string(chars);
    }

    private static string BoxInvert(string s, int k)
    {
        int chunks = s.Length / k;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < chunks; i++)
        {
            int start = i * k;
            for (int j = k - 1; j >= 0; j--)
                sb.Append(s[start + j]);
        }
        int remStart = chunks * k;
        if (remStart < s.Length)
            sb.Append(s, remStart, s.Length - remStart);
        return sb.ToString();
    }

    private static string DecodeCharCodes(string s, int maxCode)
    {
        var sb = new StringBuilder(s.Length / 3);
        int start = 0;
        for (int i = 0; i <= s.Length; i++)
        {
            if (i == s.Length || s[i] == 'X')
            {
                if (i > start && int.TryParse(s.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture, out int code) && code > 0 && code <= maxCode)
                    sb.Append((char)code);
                start = i + 1;
            }
        }
        return sb.ToString();
    }
}
