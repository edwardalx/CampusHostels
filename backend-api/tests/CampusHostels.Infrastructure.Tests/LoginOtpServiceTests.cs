using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace CampusHostels.API.Application.Tests;

public class LoginOtpServiceTests
{
    private static ApplicationDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static IConfiguration NewConfig(int expirySeconds = 300, int cooldownSeconds = 30) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:BaseUrl"] = "https://app.example",
                ["LoginOtp:ExpirySeconds"] = expirySeconds.ToString(),
                ["LoginOtp:ResendCooldownSeconds"] = cooldownSeconds.ToString()
            })
            .Build();

    private static (LoginOtpService Service, RecordingEmailSender Email) NewService(
        ApplicationDbContext db,
        int expirySeconds = 300,
        int cooldownSeconds = 30)
    {
        var email = new RecordingEmailSender();
        var service = new LoginOtpService(
            db,
            email,
            NewConfig(expirySeconds, cooldownSeconds),
            NullLogger<LoginOtpService>.Instance);
        return (service, email);
    }

    private static User NewUser(ApplicationDbContext db)
    {
        var user = new User
        {
            TenantId = Guid.NewGuid(),
            FirstName = "Ama",
            LastName = "Mensah",
            Email = "ama@example.com",
            PhoneNumber = "+233201234567",
            PasswordHash = AccountService.HashPassword("Password123!"),
            Role = "Tenant",
            IsActive = true
        };
        db.Users.Add(user);
        db.SaveChanges();
        return user;
    }

    private static string CodeFromEmail(string html)
    {
        var decoded = WebUtility.HtmlDecode(html);
        var match = Regex.Match(decoded, @"\b(\d{4})\b");
        Assert.True(match.Success, "no 4-digit code in OTP email");
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task CreateChallenge_SendsFourDigitCode_StoresOnlyHash_AndExpiresInConfiguredWindow()
    {
        await using var db = NewDb();
        var user = NewUser(db);
        var (service, email) = NewService(db);

        var challenge = await service.CreateChallengeAsync(user);

        var sent = Assert.Single(email.Sent);
        var code = CodeFromEmail(sent.Html);
        Assert.Matches(@"^\d{4}$", code);
        Assert.Contains("Your RentIn login code", sent.Subject);
        Assert.Equal(30, challenge.ResendAvailableInSeconds);
        Assert.InRange((challenge.ExpiresAt - DateTime.UtcNow).TotalSeconds, 250, 305);

        var stored = await db.LoginOtpChallenges.AsNoTracking().SingleAsync();
        Assert.NotEqual(code, stored.CodeHash);
        Assert.DoesNotContain(code, stored.CodeHash);
    }

    [Fact]
    public async Task Verify_ValidCode_WorksOnce()
    {
        await using var db = NewDb();
        var user = NewUser(db);
        var (service, email) = NewService(db);
        var challenge = await service.CreateChallengeAsync(user);
        var code = CodeFromEmail(email.Sent.Single().Html);

        var first = await service.VerifyAsync(challenge.ChallengeId, code);
        var second = await service.VerifyAsync(challenge.ChallengeId, code);

        Assert.True(first.Success);
        Assert.False(second.Success);
    }

    [Fact]
    public async Task Verify_ExpiredCode_IsRejected()
    {
        await using var db = NewDb();
        var user = NewUser(db);
        var (service, email) = NewService(db);
        var challenge = await service.CreateChallengeAsync(user);
        var code = CodeFromEmail(email.Sent.Single().Html);

        var stored = await db.LoginOtpChallenges.SingleAsync();
        stored.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();

        Assert.False((await service.VerifyAsync(challenge.ChallengeId, code)).Success);
    }

    [Fact]
    public async Task Verify_TooManyWrongAttempts_InvalidatesEvenTheCorrectCode()
    {
        await using var db = NewDb();
        var user = NewUser(db);
        var (service, email) = NewService(db);
        var challenge = await service.CreateChallengeAsync(user);
        var realCode = CodeFromEmail(email.Sent.Single().Html);
        var wrongCode = realCode == "0000" ? "1111" : "0000";

        for (var i = 0; i < 5; i++)
        {
            Assert.False((await service.VerifyAsync(challenge.ChallengeId, wrongCode)).Success);
        }

        Assert.False((await service.VerifyAsync(challenge.ChallengeId, realCode)).Success);
        Assert.True((await db.LoginOtpChallenges.AsNoTracking().SingleAsync()).Used);
    }

    [Fact]
    public async Task Resend_RespectsCooldown_AndInvalidatesPreviousCode()
    {
        await using var db = NewDb();
        var user = NewUser(db);
        var (service, email) = NewService(db);
        var challenge = await service.CreateChallengeAsync(user);
        var firstCode = CodeFromEmail(email.Sent[0].Html);

        var cooldown = await Assert.ThrowsAsync<LoginOtpCooldownException>(
            () => service.ResendAsync(challenge.ChallengeId));
        Assert.InRange(cooldown.RetryAfterSeconds, 1, 30);

        var stored = await db.LoginOtpChallenges.SingleAsync();
        stored.SentAt = DateTime.UtcNow.AddSeconds(-31);
        await db.SaveChangesAsync();

        var resent = await service.ResendAsync(challenge.ChallengeId);
        Assert.Equal(challenge.ChallengeId, resent.ChallengeId);
        Assert.Equal(2, email.Sent.Count);
        var secondCode = CodeFromEmail(email.Sent[1].Html);

        Assert.False((await service.VerifyAsync(challenge.ChallengeId, firstCode)).Success);
        Assert.True((await service.VerifyAsync(challenge.ChallengeId, secondCode)).Success);
    }

    [Fact]
    public async Task NewLogin_InvalidatesOlderChallenges()
    {
        await using var db = NewDb();
        var user = NewUser(db);
        var (service, email) = NewService(db);

        var first = await service.CreateChallengeAsync(user);
        var firstCode = CodeFromEmail(email.Sent[0].Html);
        var second = await service.CreateChallengeAsync(user);
        var secondCode = CodeFromEmail(email.Sent[1].Html);

        Assert.False((await service.VerifyAsync(first.ChallengeId, firstCode)).Success);
        Assert.True((await service.VerifyAsync(second.ChallengeId, secondCode)).Success);
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Html)> Sent { get; } = new();

        public Task SendEmailAsync(string to, string subject, string htmlMessage, string? display = "Campus Hostels")
        {
            Sent.Add((to, subject, htmlMessage));
            return Task.CompletedTask;
        }
    }
}
