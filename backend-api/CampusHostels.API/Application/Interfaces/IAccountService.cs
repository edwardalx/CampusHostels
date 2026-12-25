using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Domain.Entities;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CampusHostels.API.Application.Interfaces;

public interface IAccountService
{
    /// <summary>Register a new user and return auth response with token.</summary>
    Task<AuthResponseDto> RegisterAsync(RegisterDto dto);

    /// <summary>Validate email/phone and password, then send a login OTP instead of returning a token.</summary>
    Task<LoginOtpChallengeDto> LoginAsync(LoginDto dto, CancellationToken cancellationToken = default);

    /// <summary>Verify the emailed one-time code and return the authenticated session.</summary>
    Task<AuthResponseDto> VerifyLoginOtpAsync(Guid challengeId, string code, CancellationToken cancellationToken = default);

    /// <summary>Send a new login OTP for an existing challenge (30-second cooldown).</summary>
    Task<LoginOtpChallengeDto> ResendLoginOtpAsync(Guid challengeId, CancellationToken cancellationToken = default);

    Task<UserExistsDto> EmailPhoneNoCheckAsync(LoginDto dto);

    /// <summary>Update user details (phone, first name, last name).</summary>
    Task<bool> UpdateUserAsync(UpdateUserDto dto);

    Task<AuthResponseDto> GoogleLoginAsync(string idToken);
    Task<UserLikedHostelsDto> GetUserLikedHostelsAsync(Guid tenantId);
    Task<UserLikedHostelsDto> AddLikedHostelAsync(Guid tenantId, int hostelId);
    Task<UserLikedHostelsDto> RemoveLikedHostelAsync(Guid tenantId, int hostelId);
}
