using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CampusHostels.API.Infrastructure.Repositories;

public class EfUnitRepository : IUnitRepository
{
    private readonly ApplicationDbContext _db;

    public EfUnitRepository(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task AddAsync(Unit unit)
    {
        await _db.Units.AddAsync(unit);
    }

    public async Task<Unit?> GetByIdAsync(int id)
    {
        return await _db.Units.Include(unit => unit.Images).AsNoTracking().FirstOrDefaultAsync(unit => unit.Id == id);
    }

    public async Task<IEnumerable<Unit>> GetByPropertyIdAsync(int propertyId)
    {
        return await _db.Units
            .Include(unit => unit.Images)
            .Where(unit => unit.PropertyId == propertyId)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<IEnumerable<Unit>> GetPageByPropertyIdAsync(int propertyId, int skip, int pageSize, CancellationToken cancellationToken = default)
    {
        return await _db.Units
            .Include(unit => unit.Images)
            .Where(unit => unit.PropertyId == propertyId)
            .OrderBy(unit => unit.Id)
            .Skip(skip)
            .Take(pageSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountByPropertyIdAsync(int propertyId, CancellationToken cancellationToken = default) =>
        _db.Units.AsNoTracking().CountAsync(unit => unit.PropertyId == propertyId, cancellationToken);

    public Task<int> CountAvailableByPropertyIdAsync(int propertyId, CancellationToken cancellationToken = default) =>
        _db.Units.AsNoTracking().CountAsync(unit => unit.PropertyId == propertyId && unit.Availability, cancellationToken);

    public async Task <IEnumerable<Unit>> GetAllUnitsAsync()
    {
        return await _db.Units.ToListAsync();
    }

    public async Task SaveChangesAsync()
    {
        await _db.SaveChangesAsync();
    }

}
