using System;

namespace CampusHostels.API.Domain.Entities;

/// <summary>
/// A one-time email code that must be verified before a password sign-in receives a JWT.
/// Only the code hash is stored; the raw code goes out by email and is never persisted.
/// </summary>
public class LoginOtpChallenge
{
    public int Id { get; set; }
    public Guid ChallengeId { get; set; } = Guid.NewGuid();
    public int UserId { get; set; }
    public User? User { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool Used { get; set; }
    public int Attempts { get; set; }
    public int SendCount { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
