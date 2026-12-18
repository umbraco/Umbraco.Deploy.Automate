using Umbraco.Automate.Core.Models;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Deploy.Core;
using Umbraco.Deploy.Core.NotificationHandlers;
using Umbraco.Deploy.Infrastructure.Disk;

namespace Umbraco.Deploy.Automate.NotificationHandlers;

/// <summary>
/// Base class for handling deleted notifications for Umbraco.Automate entities.
/// Removes the artifacts from disk and clears their signatures, also during Deploy operations.
/// </summary>
// TODO (V20): Make this class internal.
public abstract class AutomateEntityDeletedDeployRefresherNotificationAsyncHandlerBase<TEntity, TNotification>
    : DeployRefresherNotificationAsyncHandlerBase<Guid, TNotification>
    where TEntity : class, IAutomateEntity
    where TNotification : INotification
{
    private readonly IDiskEntityService _diskEntityService;
    private readonly ISignatureService _signatureService;
    private readonly string _entityType;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    protected AutomateEntityDeletedDeployRefresherNotificationAsyncHandlerBase(
        IDiskEntityService diskEntityService,
        ISignatureService signatureService,
        string entityType)
    {
        _diskEntityService = diskEntityService;
        _signatureService = signatureService;
        _entityType = entityType;
    }

    /// <summary>
    /// Extracts the entity ID from the notification.
    /// </summary>
    protected abstract Guid GetEntityId(TNotification notification);

    /// <inheritdoc />
    protected override IEnumerable<Guid> GetEntities(IEnumerable<TNotification> notifications)
        => notifications.Select(GetEntityId).Distinct();

    /// <inheritdoc />
    protected override Task HandleAsync(IEnumerable<Guid> entities, CancellationToken cancellationToken)
    {
        var entityIds = entities.ToList();

        _diskEntityService.DeleteArtifacts(
            entityIds,
            id => Udi.Create(_entityType, id),
            _ => $"Deleted {_entityType}");

        _signatureService.ClearSignatures(entityIds.Select(id => Udi.Create(_entityType, id)));

        return Task.CompletedTask;
    }
}
