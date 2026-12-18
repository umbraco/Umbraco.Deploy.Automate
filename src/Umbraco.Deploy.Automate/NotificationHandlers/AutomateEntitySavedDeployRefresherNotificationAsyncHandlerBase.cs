using Umbraco.Automate.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Deploy.Core;
using Umbraco.Deploy.Core.Connectors.ServiceConnectors;
using Umbraco.Deploy.Core.NotificationHandlers;
using Umbraco.Deploy.Infrastructure.Disk;
using Umbraco.Extensions;

namespace Umbraco.Deploy.Automate.NotificationHandlers;

/// <summary>
/// Base class for handling saved notifications for Umbraco.Automate entities.
/// Writes the artifacts to disk and updates their signatures, also during Deploy operations.
/// </summary>
// TODO (V20): Make this class internal.
public abstract class AutomateEntitySavedDeployRefresherNotificationAsyncHandlerBase<TEntity, TNotification>
    : DeployRefresherNotificationAsyncHandlerBase<TEntity, TNotification>
    where TEntity : class, IAutomateEntity
    where TNotification : INotification
{
    private readonly IServiceConnectorFactory _serviceConnectorFactory;
    private readonly IDiskEntityService _diskEntityService;
    private readonly ISignatureService _signatureService;
    private readonly string _entityType;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    protected AutomateEntitySavedDeployRefresherNotificationAsyncHandlerBase(
        IServiceConnectorFactory serviceConnectorFactory,
        IDiskEntityService diskEntityService,
        ISignatureService signatureService,
        string entityType)
    {
        _serviceConnectorFactory = serviceConnectorFactory;
        _diskEntityService = diskEntityService;
        _signatureService = signatureService;
        _entityType = entityType;
    }

    /// <summary>
    /// Extracts the entity from the notification.
    /// </summary>
    protected abstract TEntity GetEntity(TNotification notification);

    /// <inheritdoc />
    /// <remarks>
    /// Keeps only the last saved version of each entity, because a Deploy operation can save the same entity more than once
    /// and Deploy stores the first signature per UDI.
    /// </remarks>
    protected override IEnumerable<TEntity> GetEntities(IEnumerable<TNotification> notifications)
        => notifications.Select(GetEntity).Reverse().DistinctBy(x => x.Id);

    /// <inheritdoc />
    protected override async Task HandleAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken)
    {
        var artifacts = await _serviceConnectorFactory
            .GetArtifactsAsync(_entityType, entities, new DictionaryCache(), cancellationToken)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        await _diskEntityService.WriteArtifactsAsync(artifacts, cancellationToken).ConfigureAwait(false);

        _signatureService.SetSignatures(artifacts);
    }
}
