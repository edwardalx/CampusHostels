using System;
using System.Threading;
using System.Threading.Tasks;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Domain.Entities;

namespace CampusHostels.API.Application.Interfaces;

public interface ILoginOtpService
{
    Task<LoginOtpChallengeDto> CreateChallengeAsync(User user, CancellationToken cancellationToken = default);
    Task<LoginOtpVerificationResult> VerifyAsync(Guid challengeId, string code, CancellationToken cancellationToken = default);
    Task<LoginOtpChallengeDto> ResendAsync(Guid challengeId, CancellationToken cancellationToken = default);
}
