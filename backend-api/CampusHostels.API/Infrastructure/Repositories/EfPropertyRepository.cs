using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CampusHostels.API.Infrastructure.Repositories;

public class EfPropertyRepository : IPropertyRepository
{
    private readonly ApplicationDbContext _db;

    public EfPropertyRepository(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task AddAsync(Property property)
    {
        await _db.Properties.AddAsync(property);
    }

    public async Task<IEnumerable<Property>> GetAllAsync()
    {
        return await _db.Properties.AsNoTracking().Include(p => p.Images).OrderBy(p => p.Id).ToListAsync();
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        _db.Properties.AsNoTracking().CountAsync(cancellationToken);

    public async Task<IEnumerable<Property>> GetPageAsync(int skip, int pageSize, CancellationToken cancellationToken = default) =>
        await _db.Properties
            .AsNoTracking()
            .Include(property => property.Images)
            .OrderBy(property => property.Id)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

    public async Task<IEnumerable<Property>> GetForManagerAsync(Guid? ownerManagerId, CancellationToken cancellationToken = default)
    {
        var query = _db.Properties
            .AsNoTracking()
            .Include(property => property.Units)
            .AsQueryable();

        if (ownerManagerId.HasValue)
        {
            query = query.Where(property => property.OwnerManagerId == ownerManagerId.Value);
        }

        return await query.OrderBy(property => property.Id).ToListAsync(cancellationToken);
    }

    public async Task<Property?> GetByIdAsync(int id)
    {
        return await _db.Properties.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task SaveChangesAsync()
    {
        await _db.SaveChangesAsync();
    }
}
