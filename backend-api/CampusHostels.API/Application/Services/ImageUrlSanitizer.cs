namespace CampusHostels.API.Application.Services;

/// <summary>Cleans the list of image addresses a manager submits for a property or unit.</summary>
public static class ImageUrlSanitizer
{
    public const int MaxImages = 10;
    private const int MaxLength = 500;

    /// <summary>
    /// Trims, de-duplicates and caps the list. Only site-relative paths and http(s) addresses are kept, so
    /// values such as <c>javascript:</c> URLs can never end up in an <c>&lt;img src&gt;</c>.
    /// </summary>
    public static List<string> Clean(IEnumerable<string?>? urls)
    {
        var cleaned = new List<string>();
        if (urls is null) return cleaned;

        foreach (var raw in urls)
        {
            var url = raw?.Trim();
            if (string.IsNullOrEmpty(url) || url.Length > MaxLength) continue;

            var isRelative = url.StartsWith('/') && !url.StartsWith("//");
            var isHttp = Uri.TryCreate(url, UriKind.Absolute, out var parsed)
                         && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);
            if (!isRelative && !isHttp) continue;
            if (cleaned.Contains(url, StringComparer.Ordinal)) continue;

            cleaned.Add(url);
            if (cleaned.Count == MaxImages) break;
        }

        return cleaned;
    }
}
