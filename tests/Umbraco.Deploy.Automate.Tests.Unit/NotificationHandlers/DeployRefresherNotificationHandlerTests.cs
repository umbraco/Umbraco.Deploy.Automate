using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Umbraco.Automate.Core.Notifications;
using Umbraco.Automate.Core.Workspaces;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Deploy;
using Umbraco.Cms.Core.Events;
using Umbraco.Deploy.Automate.NotificationHandlers;
using Umbraco.Deploy.Core;
using Umbraco.Deploy.Core.Connectors.ServiceConnectors;
using Umbraco.Deploy.Core.NotificationHandlers;
using Umbraco.Deploy.Infrastructure.Disk;

namespace Umbraco.Deploy.Automate.Tests.Unit.NotificationHandlers;

public class DeployRefresherNotificationHandlerTests
{
    private readonly Mock<IServiceConnectorFactory> _factory = new();
    private readonly Mock<IServiceConnector> _connector = new();
    private readonly Mock<IDiskEntityService> _disk = new();
    private readonly Mock<ISignatureService> _signatures = new();
    private readonly List<object?> _requestedEntities = [];

    public DeployRefresherNotificationHandlerTests()
    {
        UdiParser.RegisterUdiType(DeployAutomateConstants.UdiEntityType.Workspace, UdiType.GuidUdi);

        _connector
            .Setup(x => x.GetArtifactAsync(It.IsAny<object?>(), It.IsAny<IContextCache>(), It.IsAny<CancellationToken>()))
            .Callback<object?, IContextCache, CancellationToken>((entity, _, _) => _requestedEntities.Add(entity))
            .ReturnsAsync(() => Mock.Of<IArtifact>());
        _factory.Setup(x => x.GetConnector(It.IsAny<string>())).Returns(_connector.Object);
    }

    // Deploy's scoped notification publisher only publishes to Deploy refreshers (and other distributed cache handlers)
    // during a Deploy operation, so a plain notification handler would silently be skipped on restore, import and apply.
    [Fact]
    public void Compose_RegistersOnlyDeployRefreshersForAutomateNotifications()
    {
        var builder = new UmbracoBuilder(
            new ServiceCollection(),
            new ConfigurationBuilder().Build(),
            new TypeLoader(Mock.Of<ITypeFinder>(), NullLogger<TypeLoader>.Instance));

        new DeployAutomateComposer().Compose(builder);

        var handlerTypes = builder.Services
            .Where(x => x.ServiceType.IsGenericType
                && x.ServiceType.GetGenericTypeDefinition() == typeof(INotificationAsyncHandler<>)
                && x.ServiceType.GenericTypeArguments[0].Namespace == typeof(WorkspaceSavedNotification).Namespace)
            .Select(x => x.ImplementationType)
            .ToList();

        handlerTypes.Count.ShouldBe(8);
        handlerTypes.ShouldAllBe(x => x != null && typeof(IDeployRefresherNotificationHandler).IsAssignableFrom(x));
    }

    [Fact]
    public async Task Saving_WritesTheArtifactsAndSetsTheirSignatures()
    {
        await CreateSavedHandler().HandleAsync(Saved(NewWorkspace(Guid.NewGuid())), default);

        _disk.Verify(x => x.WriteArtifactsAsync(It.Is<IEnumerable<IArtifact>>(a => a.Count() == 1), It.IsAny<CancellationToken>()), Times.Once);
        _signatures.Verify(x => x.SetSignatures(It.Is<IEnumerable<IArtifactSignature>>(a => a.Count() == 1)), Times.Once);
    }

    [Fact]
    public async Task Saving_ABatch_WritesAndSetsSignaturesOnce()
    {
        await CreateSavedHandler().HandleAsync(
            [Saved(NewWorkspace(Guid.NewGuid())), Saved(NewWorkspace(Guid.NewGuid())), Saved(NewWorkspace(Guid.NewGuid()))],
            default);

        _requestedEntities.Count.ShouldBe(3);
        _disk.Verify(x => x.WriteArtifactsAsync(It.Is<IEnumerable<IArtifact>>(a => a.Count() == 3), It.IsAny<CancellationToken>()), Times.Once);
        _signatures.Verify(x => x.SetSignatures(It.Is<IEnumerable<IArtifactSignature>>(a => a.Count() == 3)), Times.Once);
    }

    // Deploy creates every workspace group without a parent, then saves it again to reparent it, in the same operation.
    // Deploy stores the first signature per UDI, so only the last save may reach the connector.
    [Fact]
    public async Task Saving_TheSameEntityTwiceInABatch_UsesTheLastSave()
    {
        var id = Guid.NewGuid();
        var first = NewWorkspace(id);
        var last = NewWorkspace(id);

        await CreateSavedHandler().HandleAsync([Saved(first), Saved(last)], default);

        _requestedEntities.ShouldHaveSingleItem().ShouldBeSameAs(last);
        _signatures.Verify(x => x.SetSignatures(It.Is<IEnumerable<IArtifactSignature>>(a => a.Count() == 1)), Times.Once);
    }

    [Fact]
    public async Task Deleting_DeletesTheArtifactsAndClearsTheirSignatures()
    {
        var id = Guid.NewGuid();

        await CreateDeletedHandler().HandleAsync(Deleted(NewWorkspace(id)), default);

        _disk.Verify(x => x.DeleteArtifacts(It.Is<IEnumerable<IArtifact>>(a => a.Single().Udi == WorkspaceUdi(id))), Times.Once);
        _signatures.Verify(x => x.ClearSignatures(It.Is<IEnumerable<Udi>>(u => u.SequenceEqual(new[] { WorkspaceUdi(id) }))), Times.Once);
    }

    [Fact]
    public async Task Deleting_ABatch_DeletesAndClearsEachEntityOnce()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();

        await CreateDeletedHandler().HandleAsync([Deleted(NewWorkspace(id1)), Deleted(NewWorkspace(id2)), Deleted(NewWorkspace(id1))], default);

        _disk.Verify(x => x.DeleteArtifacts(It.Is<IEnumerable<IArtifact>>(a => a.Count() == 2)), Times.Once);
        _signatures.Verify(x => x.ClearSignatures(It.Is<IEnumerable<Udi>>(u => u.SequenceEqual(new[] { WorkspaceUdi(id1), WorkspaceUdi(id2) }))), Times.Once);
    }

    private WorkspaceSavedDeployRefresherNotificationAsyncHandler CreateSavedHandler()
        => new(_factory.Object, _disk.Object, _signatures.Object);

    private WorkspaceDeletedDeployRefresherNotificationAsyncHandler CreateDeletedHandler()
        => new(_disk.Object, _signatures.Object);

    private static Workspace NewWorkspace(Guid id) => new() { Id = id, Alias = "w", Name = "W" };

    private static WorkspaceSavedNotification Saved(Workspace workspace) => new(workspace, new EventMessages());

    private static WorkspaceDeletedNotification Deleted(Workspace workspace) => new(workspace, new EventMessages());

    private static Udi WorkspaceUdi(Guid id) => Udi.Create(DeployAutomateConstants.UdiEntityType.Workspace, id);
}
