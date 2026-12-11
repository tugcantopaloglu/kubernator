using Kubernator.Core.Detection.DotNet;
using Kubernator.Core.Models;
using Kubernator.Core.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kubernator.Core.Tests.Detection;

public sealed class DotNetDetectorTests
{
    private readonly DotNetDetector detector = new(NullLogger<DotNetDetector>.Instance);

    [Fact]
    public async Task Detects_aspnet_publish_with_high_confidence()
    {
        using var pub = PublishFixtures.AspNetCorePublish();

        var result = await detector.DetectAsync(pub.Path);

        result.Kind.Should().Be(AppKind.DotNet);
        result.Flavor.Should().Be(AppFlavor.DotNetAspNetCore);
        result.Confidence.Should().BeGreaterOrEqualTo(0.9);
        result.Signals.Should().Contain(s => s.Contains("MyWebApp.deps.json", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Detects_console_publish()
    {
        using var pub = PublishFixtures.ConsolePublish();

        var result = await detector.DetectAsync(pub.Path);

        result.Kind.Should().Be(AppKind.DotNet);
        result.Flavor.Should().Be(AppFlavor.DotNetConsole);
        result.Confidence.Should().BeGreaterOrEqualTo(0.9);
    }

    [Fact]
    public async Task Detects_source_tree_with_lower_confidence()
    {
        using var src = PublishFixtures.SourceTree();

        var result = await detector.DetectAsync(src.Path);

        result.Kind.Should().Be(AppKind.DotNet);
        result.Confidence.Should().BeInRange(0.4, 0.7);
        result.Warnings.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Returns_none_for_empty_directory()
    {
        using var empty = TempPublishOutput.Create();

        var result = await detector.DetectAsync(empty.Path);

        result.Kind.Should().Be(AppKind.Unknown);
        result.Confidence.Should().Be(0);
    }

    [Fact]
    public async Task Source_inspection_reports_missing_literal_references_without_evaluating_the_project()
    {
        using var src = TempPublishOutput.Create();
        var project = src.WriteFile("project/Example.csproj", """
            <Project>
              <ItemGroup>
                <Reference Include="Missing"><HintPath>..\lib\Missing.dll</HintPath></Reference>
                <Reference Include="Found"><HintPath>..\lib\Found.dll</HintPath></Reference>
                <Reference Include="Dynamic"><HintPath>$(SdkPath)\Dynamic.dll</HintPath></Reference>
                <Reference Include="Conditional" Condition="'$(Flag)' == '1'"><HintPath>Conditional.dll</HintPath></Reference>
              </ItemGroup>
            </Project>
            """);
        src.WriteFile("lib/Found.dll", "");
        var result = await detector.DetectAsync(project);

        result.Warnings.Should().Contain(w => w.Contains("Missing.dll", StringComparison.Ordinal));
        result.Warnings.Should().NotContain(w => w.Contains("Found.dll", StringComparison.Ordinal) ||
            w.Contains("Dynamic.dll", StringComparison.Ordinal) || w.Contains("Conditional.dll", StringComparison.Ordinal));
    }
}
