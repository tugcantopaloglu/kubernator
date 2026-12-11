using Bunit;
using Kubernator.Core.Abstractions;
using Kubernator.Core.Containers;
using Kubernator.Core.Generation;
using Kubernator.Core.Strategy;
using Kubernator.Web.Components;
using Kubernator.Web.Components.Pages;
using Kubernator.Web.Services;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Kubernator.Web.Tests.Components;

public sealed class BuildOutputModeTests : BunitContext
{
    private readonly TaskCompletionSource<IContainerEngine> probe = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public BuildOutputModeTests()
    {
        var provider = Substitute.For<IContainerEngineProvider>();
        provider.ResolveAsync(Arg.Any<CancellationToken>()).Returns(probe.Task);
        Services.AddSingleton(provider);
        Services.AddSingleton(new BuildPipeline(Substitute.For<IAnalysisService>(), Substitute.For<IStrategySelector>(),
            Substitute.For<IGenerationService>(), provider));
        Services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        Services.AddScoped<ProtectedSessionStorage>();
        SetRendererInfo(new("Server", true));
    }

    [Theory]
    [InlineData(false, "Build image")]
    [InlineData(true, "Generate files")]
    public void Successful_probe_preserves_the_selected_output(bool chooseFiles, string expectedAction)
    {
        var page = Render<Build>();
        if (chooseFiles) page.Find("#bd-mode").Change("true");

        var engine = Substitute.For<IContainerEngine>();
        engine.GetInfoAsync(Arg.Any<CancellationToken>()).Returns(new EngineInfo
        {
            Name = "Docker", Version = "1.0", ApiVersion = "1", OperatingSystem = "linux", Architecture = "amd64"
        });
        probe.SetResult(engine);

        page.WaitForAssertion(() =>
        {
            page.Markup.Should().Contain("Engine ready");
            page.FindComponent<GlassSubmit>().Instance.Label.Should().Be(expectedAction);
            page.FindComponent<GlassSubmit>().Instance.Disabled.Should().BeFalse();
        });
    }

    [Fact]
    public void Failed_probe_leaves_file_generation_available()
    {
        var page = Render<Build>();
        probe.SetException(new InvalidOperationException("Docker and Podman are unavailable"));

        page.WaitForAssertion(() =>
        {
            page.Find("#bd-mode option[value=false]").HasAttribute("disabled").Should().BeTrue();
            page.FindComponent<GlassSubmit>().Instance.Label.Should().Be("Generate files");
            page.FindComponent<GlassSubmit>().Instance.Disabled.Should().BeFalse();
        });
    }
}
