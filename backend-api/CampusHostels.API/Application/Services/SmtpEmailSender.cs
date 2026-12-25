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
                }
                else
                {
                    _logger.LogWarning("SMTP username/password is incomplete; attempting to send without authentication.");
                }

                var fromAddress = FirstNonEmpty(_config["Smtp:From"], username) ?? "noreply@campushostels.com";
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

                var mail = new MailMessage()
                {
                    From = from,
                    Subject = subject,
                    Body = htmlMessage,
                    IsBodyHtml = true
                };

                mail.To.Add(to);

                var replyTo = _config["Smtp:ReplyTo"];
                if (!string.IsNullOrWhiteSpace(replyTo))
                {
                    mail.ReplyToList.Add(new MailAddress(replyTo));
                }


                _logger.LogInformation("Attempting to send email to {To} via {Host}:{Port} SSL={EnableSsl} From={From} Username={Username}",
                    to, host, port, enableSsl, fromAddress, string.IsNullOrWhiteSpace(username) ? "<none>" : username);

                await client.SendMailAsync(mail);

                _logger.LogInformation("Email sent successfully to {To}", to);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SMTP error sending email to {To}: {Message}", to, ex.Message);
                throw;
            }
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