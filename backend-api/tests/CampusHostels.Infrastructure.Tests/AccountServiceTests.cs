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

public class AccountServiceTests
{
    private static (AccountService Service, RecordingEmailSender Email) CreateService(ApplicationDbContext context)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:BaseUrl"] = "https://app.example",
                ["LoginOtp:ExpirySeconds"] = "300",
                ["LoginOtp:ResendCooldownSeconds"] = "30"
            })
            .Build();

        var email = new RecordingEmailSender();
        var otp = new LoginOtpService(context, email, config, NullLogger<LoginOtpService>.Instance);
        var service = new AccountService(context, new MockTokenService(), NullLogger<AccountService>.Instance, config, otp);
        return (service, email);
    }

    private static string CodeFromEmail(string html)
    {
        var decoded = WebUtility.HtmlDecode(html);
        var match = Regex.Match(decoded, @"\b(\d{4})\b");
        Assert.True(match.Success, "no 4-digit code in OTP email");
        return match.Groups[1].Value;
    }

    private ApplicationDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task RegisterAsync_ValidData_CreatesUserAndReturnsToken()
    {
        var context = CreateInMemoryContext();
        var (service, _) = CreateService(context);

        var dto = new RegisterDto
        {
            Email = "test@example.com",
            Password = "SecurePassword123!",
            Role = "tenant"
        };

        var response = await service.RegisterAsync(dto);

        Assert.NotNull(response);
        Assert.Equal("test@example.com", response.Email);
        Assert.Equal("tenant", response.Role);
        Assert.NotNull(response.Token);
    }

    [Fact]
    public async Task RegisterAsync_DuplicateEmail_ThrowsException()
    {
        var context = CreateInMemoryContext();
        var (service, _) = CreateService(context);

        var existingUser = new User
        {
            PhoneNumber = "existing-phone",
            Email = "existing@example.com",
            PasswordHash = "hash",
            Role = "tenant"
        };
        context.Users.Add(existingUser);
        await context.SaveChangesAsync();

        var dto = new RegisterDto
        {
            Email = "existing@example.com",
            Password = "Password123!",
            Role = "tenant"
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RegisterAsync(dto));
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsOtpChallenge_ThenVerifyReturnsToken()
    {
        var context = CreateInMemoryContext();
        var (service, email) = CreateService(context);

        await service.RegisterAsync(new RegisterDto
        {
            Email = "test@example.com",
            Password = "Password123!",
            Role = "tenant",
            IsActive = true
        });

        var challenge = await service.LoginAsync(new LoginDto
        {
            Email = "test@example.com",
            Password = "Password123!"
        });

        Assert.NotNull(challenge);
        Assert.True(challenge.RequiresOtp);
        Assert.NotEqual(Guid.Empty, challenge.ChallengeId);

        var sent = Assert.Single(email.Sent);
        Assert.Equal("test@example.com", sent.To);
        Assert.Contains("Your RentIn login code", sent.Subject);

        var auth = await service.VerifyLoginOtpAsync(challenge.ChallengeId, CodeFromEmail(sent.Html));
        Assert.NotNull(auth);
        Assert.Equal("test@example.com", auth.Email);
        Assert.NotNull(auth.Token);
    }

    [Fact]
    public async Task LoginAsync_InvalidPassword_ThrowsException()
    {
        var context = CreateInMemoryContext();
        var (service, _) = CreateService(context);

        await service.RegisterAsync(new RegisterDto
        {
            Email = "test@example.com",
            Password = "Password123!",
            Role = "tenant",
            IsActive = true
        });

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.LoginAsync(new LoginDto
        {
            Email = "test@example.com",
            Password = "WrongPassword"
        }));
    }

    [Fact]
    public async Task LoginAsync_AccountWithoutEmail_IsRejected()
    {
        var context = CreateInMemoryContext();
        var (service, email) = CreateService(context);
        context.Users.Add(new User
        {
            TenantId = Guid.NewGuid(),
            FirstName = "Phone",
            LastName = "Only",
            Email = string.Empty,
            PhoneNumber = "+233201234567",
            PasswordHash = AccountService.HashPassword("Password123!"),
            Role = "Tenant",
            IsActive = true
        });
        await context.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.LoginAsync(new LoginDto
        {
            PhoneNumber = "+233201234567",
            Password = "Password123!"
        }));

        Assert.Contains("email", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(email.Sent);
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Html)> Sent { get; } = new();

        public Task SendEmailAsync(string to, string subject, string htmlMessage, string display = "Campus Hostels")
        {
            Sent.Add((to, subject, htmlMessage));
            return Task.CompletedTask;
        }
    }
}

public class MockTokenService : ITokenService
{
    public string CreateToken(User user, out DateTime expires)
    {
        expires = DateTime.UtcNow.AddHours(1);
        return $"mock-token-{user.Id}-{expires:O}";
    }
}
