using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CampusHostels.Infrastructure.Tests;

public class EmailSenderTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string>(v.Key, v.Value)))
            .Build();

    [Fact]
    public void AddEmailSender_DefaultsToSmtp()
    {
        var services = new ServiceCollection();

        services.AddEmailSender(Config());

        var descriptor = services.Where(d => d.ServiceType == typeof(IEmailSender)).ToList();
        Assert.Single(descriptor);
        Assert.Equal(typeof(SmtpEmailSender), descriptor[0].ImplementationType);
    }

    [Fact]
    public void AddEmailSender_SelectsSendGrid_WhenConfigured()
    {
        var services = new ServiceCollection();

        services.AddEmailSender(Config(("Email:Provider", "sendgrid")));

        var descriptor = services.Where(d => d.ServiceType == typeof(IEmailSender)).ToList();
        Assert.Single(descriptor);
        Assert.Equal(typeof(SendGridEmailSender), descriptor[0].ImplementationType);
    }

    [Fact]
    public void AddEmailSender_RejectsUnknownProvider()
    {
        var services = new ServiceCollection();

        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddEmailSender(Config(("Email:Provider", "CarrierPigeon"))));
        Assert.Contains("Email:Provider", exception.Message);
    }

    [Fact]
    public async Task SendGridEmailSender_RequiresApiKey()
    {
        var sender = new SendGridEmailSender(Config(), NullLogger<SendGridEmailSender>.Instance);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.SendEmailAsync("to@example.test", "Subject", "<p>Body</p>"));
        Assert.Contains("SendGrid:ApiKey", exception.Message);
    }

    [Fact]
    public async Task SendGridEmailSender_RequiresFromAddress()
    {
        var sender = new SendGridEmailSender(
            Config(("SendGrid:ApiKey", "test-key")),
            NullLogger<SendGridEmailSender>.Instance);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.SendEmailAsync("to@example.test", "Subject", "<p>Body</p>"));
        Assert.Contains("SendGrid:From", exception.Message);
    }

    [Fact]
    public void ToPlainText_StripsMarkup_AndKeepsLinkTargets()
    {
        const string html =
            "<p>Hello <strong>Edward</strong>,</p>" +
            "<p><a href=\"https://example.test/reset?a=1&amp;b=2\">Reset password</a></p>" +
            "<table><tr><td>Amount paid</td><td>GHS 500.00</td></tr></table>";

        var text = EmailTextFormatter.ToPlainText(html);

        Assert.Contains("Hello Edward,", text);
        Assert.Contains("Reset password: https://example.test/reset?a=1&b=2", text);
        Assert.Contains("Amount paid: GHS 500.00", text);
        Assert.DoesNotContain("<", text);
    }

    [Fact]
    public void LogSanitizer_MasksEmailAndPhone()
    {
        Assert.Equal("e***@gmail.com", LogSanitizer.MaskEmail("edward@gmail.com"));
        Assert.Equal("***9422", LogSanitizer.MaskPhone("+233244429422"));
        Assert.Equal("<none>", LogSanitizer.MaskEmail(""));
    }

    [Fact]
    public async Task SmtpEmailSender_RequiresHost()
    {
        var sender = new SmtpEmailSender(Config(), NullLogger<SmtpEmailSender>.Instance);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.SendEmailAsync("to@example.test", "Subject", "<p>Body</p>"));
        Assert.Contains("Smtp:Host", exception.Message);
    }
}
