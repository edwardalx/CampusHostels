using CampusHostels.API.Domain.Entities;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CampusHostels.API.Infrastructure.Repositories;

public interface IUnitRepository
{
    Task<IEnumerable<Unit>> GetByPropertyIdAsync(int propertyId);
    Task<IEnumerable<Unit>> GetPageByPropertyIdAsync(int propertyId, int skip, int pageSize, CancellationToken cancellationToken = default);
    Task<int> CountByPropertyIdAsync(int propertyId, CancellationToken cancellationToken = default);
    Task<int> CountAvailableByPropertyIdAsync(int propertyId, CancellationToken cancellationToken = default);
    Task<Unit?> GetByIdAsync(int id);
    Task<IEnumerable<Unit>>GetAllUnitsAsync();
    Task AddAsync(Unit unit);
    Task SaveChangesAsync();

}
