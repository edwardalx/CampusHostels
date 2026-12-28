using System.Globalization;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Application.BackgroundServices;

/// <summary>
/// Emails tenants 3 months, 1 month, 1 week and 1 day before their tenancy ends, and pushes a heads-up to the
/// property's managers for the 1-month, 1-week and 1-day reminders. These are service messages about an existing
/// tenancy, not marketing. Safe to run repeatedly: every reminder is recorded in <c>TenancyReminders</c>
/// (unique per tenancy and bucket) so it is only ever sent once.
/// </summary>
public class TenancyReminderJob
{
    private static readonly int[] ManagerPushBuckets = [30, 7, 1];

    private readonly ApplicationDbContext _db;
    private readonly IEmailSender _emailSender;
    private readonly IManagerActivityNotifier _notifier;
    private readonly IConfiguration _config;
    private readonly TimeProvider _clock;
    private readonly ILogger<TenancyReminderJob> _logger;

    public TenancyReminderJob(
        ApplicationDbContext db,
        IEmailSender emailSender,
        IManagerActivityNotifier notifier,
        IConfiguration config,
        ILogger<TenancyReminderJob> logger,
        TimeProvider? clock = null)
    {
        _db = db;
        _emailSender = emailSender;
        _notifier = notifier;
        _config = config;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<int> SendDueReminders(CancellationToken cancellationToken = default)
    {
        var baseUrl = _config["App:BaseUrl"]?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            _logger.LogError("App:BaseUrl is not configured; tenancy reminders were not sent.");
            return 0;
        }

        var today = _clock.GetUtcNow().UtcDateTime.Date;
        var horizon = today.AddDays(TenancyReminderPolicy.Buckets.Max() + 1);

        var candidates = await _db.TenancyAgreements
            .AsNoTracking()
            .Where(t => t.IsActive
                        && t.TotalAmountPaid != null
                        && t.ContractEndDate != null
                        && t.ContractEndDate >= today
                        && t.ContractEndDate < horizon)
            .Select(t => new
            {
                t.Id,
                t.PropertyId,
                t.ContractStartDate,
                t.CreatedAt,
                End = t.ContractEndDate!.Value,
                PropertyName = t.Property != null ? t.Property.Name : null,
                RoomNumber = t.Unit != null ? t.Unit.RoomNumber : null,
                FirstName = t.User != null ? t.User.FirstName : null,
                Email = t.User != null ? t.User.Email : null
            })
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0) return 0;

        var ids = candidates.Select(c => c.Id).ToList();
        var sentByTenancy = (await _db.TenancyReminders
                .AsNoTracking()
                .Where(r => ids.Contains(r.TenancyAgreementId))
                .Select(r => new { r.TenancyAgreementId, r.DaysBefore })
                .ToListAsync(cancellationToken))
            .GroupBy(r => r.TenancyAgreementId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.DaysBefore).ToList());

        var processed = 0;
        foreach (var tenancy in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var windowStart = tenancy.ContractStartDate > tenancy.CreatedAt ? tenancy.ContractStartDate : tenancy.CreatedAt;
            var bucket = TenancyReminderPolicy.DueBucket(
                today,
                windowStart,
                tenancy.End,
                sentByTenancy.GetValueOrDefault(tenancy.Id) ?? []);
            if (bucket is null) continue;

            // Claim the reminder first. If two runs overlap, the unique index lets only one of them through.
            var record = new TenancyReminder { TenancyAgreementId = tenancy.Id, DaysBefore = bucket.Value, SentAt = _clock.GetUtcNow().UtcDateTime };
            _db.TenancyReminders.Add(record);
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                _db.Entry(record).State = EntityState.Detached;
                _logger.LogInformation("Reminder {Bucket} for tenancy {TenancyId} was already recorded; skipping.", bucket, tenancy.Id);
                continue;
            }

            var daysLeft = (tenancy.End.Date - today).Days;

            if (!string.IsNullOrWhiteSpace(tenancy.Email))
            {
                try
                {
                    var html = await EmailTemplateRenderer.RenderAsync("TenancyExpiryReminder.html", new Dictionary<string, string?>
                    {
                        ["FirstName"] = string.IsNullOrWhiteSpace(tenancy.FirstName) ? "there" : tenancy.FirstName,
                        ["PropertyName"] = tenancy.PropertyName ?? "-",
                        ["RoomNumber"] = tenancy.RoomNumber ?? "-",
                        ["StartDate"] = tenancy.ContractStartDate.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
                        ["EndDate"] = tenancy.End.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
                        ["TimeLeft"] = TenancyReminderPolicy.TimeLeftText(daysLeft),
                        ["TenancyUrl"] = $"{baseUrl}/tenancy",
                        ["LogoUrl"] = $"{baseUrl}/rentin-mark.png",
                        ["Year"] = today.Year.ToString(CultureInfo.InvariantCulture)
                    });

                    await _emailSender.SendEmailAsync(
                        tenancy.Email,
                        $"Your tenancy at {tenancy.PropertyName ?? "your property"} ends {TenancyReminderPolicy.TimeLeftText(daysLeft)}",
                        html);
                }
                catch (Exception ex)
                {
                    // Release the claim so tomorrow's run tries again; never log the address.
                    _logger.LogWarning(ex, "Could not send the {Bucket}-day reminder for tenancy {TenancyId}; it will be retried.", bucket, tenancy.Id);
                    _db.TenancyReminders.Remove(record);
                    await _db.SaveChangesAsync(cancellationToken);
                    continue;
                }
            }
            else
            {
                _logger.LogWarning("Tenancy {TenancyId} has no email address; the {Bucket}-day reminder was skipped.", tenancy.Id, bucket);
            }

            if (ManagerPushBuckets.Contains(bucket.Value))
            {
                _notifier.Notify(
                    tenancy.PropertyId,
                    "Tenancy ending " + TenancyReminderPolicy.TimeLeftText(daysLeft),
                    $"Room {tenancy.RoomNumber ?? "-"} at {tenancy.PropertyName ?? "your property"} ends on {tenancy.End:dd MMM yyyy}.",
                    "/manager/reports");
            }

            processed++;
            _logger.LogInformation("Sent the {Bucket}-day end-of-tenancy reminder for tenancy {TenancyId}.", bucket, tenancy.Id);
        }

        return processed;
    }
}
