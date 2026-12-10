using Umbraco.Deploy.Core.Environments;

namespace Umbraco.Deploy.Automate.Extensions;

internal static class EnvironmentInfoExtensions
{
    /// <summary>
    /// Points the environment at its Deploy environment API. The path is built from the URL without its query
    /// and fragment, and a URL that already ends with the API path is left as is, so the path is never doubled.
    /// </summary>
    public static void UseEnvironmentApi(this IEnvironmentInfo environmentInfo)
    {
        var url = environmentInfo.Uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        if (!url.EndsWith(DeployAutomateConstants.EnvironmentApi.RootPath, StringComparison.OrdinalIgnoreCase))
        {
            url += DeployAutomateConstants.EnvironmentApi.RootPath;
        }

        environmentInfo.SetUri(new Uri(url));
    }
}
