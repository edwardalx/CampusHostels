using CampusHostels.API.Application.DTOs;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CampusHostels.API.Application.Interfaces;

public interface IManagedPropertiesService
{
    Task<IReadOnlyList<ManagedPropertyDto>> GetManagedAsync(Guid? ownerManagerId, CancellationToken cancellationToken = default);
}
