using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading.Tasks;

namespace CampusHostels.API.Application.Services;

public static class EmailTemplateRenderer
{
    public static async Task<string> RenderAsync(
        string templateFileName,
        IReadOnlyDictionary<string, string?> values)
    {
        var path = Path.Combine("Templates", templateFileName);
        var html = await File.ReadAllTextAsync(path);

        foreach (var (key, value) in values)
        {
            html = html.Replace("{{" + key + "}}", WebUtility.HtmlEncode(value ?? string.Empty));
        }

        return html;
    }
}
