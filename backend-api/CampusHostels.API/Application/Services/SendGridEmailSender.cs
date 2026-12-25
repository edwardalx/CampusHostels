using System;
using System.Threading.Tasks;
using CampusHostels.API.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SendGrid;
using SendGrid.Helpers.Mail;

namespace CampusHostels.API.Application.Services;

/// <summary>
/// Sends transactional email through the SendGrid v3 API. Selected with Email:Provider=SendGrid.
/// </summary>
public class SendGridEmailSender : IEmailSender
{
    private readonly IConfiguration _config;
    private readonly ILogger<SendGridEmailSender> _logger;

    public SendGridEmailSender(IConfiguration configuration, ILogger<SendGridEmailSender> logger)
    {
        _config = configuration;
        _logger = logger;
    }

    public async Task SendEmailAsync(string to, string subject, string htmlMessage, string? display = "Campus Hostels")
    {
        var apiKey = _config["SendGrid:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "SendGrid:ApiKey is not configured. Set SendGrid__ApiKey in the .env file or environment.");
        }

        var fromAddress = FirstNonEmpty(_config["SendGrid:From"], _config["Smtp:From"]);
        if (string.IsNullOrWhiteSpace(fromAddress))
        {
            throw new InvalidOperationException(
                "SendGrid:From is not configured. Set SendGrid__From to a verified sender address.");
        }

        var fromDisplay = FirstNonEmpty(_config["SendGrid:Display"], _config["Smtp:Display"], display);
        var message = new SendGridMessage
        {
            From = new EmailAddress(fromAddress, fromDisplay),
            Subject = subject,
            HtmlContent = htmlMessage,
            PlainTextContent = EmailTextFormatter.ToPlainText(htmlMessage)
        };
        message.AddTo(new EmailAddress(to));

        var replyTo = FirstNonEmpty(_config["SendGrid:ReplyTo"], _config["Smtp:ReplyTo"]);
        if (!string.IsNullOrWhiteSpace(replyTo))
        {
            message.ReplyTo = new EmailAddress(replyTo);
        }

        _logger.LogInformation("Attempting to send email to {To} via SendGrid from {From}", LogSanitizer.MaskEmail(to), fromAddress);

        var client = new SendGridClient(apiKey);
        var response = await client.SendEmailAsync(message);

        if ((int)response.StatusCode is >= 200 and < 300)
        {
            _logger.LogInformation("Email accepted by SendGrid for {To} ({StatusCode})", LogSanitizer.MaskEmail(to), response.StatusCode);
            return;
        }

        var errorBody = response.Body is null ? string.Empty : await response.Body.ReadAsStringAsync();
        _logger.LogError("SendGrid rejected email to {To}: {StatusCode} {Body}", LogSanitizer.MaskEmail(to), response.StatusCode, errorBody);
        throw new InvalidOperationException(
            $"SendGrid rejected the email ({(int)response.StatusCode}): {errorBody}");
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }
}
