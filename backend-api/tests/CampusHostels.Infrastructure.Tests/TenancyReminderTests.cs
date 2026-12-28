#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CampusHostels.API.Application.BackgroundServices;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CampusHostels.API.Application.Tests;

public class TenancyReminderPolicyTests
{
    private static readonly DateTime Start = new(2026, 1, 1);

    [Theory]
    [InlineData(90, 90)]
    [InlineData(89, 90)]
    [InlineData(31, 90)]
    [InlineData(30, 30)]
    [InlineData(8, 30)]
    [InlineData(7, 7)]
    [InlineData(2, 7)]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    public void DueBucket_PicksTightestReachedBucket(int daysLeft, int expected)
    {
        var today = new DateTime(2026, 6, 1);
        var end = today.AddDays(daysLeft);

        Assert.Equal(expected, TenancyReminderPolicy.DueBucket(today, Start, end, []));
    }

    [Fact]
    public void DueBucket_MoreThanNinetyDaysAway_IsNull()
        => Assert.Null(TenancyReminderPolicy.DueBucket(new DateTime(2026, 6, 1), Start, new DateTime(2026, 6, 1).AddDays(91), []));

    [Fact]
    public void DueBucket_AlreadySent_IsNull()
        => Assert.Null(TenancyReminderPolicy.DueBucket(new DateTime(2026, 6, 1), Start, new DateTime(2026, 6, 8), [7]));

    [Fact]
    public void DueBucket_Expired_IsNull()
        => Assert.Null(TenancyReminderPolicy.DueBucket(new DateTime(2026, 6, 1), Start, new DateTime(2026, 5, 31), []));

    [Fact]
    public void DueBucket_ShortBooking_SkipsLongReminders()
    {
        // A one-month booking made today must not immediately get "30 days left".
        var today = new DateTime(2026, 6, 1);
        Assert.Null(TenancyReminderPolicy.DueBucket(today, today, today.AddMonths(1), []));
        Assert.Equal(7, TenancyReminderPolicy.DueBucket(today.AddDays(24), today, today.AddMonths(1), []));
    }

    [Theory]
    [InlineData(0, "today")]
    [InlineData(1, "tomorrow")]
    [InlineData(7, "in 7 days")]
    public void TimeLeftText_ReadsNaturally(int days, string expected)
        => Assert.Equal(expected, TenancyReminderPolicy.TimeLeftText(days));
}

public class TenancyReminderJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static TenancyReminderJob CreateJob(ApplicationDbContext db, IEmailSender email, RecordingNotifier? notifier = null) =>
        new(db, email, notifier ?? new RecordingNotifier(),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["App:BaseUrl"] = "https://example.test" }).Build(),
            NullLogger<TenancyReminderJob>.Instance,
            new FixedClock(Now));

    private static async Task<TenancyAgreement> SeedAsync(ApplicationDbContext db, int daysLeft, bool paid = true, bool active = true, string email = "tenant@example.test", DateTime? today = null)
    {
        var tenantId = Guid.NewGuid();
        var property = new Property { Name = "Test House", Location = "Accra" };
        db.Users.Add(new User { TenantId = tenantId, FirstName = "Ama", LastName = "Mensah", Email = email, PhoneNumber = Guid.NewGuid().ToString("N")[..10], PasswordHash = "x", IsActive = true });
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        var unit = new Unit { PropertyId = property.Id, Floor = 1, RoomNumber = "A1", MaxNoOfPeople = 1, Cost = 100m };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        var end = (today ?? Now.UtcDateTime.Date).AddDays(daysLeft);
        var tenancy = new TenancyAgreement
        {
            TenantId = tenantId, PropertyId = property.Id, UnitId = unit.Id,
            ContractStartDate = end.AddMonths(-12), ContractDurationMonths = 12, ContractEndDate = end,
            CreatedAt = end.AddMonths(-12), IsActive = active, TotalAmountPaid = paid ? 100m : null
        };
        db.TenancyAgreements.Add(tenancy);
        await db.SaveChangesAsync();
        return tenancy;
    }

    [Theory]
    [InlineData(90)]
    [InlineData(30)]
    [InlineData(7)]
    [InlineData(1)]
    public async Task SendsEmailAtEachMilestone(int daysLeft)
    {
        await using var db = CreateContext();
        await SeedAsync(db, daysLeft);
        var email = new RecordingEmail();

        var sent = await CreateJob(db, email).SendDueReminders();

        Assert.Equal(1, sent);
        var message = Assert.Single(email.Sent);
        Assert.Equal("tenant@example.test", message.To);
        Assert.Contains("Test House", message.Subject);
        Assert.Contains("/tenancy", message.Html);
        Assert.Equal(daysLeft, (await db.TenancyReminders.SingleAsync()).DaysBefore);
    }

    [Fact]
    public async Task RunningTwiceTheSameDay_SendsOnlyOnce()
    {
        await using var db = CreateContext();
        await SeedAsync(db, 7);
        var email = new RecordingEmail();
        var job = CreateJob(db, email);

        await job.SendDueReminders();
        await job.SendDueReminders();

        Assert.Single(email.Sent);
    }

    [Fact]
    public async Task NothingDue_SendsNothing()
    {
        await using var db = CreateContext();
        await SeedAsync(db, 60);          // inside the 90-day window and not yet reminded: the only one due
        await SeedAsync(db, 200);         // too far away
        await SeedAsync(db, 5, paid: false);   // never paid
        await SeedAsync(db, 5, active: false); // no longer active
        var email = new RecordingEmail();

        await CreateJob(db, email).SendDueReminders();

        Assert.Single(email.Sent);
    }

    [Fact]
    public async Task EmailFailure_IsRetriedNextRun()
    {
        await using var db = CreateContext();
        await SeedAsync(db, 1);

        await CreateJob(db, new ThrowingEmail()).SendDueReminders();
        Assert.Empty(db.TenancyReminders);

        var email = new RecordingEmail();
        await CreateJob(db, email).SendDueReminders();
        Assert.Single(email.Sent);
    }

    [Fact]
    public async Task ManagersArePushedForOneMonthWeekAndDayButNotThreeMonths()
    {
        await using var db = CreateContext();
        await SeedAsync(db, 90);
        var notifier = new RecordingNotifier();
        await CreateJob(db, new RecordingEmail(), notifier).SendDueReminders();
        Assert.Empty(notifier.Calls);

        await using var db2 = CreateContext();
        await SeedAsync(db2, 7);
        var notifier2 = new RecordingNotifier();
        await CreateJob(db2, new RecordingEmail(), notifier2).SendDueReminders();
        var call = Assert.Single(notifier2.Calls);
        Assert.Equal("/manager/reports", call.Url);
    }

    [Fact]
    public async Task ExpiringReport_ColourCodesAndCounts()
    {
        await using var db = CreateContext();
        var today = DateTime.UtcNow.Date; // ReportsService uses the real clock
        await SeedAsync(db, 3, today: today);
        await SeedAsync(db, 20, today: today);
        await SeedAsync(db, 60, today: today);
        await SeedAsync(db, 120, today: today);   // outside the window
        await SeedAsync(db, 3, paid: false, today: today); // unpaid bookings are not reported
        var report = new ReportsService(db);

        var result = await report.GetExpiringTenanciesAsync(new ManagerDataScope(Guid.NewGuid(), true), 90, 1, 10, default);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(new[] { 3, 20, 60 }, result.Items.Select(i => i.DaysLeft).ToArray());
        Assert.Equal(new[] { ExpirySeverity.Critical, ExpirySeverity.Warning, ExpirySeverity.Notice }, result.Items.Select(i => i.Severity).ToArray());
        Assert.Equal((1, 1, 1), (result.Summary.Critical, result.Summary.Warning, result.Summary.Notice));
        Assert.Equal("Ama Mensah", result.Items[0].TenantName);

        var alerts = await report.GetAlertsAsync(new ManagerDataScope(Guid.NewGuid(), true), null, default);
        Assert.Equal(1, alerts.ExpiringSoon);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingEmail : IEmailSender
    {
        public List<(string To, string Subject, string Html)> Sent { get; } = [];
        public Task SendEmailAsync(string to, string subject, string htmlMessage, string? display = "Campus Hostels")
        {
            Sent.Add((to, subject, htmlMessage));
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingEmail : IEmailSender
    {
        public Task SendEmailAsync(string to, string subject, string htmlMessage, string? display = "Campus Hostels")
            => throw new InvalidOperationException("SMTP unavailable");
    }

    private sealed class RecordingNotifier : IManagerActivityNotifier
    {
        public List<(int PropertyId, string Title, string Body, string Url)> Calls { get; } = [];
        public void Notify(int propertyId, string title, string body, string url) => Calls.Add((propertyId, title, body, url));
    }
}


public class TenancyJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 3, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(Unit Unit, TenancyAgreement Ended, TenancyAgreement Running)> SeedAsync(ApplicationDbContext db)
    {
        var property = new Property { Name = "P", Location = "L" };
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        var unit = new Unit { PropertyId = property.Id, Floor = 1, RoomNumber = "1", MaxNoOfPeople = 2, BedsLeft = 0, Availability = false, Cost = 100m };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        TenancyAgreement Make(DateTime end, bool paid = true, bool active = true) => new()
        {
            TenantId = Guid.NewGuid(), PropertyId = property.Id, UnitId = unit.Id,
            ContractStartDate = end.AddMonths(-6), ContractDurationMonths = 6, ContractEndDate = end,
            IsActive = active, TotalAmountPaid = paid ? 50m : null
        };

        var ended = Make(Now.UtcDateTime.Date.AddDays(-1));
        var running = Make(Now.UtcDateTime.Date.AddDays(30));
        db.TenancyAgreements.AddRange(ended, running, Make(Now.UtcDateTime.Date.AddDays(-40), active: false));
        await db.SaveChangesAsync();
        return (unit, ended, running);
    }

    [Fact]
    public async Task ClosesOnlyExpiredActiveTenancies_AndFreesTheBed()
    {
        await using var db = CreateContext();
        var (unit, ended, running) = await SeedAsync(db);

        await new TenancyJob(db, NullLogger<TenancyJob>.Instance, new Clock(Now)).CheckTenancies();

        Assert.False((await db.TenancyAgreements.FindAsync(ended.Id))!.IsActive);
        Assert.True((await db.TenancyAgreements.FindAsync(running.Id))!.IsActive);
        var reloaded = (await db.Units.FindAsync(unit.Id))!;
        Assert.Equal(1, reloaded.BedsLeft);      // 2 beds, 1 paid tenancy still running
        Assert.True(reloaded.Availability);
    }

    [Fact]
    public async Task LeavesUnitsAloneWhenNothingExpired()
    {
        await using var db = CreateContext();
        var property = new Property { Name = "P", Location = "L" };
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        var unit = new Unit { PropertyId = property.Id, Floor = 1, MaxNoOfPeople = 3, BedsLeft = 2, Availability = true };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        await new TenancyJob(db, NullLogger<TenancyJob>.Instance, new Clock(Now)).CheckTenancies();

        Assert.Equal(2, (await db.Units.FindAsync(unit.Id))!.BedsLeft);
    }

    [Fact]
    public async Task InitialisesMissingBedCounts()
    {
        await using var db = CreateContext();
        var property = new Property { Name = "P", Location = "L" };
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        var unit = new Unit { PropertyId = property.Id, Floor = 1, MaxNoOfPeople = 4, BedsLeft = null };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        await new TenancyJob(db, NullLogger<TenancyJob>.Instance, new Clock(Now)).CheckTenancies();

        Assert.Equal(4, (await db.Units.FindAsync(unit.Id))!.BedsLeft);
    }
}
