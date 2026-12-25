using System;
using System.ComponentModel.DataAnnotations;

namespace CampusHostels.API.Application.DTOs;

public class LoginOtpChallengeDto
{
    public bool RequiresOtp { get; set; } = true;
    public Guid ChallengeId { get; set; }
    public string MaskedEmail { get; set; } = string.Empty;
    public int ExpiresInSeconds { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int ResendAvailableInSeconds { get; set; }
}

public class VerifyLoginOtpDto
{
    [Required]
    public Guid ChallengeId { get; set; }

    [Required]
    [RegularExpression(@"^\d{4}$", ErrorMessage = "Enter the 4-digit verification code.")]
    public string Code { get; set; } = string.Empty;
}

public class ResendLoginOtpDto
{
    [Required]
    public Guid ChallengeId { get; set; }
}

public sealed record LoginOtpVerificationResult(bool Success, Domain.Entities.User? User, string? LoginIdentifier);
