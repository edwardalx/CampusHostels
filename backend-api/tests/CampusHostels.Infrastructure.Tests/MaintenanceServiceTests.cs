using System;
using System.Threading;
using System.Threading.Tasks;
using CampusHostels.API.Application.DTOs;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CampusHostels.Infrastructure.Tests;

public class MaintenanceServiceTests
{
    [Fact]
    public async Task CreateAsync_RequiresTenantOwnedCurrentTenancy_AndNotifiesAfterCreation()
    {
        await using var db = CreateContext();
        var fixture = await SeedCurrentTenancyAsync(db);
        var notifier = new RecordingNotifier();
        var service = new MaintenanceService(db, notifier);

        var denied = await service.CreateAsync(
            Guid.NewGuid(),
            new MaintenanceCreateDto
            {
                TenancyAgreementId = fixture.TenancyId,
                Category = MaintenanceCategory.Plumbing,
                Title = "  Leaking sink  ",
                Description = "  The kitchen sink is leaking.  "
            },
            CancellationToken.None);

        Assert.Equal(MaintenanceCreateOutcome.TenancyUnavailable, denied.Outcome);
        Assert.Empty(await db.MaintenanceRequests.ToListAsync());
        Assert.Null(notifier.PropertyId);

        var created = await service.CreateAsync(
            fixture.TenantId,
            new MaintenanceCreateDto
            {
                TenancyAgreementId = fixture.TenancyId,
                Category = MaintenanceCategory.Plumbing,
                Title = "  Leaking sink  ",
                Description = "  The kitchen sink is leaking.  "
            },
            CancellationToken.None);

        Assert.Equal(MaintenanceCreateOutcome.Created, created.Outcome);
        Assert.NotNull(created.RequestId);
        var request = await db.MaintenanceRequests.SingleAsync();
        Assert.Equal("Leaking sink", request.Title);
        Assert.Equal("The kitchen sink is leaking.", request.Description);
        Assert.Equal(fixture.PropertyId, notifier.PropertyId);
    }

    [Fact]
    public async Task UpdateStatusAsync_EnforcesManagerScope_AndClearsResolvedAtWhenReopened()
    {
        await using var db = CreateContext();
        var fixture = await SeedCurrentTenancyAsync(db);
        var request = new MaintenanceRequest
        {
            TenantId = fixture.TenantId,
            TenancyAgreementId = fixture.TenancyId,
            PropertyId = fixture.PropertyId,
            UnitId = fixture.UnitId,
            Category = MaintenanceCategory.Electrical,
            Title = "Broken light",
            Description = "The bedroom light does not turn on."
        };
        db.MaintenanceRequests.Add(request);
        await db.SaveChangesAsync();

        var service = new MaintenanceService(db, new RecordingNotifier());
        var denied = await service.UpdateStatusAsync(
            new ManagerDataScope(Guid.NewGuid(), IsSuperManager: false),
            request.Id,
            MaintenanceStatus.Resolved,
            CancellationToken.None);

        Assert.Null(denied);
        Assert.Equal(MaintenanceStatus.Open, (await db.MaintenanceRequests.FindAsync(request.Id))!.Status);

        var resolved = await service.UpdateStatusAsync(
            new ManagerDataScope(fixture.ManagerId, IsSuperManager: false),
            request.Id,
            MaintenanceStatus.Resolved,
            CancellationToken.None);

        Assert.NotNull(resolved);
        Assert.Equal(nameof(MaintenanceStatus.Resolved), resolved.Status);
        Assert.NotNull((await db.MaintenanceRequests.FindAsync(request.Id))!.ResolvedAt);

        var reopened = await service.UpdateStatusAsync(
            new ManagerDataScope(fixture.ManagerId, IsSuperManager: false),
            request.Id,
            MaintenanceStatus.InProgress,
            CancellationToken.None);

        Assert.Equal(nameof(MaintenanceStatus.InProgress), reopened!.Status);
        Assert.Null((await db.MaintenanceRequests.FindAsync(request.Id))!.ResolvedAt);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task<MaintenanceFixture> SeedCurrentTenancyAsync(ApplicationDbContext db)
    {
        var tenantId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var user = new User
        {
            TenantId = tenantId,
            PhoneNumber = "0240000000",
            FirstName = "Test",
            LastName = "Tenant",
            Email = $"{Guid.NewGuid():N}@example.test",
            PasswordHash = "not-a-real-password-hash",
            IsActive = true
        };
        var property = new Property
        {
            Name = $"Test Property {Guid.NewGuid():N}",
            Location = "Accra",
            OwnerManagerId = managerId
        };
        db.Users.Add(user);
        db.Properties.Add(property);
        await db.SaveChangesAsync();

        var unit = new Unit
        {
            PropertyId = property.Id,
            Floor = 1,
            RoomNumber = "A1"
        };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        var tenancy = new TenancyAgreement
        {
            TenantId = tenantId,
            PropertyId = property.Id,
            UnitId = unit.Id,
            ContractStartDate = DateTime.UtcNow.AddDays(-1),
            ContractDurationMonths = 12,
            ContractEndDate = DateTime.UtcNow.AddMonths(11),
            IsActive = true,
            TotalAmountPaid = 100
        };
        db.TenancyAgreements.Add(tenancy);
        await db.SaveChangesAsync();

        return new MaintenanceFixture(tenantId, managerId, property.Id, unit.Id, tenancy.Id);
    }

    private sealed record MaintenanceFixture(Guid TenantId, Guid ManagerId, int PropertyId, int UnitId, int TenancyId);

    private sealed class RecordingNotifier : IManagerActivityNotifier
    {
        public int? PropertyId { get; private set; }

        public void Notify(int propertyId, string title, string body, string url)
        {
            PropertyId = propertyId;
        }
    }
}
