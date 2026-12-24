using CampusHostels.API.Domain.Entities;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CampusHostels.API.Infrastructure.Repositories;

public interface IPropertyRepository
{
    Task<IEnumerable<Property>> GetAllAsync();
    Task<int> CountAsync(CancellationToken cancellationToken = default);
    Task<IEnumerable<Property>> GetPageAsync(int skip, int pageSize, CancellationToken cancellationToken = default);
    Task<IEnumerable<Property>> GetForManagerAsync(Guid? ownerManagerId, CancellationToken cancellationToken = default);
    Task<Property?> GetByIdAsync(int id);
    Task AddAsync(Property property);
    Task SaveChangesAsync();
}
