using Bunit;
using Kubernator.Core.Containers;
using Kubernator.Core.DependencyInjection;
using Kubernator.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Kubernator.Web.Tests.Components;

public sealed class ExistingImagePageTests : BunitContext
{
    [Fact]
    public void Changing_the_reference_requires_a_new_successful_inspection()
    {
        const string firstReference = "sample:1.0";
        var provider = Substitute.For<IContainerEngineProvider>();
        var engine = Substitute.For<IContainerEngine>();
        provider.ResolveAsync(Arg.Any<CancellationToken>()).Returns(engine);
        engine.GetImageAsync(firstReference, Arg.Any<CancellationToken>()).Returns(new ImageInfo
        {
            Id = "sha256:" + new string('a', 64),
            Tags = [firstReference],
            SizeBytes = 1024,
            CreatedAt = DateTimeOffset.UnixEpoch,
            OperatingSystem = "linux",
            Architecture = "amd64",
            HasStartupCommand = true,
            ConfiguredUser = "1000",
            TcpPorts = [8080]
        });
        Services.AddSingleton(provider);
        Services.AddKubernatorCore();
        SetRendererInfo(new("Server", true));

        var page = Render<ExistingImage>();
        page.Find("#ei-reference").Input(firstReference);
        page.Find("form").Submit();
        page.WaitForAssertion(() => page.Find("#ei-output").Should().NotBeNull());

        page.Find("#ei-reference").Input("sample:2.0");
        page.FindAll("#ei-output").Should().BeEmpty();
        page.FindAll("#ei-inspection").Should().BeEmpty();
        page.Find("form").Submit();
        page.WaitForAssertion(() =>
        {
            page.Find("[role=alert]").TextContent.Should().Contain("docker load -i");
            page.FindAll("#ei-output").Should().BeEmpty();
        });
    }
}
