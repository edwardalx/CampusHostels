using System.Text;

namespace CampusHostels.API.Application.Services;

/// <summary>
/// Validates and normalises the public contact numbers of a property to international format
/// (+&lt;country code&gt;&lt;number&gt;) so the website can build tel: and wa.me links from them.
/// Local Ghana numbers (e.g. 024 123 4567) are converted to +233.
/// </summary>
public static class PropertyContactNormalizer
{
    private const string GhanaCountryCode = "233";

    /// <summary>Returns true when the value is empty (cleared) or a valid number; <paramref name="normalized"/> is null when empty.</summary>
    public static bool TryNormalize(string? raw, out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(raw)) return true;

        var trimmed = raw.Trim();
        var hasPlus = trimmed.StartsWith('+');
        var digits = new StringBuilder();
        foreach (var ch in trimmed)
        {
            if (char.IsAsciiDigit(ch)) digits.Append(ch);
            else if (ch is ' ' or '-' or '(' or ')' or '.' or '+') continue;
            else return false;
        }

        var number = digits.ToString();
        if (!hasPlus && number.StartsWith("00")) number = number[2..];
        else if (!hasPlus && number.StartsWith('0')) number = GhanaCountryCode + number[1..];
        else if (!hasPlus && number.Length == 9) number = GhanaCountryCode + number; // 241234567 without the leading 0

        // E.164 allows at most 15 digits; anything under 9 is not a usable mobile number.
        if (number.Length is < 9 or > 15) return false;

        normalized = "+" + number;
        return true;
    }
}
