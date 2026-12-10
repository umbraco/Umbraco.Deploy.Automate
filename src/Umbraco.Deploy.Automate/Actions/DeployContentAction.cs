using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Umbraco.Automate.Core.Actions;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Deploy;
using Umbraco.Cms.Core.Hosting;
using Umbraco.Deploy.Automate.Extensions;
using Umbraco.Deploy.Core.Configuration;
using Umbraco.Deploy.Core.Configuration.DeployConfiguration;
using Umbraco.Deploy.Core.Environments;
using Umbraco.Deploy.Core.Exceptions;
using Umbraco.Deploy.Infrastructure;
using Umbraco.Deploy.Infrastructure.Core;
using Umbraco.Deploy.Infrastructure.Environments;
using Umbraco.Deploy.Infrastructure.Work;

using UmbracoConstants = Umbraco.Cms.Core.Constants;

namespace Umbraco.Deploy.Automate.Actions;

/// <summary>
/// Starts a content transfer (deploy) of a specific item to a target environment.
/// </summary>
[Action("umbracoDeploy.deployContent", "Start Content Transfer",
    Description = "Starts a deploy of the specified content to a target environment.",
    Group = "Deploy",
    Icon = "icon-arrow-right",
    RequiredSections = [UmbracoConstants.Applications.Settings])]
public sealed class DeployContentAction : ActionBase<DeployContentSettings, DeployContentOutput>
{
    private readonly CurrentEnvironment _currentEnvironment;
    private readonly IWorkItemFactory _workItemFactory;
    private readonly IExtractEnvironmentInfo _environmentInfoExtractor;
    private readonly IHostingEnvironment _hostingEnvironment;
    private readonly IFileTypeCollection _fileTypeCollection;
    private readonly DeploySettings _deploySettings;
    private readonly IOptionsMonitor<DeployEntityTypesOptions> _deployEntityTypesOptions;
    private readonly IWorkspaces _workspaces;

    [ActivatorUtilitiesConstructor]
    public DeployContentAction(
        ActionInfrastructure infrastructure,
        CurrentEnvironment currentEnvironment,
        IWorkItemFactory workItemFactory,
        IExtractEnvironmentInfo environmentInfoExtractor,
        IHostingEnvironment hostingEnvironment,
        IFileTypeCollection fileTypeCollection,
        IOptions<DeploySettings> deploySettings,
        IOptionsMonitor<DeployEntityTypesOptions> deployEntityTypesOptions,
        IWorkspaces workspaces)
        : base(infrastructure)
    {
        _deployEntityTypesOptions = deployEntityTypesOptions;
        _workspaces = workspaces;
        _currentEnvironment = currentEnvironment;
        _workItemFactory = workItemFactory;
        _environmentInfoExtractor = environmentInfoExtractor;
        _hostingEnvironment = hostingEnvironment;
        _fileTypeCollection = fileTypeCollection;
        _deploySettings = deploySettings.Value;
    }

    [Obsolete("Use the constructor taking IOptionsMonitor<DeployEntityTypesOptions> and IWorkspaces. Will be removed in v21.0.0.")]
    public DeployContentAction(
        ActionInfrastructure infrastructure,
        CurrentEnvironment currentEnvironment,
        IWorkItemFactory workItemFactory,
        IExtractEnvironmentInfo environmentInfoExtractor,
        IHostingEnvironment hostingEnvironment,
        IFileTypeCollection fileTypeCollection,
        IOptions<DeploySettings> deploySettings)
        : this(
            infrastructure,
            currentEnvironment,
            workItemFactory,
            environmentInfoExtractor,
            hostingEnvironment,
            fileTypeCollection,
            deploySettings,
            StaticServiceProvider.Instance.GetRequiredService<IOptionsMonitor<DeployEntityTypesOptions>>(),
            StaticServiceProvider.Instance.GetRequiredService<IWorkspaces>())
    {
    }

    [Obsolete("Use the constructor taking IOptionsMonitor<DeployEntityTypesOptions>. Will be removed in v21.0.0.")]
    public DeployContentAction(
        ActionInfrastructure infrastructure,
        CurrentEnvironment currentEnvironment,
        IWorkItemFactory workItemFactory,
        IExtractEnvironmentInfo environmentInfoExtractor,
        IHostingEnvironment hostingEnvironment,
        IFileTypeCollection fileTypeCollection,
        IOptions<DeploySettings> deploySettings,
        IWorkspaces workspaces)
        : this(
            infrastructure,
            currentEnvironment,
            workItemFactory,
            environmentInfoExtractor,
            hostingEnvironment,
            fileTypeCollection,
            deploySettings,
            StaticServiceProvider.Instance.GetRequiredService<IOptionsMonitor<DeployEntityTypesOptions>>(),
            workspaces)
    {
    }

    public override Task<ActionResult> ExecuteAsync(ActionContext context, CancellationToken cancellationToken)
    {
        var settings = context.GetSettings<DeployContentSettings>();

        if (string.IsNullOrWhiteSpace(settings.Udi))
        {
            return Task.FromResult(ActionResult.Failed(
                new ArgumentException("A UDI is required."),
                StepRunErrorCategory.Validation));
        }

        if (!UdiParser.TryParse(settings.Udi, out Udi? udi) || udi is null)
        {
            return Task.FromResult(ActionResult.Failed(
                new ArgumentException($"'{settings.Udi}' is not a valid UDI."),
                StepRunErrorCategory.Validation));
        }

        // Only entity types registered with queue-for-transfer support (and not excluded
        // by configuration) can be transferred, matching the backoffice behavior.
        var transferEntityTypes = _deployEntityTypesOptions.CurrentValue.GetEntityTypes(
            _fileTypeCollection,
            DeployEntityTypeCategories.Content,
            _deploySettings,
            options => options.SupportsQueueForTransfer);
        if (!transferEntityTypes.Contains(udi.EntityType))
        {
            return Task.FromResult(ActionResult.Failed(
                new ArgumentException($"Entity type '{udi.EntityType}' cannot be transferred."),
                StepRunErrorCategory.Validation));
        }

        if (string.IsNullOrWhiteSpace(settings.TargetUrl))
        {
            return Task.FromResult(ActionResult.Failed(
                new ArgumentException("A target URL is required."),
                StepRunErrorCategory.Validation));
        }

        if (settings.IgnoreDependencies &&
            !_deploySettings.AllowIgnoreDependenciesOperations.HasFlag(IgnoreDependenciesOperations.Transfer))
        {
            return Task.FromResult(ActionResult.Failed(
                new InvalidOperationException("Ignoring dependencies is not allowed for transfer operations. Set Umbraco:Deploy:Settings:AllowIgnoreDependenciesOperations to allow it."),
                StepRunErrorCategory.Validation));
        }

        IEnvironmentInfo? targetEnvironment = _environmentInfoExtractor.ResolveEnvironmentInfo(settings.TargetUrl);
        if (targetEnvironment is null)
        {
            return Task.FromResult(ActionResult.Failed(
                new InvalidOperationException($"Could not resolve target environment from '{settings.TargetUrl}'. Verify it is a configured Deploy environment."),
                StepRunErrorCategory.Validation));
        }

        // The Baseline workspace can only be restored from, so Deploy rejects it as a target too
        if (_workspaces.IsBaseline(targetEnvironment))
        {
            return Task.FromResult(ActionResult.Failed(
                new InvalidOperationException($"'{settings.TargetUrl}' is the Baseline workspace, which can only be restored from."),
                StepRunErrorCategory.Validation));
        }

        // Point at the environment API of the resolved workspace, which carries the configured scheme,
        // host and port instead of the URL that was received (like Deploy's own workspace resolution does).
        // A URL that already ends with the API path is left as is, so it isn't doubled.
        if (!targetEnvironment.Uri.AbsolutePath.TrimEnd('/').EndsWith(DeployAutomateConstants.EnvironmentApi.RootPath, StringComparison.OrdinalIgnoreCase))
        {
            targetEnvironment.SetUri(new Uri(targetEnvironment.Uri.ToString().TrimEnd('/') + DeployAutomateConstants.EnvironmentApi.RootPath));
        }

        Uri? applicationMainUrl = _hostingEnvironment.ApplicationMainUrl;
        if (applicationMainUrl is null)
        {
            return Task.FromResult(ActionResult.Failed(
                new InvalidOperationException("The application main URL is not configured. Set Umbraco:CMS:WebRouting:UmbracoApplicationUrl in appsettings.json."),
                StepRunErrorCategory.ConfigurationError));
        }

        var sourceUrl = new Uri(applicationMainUrl.AbsoluteUri.TrimEnd('/') + DeployAutomateConstants.EnvironmentApi.RootPath);

        // Content | ContentFile includes all registered transfer entity types plus their
        // content files (e.g. media files) — the public equivalent of the internal set
        // Deploy itself passes when starting a backoffice transfer.
        ISet<string> deployEntityTypes = new HashSet<string>(
            _deployEntityTypesOptions.CurrentValue.GetEntityTypes(_fileTypeCollection, DeployEntityTypeCategories.Content | DeployEntityTypeCategories.ContentFile));

        var work = _workItemFactory.CreateSourceDeploy(
            _currentEnvironment,
            sourceUrl,
            targetEnvironment,
            [new UdiWithOptions(udi)],
            deployEntityTypes,
            new HashSet<string>(),
            _deploySettings.ExcludedEntityTypes,
            settings.IgnoreDependencies);

        work.OwnerName = "Umbraco Automate";

        try
        {
            if (_currentEnvironment.Worker.Begin(work, _deploySettings.SourceDeployTimeout) is null)
            {
                return Task.FromResult(ActionResult.Failed(
                    new InvalidOperationException("The deployment could not be started because the environment is not available."),
                    StepRunErrorCategory.ServiceUnavailable));
            }
        }
        catch (EnvironmentBusyException ex)
        {
            return Task.FromResult(ActionResult.Failed(ex, StepRunErrorCategory.ServiceUnavailable));
        }

        return Task.FromResult(Success(new DeployContentOutput
        {
            SessionId = work.Id,
            Status = "Started",
        }));
    }
}
