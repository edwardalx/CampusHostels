using CampusHostels.API.Domain.Entities;
using CampusHostels.API.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CampusHostels.API.Infrastructure.Repositories;

public sealed class EfManagerPushSubscriptionRepository : IManagerPushSubscriptionRepository
{
    private readonly ApplicationDbContext _db;

    public EfManagerPushSubscriptionRepository(ApplicationDbContext db) => _db = db;

    public async Task<bool> UpsertAsync(Guid managerId, string endpoint, string p256dh, string auth, int maxSubscriptions, CancellationToken cancellationToken)
    {
        var existing = await _db.ManagerPushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, cancellationToken);
        if (existing is not null)
        {
            existing.ManagerId = managerId;
            existing.P256dh = p256dh;
            existing.Auth = auth;
        }
        else
        {
            if (await _db.ManagerPushSubscriptions.CountAsync(s => s.ManagerId == managerId, cancellationToken) >= maxSubscriptions)
                return false;

            _db.ManagerPushSubscriptions.Add(new ManagerPushSubscription
            {
                ManagerId = managerId,
                Endpoint = endpoint,
                P256dh = p256dh,
                Auth = auth
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task RemoveAsync(Guid managerId, string endpoint, CancellationToken cancellationToken)
    {
        await _db.ManagerPushSubscriptions
            .Where(s => s.ManagerId == managerId && s.Endpoint == endpoint)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
