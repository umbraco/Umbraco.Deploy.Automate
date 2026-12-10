using Umbraco.Deploy.Automate.Extensions;
using Umbraco.Deploy.Core.Environments;

namespace Umbraco.Deploy.Automate.Tests.Unit.Extensions;

public class EnvironmentInfoExtensionsTests
{
    private static readonly string ApiPath = DeployAutomateConstants.EnvironmentApi.RootPath;

    [Theory]
    [InlineData("https://live.example.com", "https://live.example.com")]
    [InlineData("https://live.example.com/", "https://live.example.com")]
    [InlineData("https://live.example.com/sub/", "https://live.example.com/sub")]
    public void UseEnvironmentApi_ForABareUrl_AppendsTheApiPath(string url, string expectedBase)
    {
        EnvironmentInfo environment = Create(url);

        environment.UseEnvironmentApi();

        environment.Uri.ToString().ShouldBe(expectedBase + ApiPath);
    }

    [Theory]
    [InlineData("https://live.example.com")]
    [InlineData("https://live.example.com/")]
    public void UseEnvironmentApi_ForAUrlWithTheApiPath_LeavesThePath(string baseUrl)
    {
        EnvironmentInfo environment = Create(baseUrl.TrimEnd('/') + ApiPath + (baseUrl.EndsWith('/') ? "/" : string.Empty));

        environment.UseEnvironmentApi();

        environment.Uri.AbsolutePath.TrimEnd('/').ShouldBe(ApiPath);
    }

    [Fact]
    public void UseEnvironmentApi_ForAUrlWithTheApiPathInOtherCase_LeavesThePath()
    {
        EnvironmentInfo environment = Create("https://live.example.com" + ApiPath.ToUpperInvariant());

        environment.UseEnvironmentApi();

        environment.Uri.AbsolutePath.ToLowerInvariant().ShouldBe(ApiPath.ToLowerInvariant());
    }

    [Fact]
    public void UseEnvironmentApi_ForAUrlWithAQueryAndFragment_PutsTheApiPathBeforeThem()
    {
        EnvironmentInfo environment = Create("https://live.example.com/?token=abc#top");

        environment.UseEnvironmentApi();

        environment.Uri.ToString().ShouldBe("https://live.example.com" + ApiPath);
    }

    private static EnvironmentInfo Create(string url) => new("Live", "live", Guid.NewGuid().ToString(), url);
}
