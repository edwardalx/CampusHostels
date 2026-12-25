using System;
using System.Net;
using System.Text.RegularExpressions;

namespace CampusHostels.API.Application.Services;

public static class EmailTextFormatter
{
    public static string ToPlainText(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var withLinks = Regex.Replace(
            html,
            @"<a\s+[^>]*href\s*=\s*""([^""]*)""[^>]*>(.*?)</a>",
            match =>
            {
                var url = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
                var label = WebUtility.HtmlDecode(Regex.Replace(match.Groups[2].Value, "<[^>]+>", string.Empty)).Trim();
                if (string.IsNullOrWhiteSpace(url))
                {
                    return label;
                }

                return string.IsNullOrWhiteSpace(label) || string.Equals(label, url, StringComparison.OrdinalIgnoreCase)
                    ? url
                    : $"{label}: {url}";
            },
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

        withLinks = Regex.Replace(withLinks, @"</td>\s*<td[^>]*>", ": ", RegexOptions.IgnoreCase);
        withLinks = Regex.Replace(withLinks, @"<(br\s*/?|/p|/tr|/h[1-6]|/div)\b[^>]*>", "\n", RegexOptions.IgnoreCase);

        var text = Regex.Replace(withLinks, "<[^>]+>", string.Empty);
        text = WebUtility.HtmlDecode(text).Replace("\r\n", "\n").Replace('\r', '\n');
        text = Regex.Replace(text, @"[ \t]+\n", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");

        return text.Trim();
    }
}
