using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Infrastructure.Repositories;

namespace CampusHostels.API.Application.Services;

public sealed class ManagerPushSubscriptionService : IManagerPushSubscriptionService
{
    private const int MaxSubscriptionsPerManager = 10;
    private readonly IManagerPushSubscriptionRepository _repository;

    public ManagerPushSubscriptionService(IManagerPushSubscriptionRepository repository) => _repository = repository;

    public Task<bool> SubscribeAsync(Guid managerId, string endpoint, string p256dh, string auth, CancellationToken cancellationToken) =>
        _repository.UpsertAsync(managerId, endpoint, p256dh, auth, MaxSubscriptionsPerManager, cancellationToken);

    public Task UnsubscribeAsync(Guid managerId, string endpoint, CancellationToken cancellationToken) =>
        _repository.RemoveAsync(managerId, endpoint, cancellationToken);
}
