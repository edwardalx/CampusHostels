using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.Services;

public sealed class AuthAuditService(ApplicationDbContext db) : IAuthAuditService
{
    public async Task RecordAsync(AuthAuditRecord record, CancellationToken cancellationToken)
    {
        db.AuthAuditEvents.Add(new AuthAuditEvent
        {
            ActorType = record.ActorType,
            ActorId = record.ActorId,
            LoginIdentifier = Limit(record.LoginIdentifier, 254),
            Action = record.Action,
            Outcome = record.Outcome,
            Method = record.Method,
            FailureCode = Limit(record.FailureCode, 64),
            IpAddress = Limit(record.IpAddress, 64),
            UserAgent = Limit(record.UserAgent, 512),
            Latitude = record.Latitude,
            Longitude = record.Longitude,
            OccurredAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AuthAuditPageDto> GetEventsAsync(
        AuthAuditActorType actorType,
        AuthAuditAction? action,
        AuthAuditOutcome? outcome,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.AuthAuditEvents
            .AsNoTracking()
            .Where(item => item.ActorType == actorType);

        if (action.HasValue)
        {
            query = query.Where(item => item.Action == action.Value);
        }

        if (outcome.HasValue)
        {
            query = query.Where(item => item.Outcome == outcome.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var skip = (int)Math.Min((long)(normalizedPage - 1) * normalizedPageSize, int.MaxValue);
        var events = await query
            .OrderByDescending(item => item.OccurredAt)
            .ThenByDescending(item => item.Id)
            .Skip(skip)
            .Take(normalizedPageSize)
            .ToListAsync(cancellationToken);

        return new AuthAuditPageDto(
            events.Select(item => new AuthAuditEventDto(
                item.Id,
                item.ActorType.ToString(),
                item.ActorId,
                item.LoginIdentifier,
                item.Action.ToString(),
                item.Outcome.ToString(),
                item.Method.ToString(),
                item.FailureCode,
                item.IpAddress,
                item.UserAgent,
                item.Latitude,
                item.Longitude,
                new DateTimeOffset(DateTime.SpecifyKind(item.OccurredAt, DateTimeKind.Utc)))).ToList(),
            normalizedPage,
            normalizedPageSize,
            totalCount,
            (int)Math.Ceiling(totalCount / (double)normalizedPageSize));
    }

    public Task<int> DeleteBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var cutoffUtc = cutoff.UtcDateTime;
        return db.AuthAuditEvents
            .Where(item => item.OccurredAt < cutoffUtc)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static string? Limit(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        return normalized.Length <= maxLength ? normalized : normalized[..maxLength];
    }
}
