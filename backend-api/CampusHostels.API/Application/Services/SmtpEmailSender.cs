using System;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;
using CampusHostels.API.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;

namespace CampusHostels.API.Application.Services
{
    // public class SmtpOptions
    // {
    //     public string Host { get; set; }
    //     public int Port { get; set; } = 25;
    //     public bool EnableSsl { get; set; } = false;
    //     public string Username { get; set; }
    //     public string Password { get; set; }
    //     public string From { get; set; }
    // }

    public class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _config;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger)
        {
            _config = configuration;
            _logger = logger;
        }

        public async Task SendEmailAsync(string to, string subject, string htmlMessage, string? display = "Campus Hostels")
        {
            try
            {
                var host = _config["Smtp:Host"];
                if (string.IsNullOrWhiteSpace(host))
                {
                    throw new InvalidOperationException(
                        "Smtp:Host is not configured. Set Smtp__Host in the .env file or environment.");
                }

                var port = int.TryParse(_config["Smtp:Port"], out var configuredPort) ? configuredPort : 587;
                var enableSsl = !bool.TryParse(_config["Smtp:EnableSsl"], out var configuredSsl) || configuredSsl;
                var username = _config["Smtp:Username"];
                var password = _config["Smtp:Password"];

                using var client = new SmtpClient(host, port)
                {
                    EnableSsl = enableSsl,
                    Timeout = 30000,  // 30 second timeout
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false
                };

                if (!string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
                {
                    client.Credentials = new NetworkCredential(username, password);

                    if (password.Any(char.IsWhiteSpace))
                    {
                        _logger.LogWarning(
                            "Smtp:Password contains whitespace. Gmail App Passwords must be entered without spaces.");
                    }
                }
                else
                {
                    _logger.LogWarning("SMTP username/password is incomplete; attempting to send without authentication.");
                }

                var fromAddress = FirstNonEmpty(_config["Smtp:From"], username) ?? "noreply@campushostels.com";
                if (HasWrappingQuotes(username) || HasWrappingQuotes(password) || HasWrappingQuotes(fromAddress))
                {
                    _logger.LogWarning(
                        "SMTP settings contain literal quote characters. Remove quotes from Smtp__Username, Smtp__Password and Smtp__From in the .env file.");
                }

                if (!string.IsNullOrWhiteSpace(username) &&
                    !string.Equals(username, fromAddress, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning(
                        "Smtp:From {From} differs from Smtp:Username {Username}. Gmail requires From to be the authenticated account or a verified alias.",
                        fromAddress, username);
                }

                var displayName = _config["Smtp:Display"];
                var from = string.IsNullOrWhiteSpace(displayName)
                    ? new MailAddress(fromAddress)
                    : new MailAddress(fromAddress, displayName);

                var plainText = EmailTextFormatter.ToPlainText(htmlMessage);
                var mail = new MailMessage()
                {
                    From = from,
                    Subject = subject,
                    Body = plainText,
                    BodyEncoding = System.Text.Encoding.UTF8,
                    SubjectEncoding = System.Text.Encoding.UTF8,
                    IsBodyHtml = false
                };
                mail.AlternateViews.Add(
                    AlternateView.CreateAlternateViewFromString(htmlMessage, System.Text.Encoding.UTF8, "text/html"));

                mail.To.Add(to);

                var replyTo = _config["Smtp:ReplyTo"];
                if (!string.IsNullOrWhiteSpace(replyTo))
                {
                    mail.ReplyToList.Add(new MailAddress(replyTo));
                }


                _logger.LogInformation("Attempting to send email to {To} via {Host}:{Port} SSL={EnableSsl} From={From} Username={Username}",
                    LogSanitizer.MaskEmail(to), host, port, enableSsl, fromAddress, string.IsNullOrWhiteSpace(username) ? "<none>" : username);

                await client.SendMailAsync(mail);

                _logger.LogInformation("Email sent successfully to {To}", LogSanitizer.MaskEmail(to));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SMTP error sending email to {To}: {Message}", LogSanitizer.MaskEmail(to), ex.Message);
                throw;
            }
        }

        private static bool HasWrappingQuotes(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var trimmed = value.Trim();
            return trimmed.StartsWith('\'') || trimmed.StartsWith('"') ||
                   trimmed.EndsWith('\'') || trimmed.EndsWith('"');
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
}