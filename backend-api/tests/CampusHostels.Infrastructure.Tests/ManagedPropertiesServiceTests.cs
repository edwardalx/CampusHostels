using System;
using System.Linq;
using System.Threading.Tasks;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Domain.Enums;
using CampusHostels.API.Infrastructure.Data;
using CampusHostels.API.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CampusHostels.Infrastructure.Tests;

public sealed class ManagedPropertiesServiceTests
{
    [Fact]
    public async Task GetManagedAsync_ScopesOwnerAndCalculatesOccupancyAndRevenue()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApplicationDbContext(options);
        var ownerManagerId = Guid.NewGuid();
        var otherManagerId = Guid.NewGuid();
        var property = new Property
        {
            Name = "Owned hostel",
            Location = "Accra",
            OwnerManagerId = ownerManagerId,
            Units =
            [
                new Unit { RoomNumber = "A1", Cost = 500m },
                new Unit { RoomNumber = "A2", Cost = 700m }
            ]
        };
        var otherProperty = new Property
        {
            Name = "Other hostel",
            Location = "Kumasi",
            OwnerManagerId = otherManagerId
        };
        db.Properties.AddRange(property, otherProperty);
        await db.SaveChangesAsync();

        var activeUnit = property.Units.First();
        var now = DateTime.UtcNow;
        db.TenancyAgreements.Add(new TenancyAgreement
        {
            TenantId = Guid.NewGuid(),
            PropertyId = property.Id,
            UnitId = activeUnit.Id,
            IsActive = true,
            TotalAmountPaid = 100m,
            ContractStartDate = now.AddDays(-1),
            ContractEndDate = now.AddMonths(1)
        });
        db.Payments.AddRange(
            new Payment
            {
                UnitId = activeUnit.Id,
                TenantId = Guid.NewGuid(),
                Amount = 125m,
                Currency = "GHS",
                Status = PaymentStatus.Success,
                PaidAt = now
            },
            new Payment
            {
                UnitId = activeUnit.Id,
                TenantId = Guid.NewGuid(),
                Amount = 50m,
                Currency = "USD",
                Status = PaymentStatus.Success,
                PaidAt = now
            });
        await db.SaveChangesAsync();

        var service = new ManagedPropertiesService(db, new EfPropertyRepository(db));

        var result = await service.GetManagedAsync(ownerManagerId);

        var managedProperty = Assert.Single(result);
        Assert.Equal(property.Id, managedProperty.Id);
        Assert.Equal(1, managedProperty.OccupiedRooms);
        Assert.Equal(50m, managedProperty.OccupancyPercentage);
        Assert.Equal(500m, managedProperty.StartingPrice);
        Assert.Equal(125m, managedProperty.RevenueByCurrency["GHS"]);
        Assert.Equal(50m, managedProperty.RevenueByCurrency["USD"]);
    }
}
