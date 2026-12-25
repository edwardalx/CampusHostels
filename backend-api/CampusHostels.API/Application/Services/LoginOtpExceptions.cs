using System;

namespace CampusHostels.API.Application.Services;

public class LoginOtpException : UnauthorizedAccessException
{
    public string? LoginIdentifier { get; }

    public LoginOtpException(string message, string? loginIdentifier) : base(message)
    {
        LoginIdentifier = loginIdentifier;
    }
}

public class LoginOtpCooldownException : Exception
{
    public int RetryAfterSeconds { get; }

    public LoginOtpCooldownException(int retryAfterSeconds)
        : base($"Please wait {retryAfterSeconds} seconds before requesting another verification code.")
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}
