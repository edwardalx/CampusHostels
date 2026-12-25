using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CampusHostels.API.Application.Services;

public class LoginOtpService : ILoginOtpService
{
    public const int DefaultExpirySeconds = 300;
    public const int DefaultResendCooldownSeconds = 60;
    private const int MaxVerifyAttempts = 5;
    private const int MaxSendsPerChallenge = 5;
    private static readonly TimeSpan SessionWindow = TimeSpan.FromMinutes(30);

    private readonly ApplicationDbContext _db;
    private readonly IEmailSender _emailSender;
    private readonly IConfiguration _config;
    private readonly ILogger<LoginOtpService> _logger;

    public LoginOtpService(
        ApplicationDbContext db,
        IEmailSender emailSender,
        IConfiguration config,
        ILogger<LoginOtpService> logger)
    {
        _db = db;
        _emailSender = emailSender;
        _config = config;
        _logger = logger;
    }

    private int ExpirySeconds => Math.Clamp(
        int.TryParse(_config["LoginOtp:ExpirySeconds"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : DefaultExpirySeconds,
        30,
        900);

    private int ResendCooldownSeconds => Math.Clamp(
        int.TryParse(_config["LoginOtp:ResendCooldownSeconds"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : DefaultResendCooldownSeconds,
        10,
        300);

    public async Task<LoginOtpChallengeDto> CreateChallengeAsync(User user, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            throw new InvalidOperationException("Your account has no email address on file.");
        }

        var now = DateTime.UtcNow;

        var previous = await _db.LoginOtpChallenges
            .Where(c => c.UserId == user.Id && !c.Used)
            .ToListAsync(cancellationToken);
        foreach (var old in previous)
        {
            old.Used = true;
        }

        var code = GenerateCode();
        var challenge = new LoginOtpChallenge
        {
            ChallengeId = Guid.NewGuid(),
            UserId = user.Id,
            ExpiresAt = now.AddSeconds(ExpirySeconds),
            CreatedAt = now,
            SentAt = now,
            SendCount = 1
        };
        challenge.CodeHash = ComputeCodeHash(challenge.ChallengeId, code);

        _db.LoginOtpChallenges.Add(challenge);
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            await SendCodeEmailAsync(user, code, ExpirySeconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send login OTP email for user {UserId}.", user.Id);
            challenge.Used = true;
            await _db.SaveChangesAsync(cancellationToken);
            throw new InvalidOperationException("Could not send the verification code email. Please try again later.");
        }

        _logger.LogInformation(
            "Login OTP sent for user {UserId}; expires at {ExpiresAt:o}.",
            user.Id,
            challenge.ExpiresAt);

        return ToDto(challenge, user.Email);
    }

    public async Task<LoginOtpVerificationResult> VerifyAsync(
        Guid challengeId,
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = code?.Trim() ?? string.Empty;
        var challenge = await _db.LoginOtpChallenges
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.ChallengeId == challengeId, cancellationToken);

        if (challenge is null || challenge.User is null)
        {
            return new LoginOtpVerificationResult(false, null, null);
        }

        var identifier = challenge.User.Email;
        var now = DateTime.UtcNow;

        if (challenge.Used)
        {
            _logger.LogDebug("Login OTP verification rejected for user {UserId}: challenge already used.", challenge.UserId);
            return new LoginOtpVerificationResult(false, null, identifier);
        }

        if (now > challenge.ExpiresAt)
        {
            _logger.LogDebug(
                "Login OTP verification rejected for user {UserId}: expired at {ExpiresAt:o}.",
                challenge.UserId,
                challenge.ExpiresAt);
            return new LoginOtpVerificationResult(false, null, identifier);
        }

        if (challenge.Attempts >= MaxVerifyAttempts)
        {
            challenge.Used = true;
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogWarning("Login OTP challenge locked for user {UserId} after too many attempts.", challenge.UserId);
            return new LoginOtpVerificationResult(false, null, identifier);
        }

        var expected = Encoding.UTF8.GetBytes(challenge.CodeHash);
        var actual = Encoding.UTF8.GetBytes(ComputeCodeHash(challengeId, normalizedCode));
        var matches = expected.Length == actual.Length &&
                      CryptographicOperations.FixedTimeEquals(expected, actual);

        if (!matches)
        {
            challenge.Attempts++;
            if (challenge.Attempts >= MaxVerifyAttempts)
            {
                challenge.Used = true;
            }

            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogWarning(
                "Invalid login OTP attempt {Attempt} for user {UserId}.",
                challenge.Attempts,
                challenge.UserId);
            return new LoginOtpVerificationResult(false, null, identifier);
        }

        challenge.Used = true;
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Login OTP verified for user {UserId}.", challenge.UserId);
        return new LoginOtpVerificationResult(true, challenge.User, identifier);
    }

    public async Task<LoginOtpChallengeDto> ResendAsync(Guid challengeId, CancellationToken cancellationToken = default)
    {
        var challenge = await _db.LoginOtpChallenges
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.ChallengeId == challengeId, cancellationToken);

        if (challenge?.User is null ||
            challenge.Used ||
            DateTime.UtcNow > challenge.CreatedAt.Add(SessionWindow))
        {
            throw new InvalidOperationException("This verification session has ended. Please log in again.");
        }

        if (string.IsNullOrWhiteSpace(challenge.User.Email))
        {
            throw new InvalidOperationException("Your account has no email address on file.");
        }

        if (challenge.SendCount >= MaxSendsPerChallenge)
        {
            throw new InvalidOperationException("Too many verification codes were requested. Please log in again.");
        }

        var now = DateTime.UtcNow;
        var cooldown = TimeSpan.FromSeconds(ResendCooldownSeconds);
        var elapsed = now - challenge.SentAt;
        if (elapsed < cooldown)
        {
            var retryAfter = (int)Math.Ceiling((cooldown - elapsed).TotalSeconds);
            throw new LoginOtpCooldownException(Math.Max(1, retryAfter));
        }

        var code = GenerateCode();
        challenge.CodeHash = ComputeCodeHash(challenge.ChallengeId, code);
        challenge.ExpiresAt = now.AddSeconds(ExpirySeconds);
        challenge.Attempts = 0;
        challenge.SentAt = now;
        challenge.SendCount++;
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            await SendCodeEmailAsync(challenge.User, code, ExpirySeconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to resend login OTP email for user {UserId}.", challenge.UserId);
            throw new InvalidOperationException("Could not send the verification code email. Please try again later.");
        }

        _logger.LogInformation(
            "Login OTP resent for user {UserId}; expires at {ExpiresAt:o}.",
            challenge.UserId,
            challenge.ExpiresAt);

        return ToDto(challenge, challenge.User.Email);
    }

    private static string GenerateCode() =>
        RandomNumberGenerator.GetInt32(0, 10000).ToString("D4", CultureInfo.InvariantCulture);

    private static string ComputeCodeHash(Guid challengeId, string code) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($"{challengeId:N}:{code}")));

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0)
        {
            return email;
        }

        var local = email[..at];
        var domain = email[at..];
        var visible = local[..Math.Min(2, local.Length)];
        return $"{visible}{new string('*', Math.Max(1, local.Length - visible.Length))}{domain}";
    }

    private async Task SendCodeEmailAsync(
        User user,
        string code,
        int expirySeconds)
    {
        var baseUrl = (_config["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        var expiryMinutes = Math.Max(1, (int)Math.Ceiling(expirySeconds / 60.0));
        var html = await EmailTemplateRenderer.RenderAsync("LoginOtp.html", new Dictionary<string, string?>
        {
            ["FirstName"] = string.IsNullOrWhiteSpace(user.FirstName) ? "there" : user.FirstName,
            ["Code"] = code,
            ["ExpiresInMinutes"] = expiryMinutes.ToString(CultureInfo.InvariantCulture),
            ["LogoUrl"] = $"{baseUrl}/rentin-mark.png",
            ["Year"] = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture)
        });

        await _emailSender.SendEmailAsync(user.Email, "Your RentIn login code", html);
    }

    private LoginOtpChallengeDto ToDto(LoginOtpChallenge challenge, string email)
    {
        var remaining = (int)Math.Ceiling((challenge.ExpiresAt - DateTime.UtcNow).TotalSeconds);
        return new LoginOtpChallengeDto
        {
            RequiresOtp = true,
            ChallengeId = challenge.ChallengeId,
            MaskedEmail = MaskEmail(email),
            ExpiresAt = challenge.ExpiresAt,
            ExpiresInSeconds = Math.Max(0, remaining),
            ResendAvailableInSeconds = ResendCooldownSeconds
        };
    }
}
