using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CampusHostels.Infrastructure.Tests;

public class ManagedTenantsServiceTests
{
    [Fact]
    public async Task GetManagedAsync_RestrictsOwnerScope_AndCountsActiveAndEndingContracts()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApplicationDbContext(options);

        var managerId = Guid.NewGuid();
        var ownProperty = new Property
        {
            Name = "Managed Residence",
            Location = "Accra",
            OwnerManagerId = managerId
        };
        var outsideProperty = new Property
        {
            Name = "Outside Residence",
            Location = "Kumasi",
            OwnerManagerId = Guid.NewGuid()
        };
        var endingTenant = NewTenant("Alice", "Ending");
        var activeTenant = NewTenant("Bob", "Active");
        var outsideTenant = NewTenant("Carol", "Outside");
        db.Properties.AddRange(ownProperty, outsideProperty);
        db.Users.AddRange(endingTenant, activeTenant, outsideTenant);
        await db.SaveChangesAsync();

        var endingUnit = NewUnit(ownProperty.Id, "A1");
        var activeUnit = NewUnit(ownProperty.Id, "A2");
        var outsideUnit = NewUnit(outsideProperty.Id, "B1");
        db.Units.AddRange(endingUnit, activeUnit, outsideUnit);
        await db.SaveChangesAsync();

        var today = DateTime.UtcNow.Date;
        db.TenancyAgreements.AddRange(
            NewTenancy(endingTenant.TenantId, ownProperty.Id, endingUnit.Id, today.AddDays(-30), today.AddMonths(2)),
            NewTenancy(activeTenant.TenantId, ownProperty.Id, activeUnit.Id, today.AddDays(-60), null),
            NewTenancy(outsideTenant.TenantId, outsideProperty.Id, outsideUnit.Id, today.AddDays(-20), today.AddMonths(1)));
        await db.SaveChangesAsync();

        var service = new ManagedTenantsService(db);
        var result = await service.GetManagedAsync(
            new ManagerDataScope(managerId, IsSuperManager: false),
            sortByStartDate: false,
            descending: false,
            page: 1,
            pageSize: 25,
            CancellationToken.None);

        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Summary.ActiveContracts);
        Assert.Equal(1, result.Summary.EndingSoon);
        Assert.All(result.Items, item => Assert.Equal(ownProperty.Id, item.PropertyId));
        Assert.Contains(result.Items, item => item.Status == "EndingSoon");
        Assert.Contains(result.Items, item => item.Status == "Active");
        Assert.DoesNotContain(result.Items, item => item.FirstName == "Carol");
    }

    private static User NewTenant(string firstName, string lastName) =>
        new()
        {
            TenantId = Guid.NewGuid(),
            PhoneNumber = $"024{Guid.NewGuid():N}"[..13],
            FirstName = firstName,
            LastName = lastName,
            Email = $"{Guid.NewGuid():N}@example.test",
            PasswordHash = "not-a-real-password-hash"
        };

    private static Unit NewUnit(int propertyId, string roomNumber) =>
        new() { PropertyId = propertyId, Floor = 1, RoomNumber = roomNumber };

    private static TenancyAgreement NewTenancy(
        Guid tenantId,
        int propertyId,
        int unitId,
        DateTime contractStartDate,
        DateTime? contractEndDate) =>
        new()
        {
            TenantId = tenantId,
            PropertyId = propertyId,
            UnitId = unitId,
            ContractStartDate = contractStartDate,
            ContractDurationMonths = 12,
            ContractEndDate = contractEndDate,
            IsActive = true,
            TotalAmountPaid = 100
        };
}
