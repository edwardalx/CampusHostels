using System;
using System.Linq;

namespace CampusHostels.API.Application.Services;

/// <summary>Masks personal identifiers before they are written to logs.</summary>
public static class LogSanitizer
{
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return "<none>";
        }

        var trimmed = email.Trim();
        var at = trimmed.IndexOf('@');
        if (at <= 0)
        {
            return "***";
        }

        var local = trimmed[..at];
        var domain = trimmed[at..];
        return $"{local[..Math.Min(1, local.Length)]}***{domain}";
    }

    public static string MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return "<none>";
        }

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length <= 4 ? "***" : $"***{digits[^4..]}";
    }
}
