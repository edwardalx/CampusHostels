using System;
using System.Threading;
using System.Threading.Tasks;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Models;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CampusHostels.Infrastructure.Tests;

public class ManagedPaymentsServiceTests
{
    [Fact]
    public async Task GetManagedAsync_UsesManagerScope_AndKeepsSummaryIndependentOfSearch()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApplicationDbContext(options);

        var managerId = Guid.NewGuid();
        var aliceTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var ownProperty = new Property
        {
            Name = "Managed Residence",
            Location = "Accra",
            OwnerManagerId = managerId
        };
        var otherProperty = new Property
        {
            Name = "Other Residence",
            Location = "Kumasi",
            OwnerManagerId = Guid.NewGuid()
        };
        var alice = new User
        {
            TenantId = aliceTenantId,
            PhoneNumber = "0240000001",
            FirstName = "Alice",
            LastName = "Tenant",
            Email = "alice@example.test",
            PasswordHash = "not-a-real-password-hash"
        };
        var otherTenant = new User
        {
            TenantId = otherTenantId,
            PhoneNumber = "0240000002",
            FirstName = "Bob",
            LastName = "Tenant",
            Email = "bob@example.test",
            PasswordHash = "not-a-real-password-hash"
        };
        db.Properties.AddRange(ownProperty, otherProperty);
        db.Users.AddRange(alice, otherTenant);
        await db.SaveChangesAsync();

        var ownUnit = new Unit { PropertyId = ownProperty.Id, Floor = 1, RoomNumber = "A1" };
        var otherUnit = new Unit { PropertyId = otherProperty.Id, Floor = 1, RoomNumber = "B1" };
        db.Units.AddRange(ownUnit, otherUnit);
        await db.SaveChangesAsync();

        var paidAt = DateTime.UtcNow;
        db.Payments.AddRange(
            new Payment
            {
                Email = alice.Email,
                Amount = 150,
                Currency = "GHS",
                Reference = "own-success",
                Status = PaymentStatus.Success,
                CreatedAt = paidAt,
                PaidAt = paidAt,
                UnitId = ownUnit.Id,
                TenantId = aliceTenantId
            },
            new Payment
            {
                Email = otherTenant.Email,
                Amount = 50,
                Currency = "GHS",
                Reference = "own-pending",
                Status = PaymentStatus.Pending,
                UnitId = ownUnit.Id,
                TenantId = otherTenantId
            },
            new Payment
            {
                Email = "outside@example.test",
                Amount = 75,
                Currency = "GHS",
                Reference = "other-failed",
                Status = PaymentStatus.Failed,
                UnitId = otherUnit.Id,
                TenantId = Guid.NewGuid()
            });
        await db.SaveChangesAsync();

        var service = new ManagedPaymentsService(db);
        var response = await service.GetManagedAsync(
            new ManagerDataScope(managerId, IsSuperManager: false),
            sortKey: "date",
            descending: true,
            search: "alice",
            page: 1,
            pageSize: 25,
            CancellationToken.None);

        Assert.Single(response.Items);
        Assert.Equal(ownProperty.Id, response.Items[0].PropertyId);
        Assert.Equal("Alice Tenant", response.Items[0].TenantName);
        Assert.Equal(1, response.TotalCount);
        Assert.Equal(1, response.Summary.Pending);
        Assert.Equal(0, response.Summary.Failed);
        Assert.Equal(150m, response.Summary.CollectedThisYearByCurrency["GHS"]);
    }
}
