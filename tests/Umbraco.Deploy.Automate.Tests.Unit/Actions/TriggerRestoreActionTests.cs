using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using Umbraco.Automate.Testing;
using Umbraco.Cms.Core.Deploy;
using Umbraco.Deploy.Automate.Actions;
using Umbraco.Deploy.Core.Configuration;
using Umbraco.Deploy.Core.Configuration.DeployConfiguration;
using Umbraco.Deploy.Core.Configuration.DeployProjectConfiguration;
using Umbraco.Deploy.Core.Environments;
using Umbraco.Deploy.Infrastructure.Environments;
using Umbraco.Deploy.Infrastructure.Work;

namespace Umbraco.Deploy.Automate.Tests.Unit.Actions;

public class TriggerRestoreActionTests
{
    private static readonly Workspace Live = new("Live", "live", "https://live.example.com/")
    {
        Id = Guid.NewGuid(),
    };

    private readonly Mock<IWorkspaces> _workspaces = new();
    private readonly Mock<IWorkItemFactory> _workItemFactory = new();

    public TriggerRestoreActionTests()
        => _workspaces.Setup(x => x.GetRestoreWorkspaces()).Returns([Live]);

    [Theory]
    [InlineData("https://LIVE.example.com")]
    [InlineData("https://live.example.com/")]
    [InlineData("https://live.example.com/?token=abc")]
    [InlineData("https://live.example.com/umbraco/backoffice/deploy/environment")]
    public async Task TriggerRestore_FromAWorkspace_UsesItsEnvironmentApi(string sourceUrl)
    {
        IEnvironmentInfo? source = null;
        _workItemFactory
            .Setup(x => x.CreateTargetRestore(
                It.IsAny<CurrentEnvironment>(),
                It.IsAny<IEnvironmentInfo>(),
                It.IsAny<ISet<string>>(),
                It.IsAny<ISet<string>>(),
                It.IsAny<ISet<string>>(),
                It.IsAny<ISet<string>>(),
                It.IsAny<bool>()))
            .Callback<CurrentEnvironment, IEnvironmentInfo, ISet<string>, ISet<string>, ISet<string>, ISet<string>, bool>(
                (_, environment, _, _, _, _, _) => source = environment)
            .Throws(new InvalidOperationException("stop"));

        await Should.ThrowAsync<InvalidOperationException>(() => ExecuteTriggerRestoreAsync(sourceUrl));

        source.ShouldNotBeNull().Uri.ToString().ShouldBe("https://live.example.com" + DeployAutomateConstants.EnvironmentApi.RootPath);
    }

    private async Task ExecuteTriggerRestoreAsync(string sourceUrl)
        => await ActionTestHarness.For<TriggerRestoreAction>()
            .WithSettings(new TriggerRestoreSettings { SourceUrl = sourceUrl })
            .WithService(CreateCurrentEnvironment())
            .WithService(_workItemFactory.Object)
            .WithService<IExtractEnvironmentInfo>(new ConfigurationEnvironmentInfoExtractor(_workspaces.Object))
            .WithService(CreateFileTypes())
            .WithService(Options.Create(new DeploySettings()))
            .ExecuteAsync();

    private static IFileTypeCollection CreateFileTypes()
    {
        var fileTypes = new Mock<IFileTypeCollection>();
        fileTypes.Setup(x => x.GetEntityTypes()).Returns(new List<string>());
        return fileTypes.Object;
    }

    // The action only passes the environment on, and these paths never reach it
    private static CurrentEnvironment CreateCurrentEnvironment()
        => (CurrentEnvironment)RuntimeHelpers.GetUninitializedObject(typeof(CurrentEnvironment));
}
