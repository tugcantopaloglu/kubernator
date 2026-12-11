using Kubernator.Core.Analysis.DotNet;
using Kubernator.Core.Detection.DotNet;
using Kubernator.Core.Models;
using Kubernator.Core.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kubernator.Core.Tests.Analysis;

public sealed class DotNetAnalyzerTests
{
    private readonly DotNetDetector detector = new(NullLogger<DotNetDetector>.Instance);
    private readonly DotNetAnalyzer analyzer = new(NullLogger<DotNetAnalyzer>.Instance);

    [Fact]
    public async Task Analyzes_aspnet_publish_with_ports_and_frameworks()
    {
        using var pub = PublishFixtures.AspNetCorePublish();

        var detection = await detector.DetectAsync(pub.Path);
        var descriptor = await analyzer.AnalyzeAsync(detection);

        descriptor.Kind.Should().Be(AppKind.DotNet);
        descriptor.Flavor.Should().Be(AppFlavor.DotNetAspNetCore);
        descriptor.Runtime.Tfm.Should().Be("net10.0");
        descriptor.Runtime.Version.Should().Be("10.0.0");
        descriptor.Runtime.RuntimeIdentifier.Should().Be("linux-x64");
        descriptor.Runtime.PublishMode.Should().Be(PublishMode.FrameworkDependent);
        descriptor.Runtime.TargetOs.Should().Be(TargetOs.Linux);
        descriptor.Runtime.TargetArch.Should().Be(TargetArchitecture.X64);
        descriptor.Runtime.FrameworkReferences.Should().Contain("Microsoft.AspNetCore.App");

        descriptor.Network.Ports.Should().Contain([5080, 5443, 8080]);
        descriptor.Network.ListensHttp.Should().BeTrue();
        descriptor.Network.ListensHttps.Should().BeTrue();
        descriptor.Network.RequiresIngress.Should().BeTrue();

        descriptor.Dependencies.RequiresIcu.Should().BeTrue();
        descriptor.EnvironmentHints.Should().ContainKey("ASPNETCORE_ENVIRONMENT");
        descriptor.EnvironmentHints.Should().ContainKey("DOTNET_RUNNING_IN_CONTAINER");
    }

    [Fact]
    public async Task Analyzes_console_publish_with_no_ports()
    {
        using var pub = PublishFixtures.ConsolePublish();

        var detection = await detector.DetectAsync(pub.Path);
        var descriptor = await analyzer.AnalyzeAsync(detection);

        descriptor.Flavor.Should().Be(AppFlavor.DotNetConsole);
        descriptor.Network.Ports.Should().BeEmpty();
        descriptor.Network.RequiresIngress.Should().BeFalse();
    }

    [Theory]
    [InlineData("project", "Widget.dll", "")]
    [InlineData("reference", "Widget.dll", "/linux-x64")]
    [InlineData("package", "lib/net10.0/Widget.dll", "")]
    public async Task Rejects_publish_with_missing_app_local_runtime_assembly(string libraryType, string assetPath, string ridSuffix)
    {
        using var pub = PublishFixtures.ConsolePublish();
        pub.WriteFile("MyConsole.deps.json", $$"""
        {
          "runtimeTarget": { "name": ".NETCoreApp,Version=v10.0{{ridSuffix}}" },
          "targets": {
            ".NETCoreApp,Version=v10.0{{ridSuffix}}": {
              "MyConsole/1.0.0": { "runtime": { "MyConsole.dll": {} } },
              "Widget/1.0.0": { "runtime": { "{{assetPath}}": {} } }
            }
          },
          "libraries": {
            "MyConsole/1.0.0": { "type": "project" },
            "Widget/1.0.0": { "type": "{{libraryType}}" }
          }
        }
        """);
        var detection = await detector.DetectAsync(pub.Path);

        var analyze = () => analyzer.AnalyzeAsync(detection);
        await analyze.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Widget.dll*Run dotnet publish*");

        pub.WriteFile("Widget.dll", string.Empty);
        var descriptor = await analyzer.AnalyzeAsync(detection);
        descriptor.EntryPoint.Should().NotBeNull();
    }

    [Fact]
    public async Task Checks_the_active_target_and_accepts_the_declared_app_local_path()
    {
        using var pub = PublishFixtures.ConsolePublish();
        pub.WriteFile("MyConsole.deps.json", """
        {
          "runtimeTarget": { "name": ".NETCoreApp,Version=v10.0/linux-x64" },
          "targets": {
            ".NETCoreApp,Version=v10.0": {
              "Inactive/1.0.0": { "runtime": { "Inactive.dll": {} } }
            },
            ".NETCoreApp,Version=v10.0/linux-x64": {
              "MyConsole/1.0.0": { "runtime": { "MyConsole.dll": {} } },
              "Nested/1.0.0": {
                "runtime": { "lib/net10.0/Nested.dll": { "localPath": "managed/Nested.dll" } },
                "compile": { "ref/CompileOnly.dll": {} },
                "resources": { "fr/Satellite.resources.dll": { "locale": "fr" } }
              },
              "External/1.0.0": { "runtime": { "lib/net10.0/External.dll": {} } },
              "Platform/1.0.0": {
                "runtime": { "lib/net10.0/Platform.dll": {} },
                "runtimeTargets": { "runtimes/linux-x64/lib/net10.0/Platform.dll": { "assetType": "runtime", "rid": "linux-x64" } }
              }
            }
          },
          "libraries": {
            "MyConsole/1.0.0": { "type": "project" },
            "Inactive/1.0.0": { "type": "project" },
            "Nested/1.0.0": { "type": "package" },
            "External/1.0.0": { "type": "package", "runtimeStoreManifestName": "external.xml" },
            "Platform/1.0.0": { "type": "package" }
          }
        }
        """);
        pub.WriteFile("Nested.dll", string.Empty);
        pub.WriteFile("runtimes/linux-x64/lib/net10.0/Platform.dll", string.Empty);
        var detection = await detector.DetectAsync(pub.Path);

        var analyze = () => analyzer.AnalyzeAsync(detection);
        await analyze.Should().ThrowAsync<InvalidOperationException>().WithMessage("*managed/Nested.dll*Run dotnet publish*");

        pub.WriteFile("managed/Nested.dll", string.Empty);
        var descriptor = await analyzer.AnalyzeAsync(detection);
        descriptor.EntryPoint.Should().NotBeNull();
    }

    [Fact]
    public async Task Defaults_aspnet_port_to_8080_when_none_configured()
    {
        using var pub = TempPublishOutput.Create();
        var template = PublishFixtures.AspNetCorePublish();
        try
        {
            foreach (var f in Directory.EnumerateFiles(template.Path))
            {
                if (f.EndsWith("appsettings.json", StringComparison.Ordinal))
                {
                    continue;
                }
                pub.CopyFile(f, Path.GetFileName(f));
            }
        }
        finally
        {
            template.Dispose();
        }

        var detection = await detector.DetectAsync(pub.Path);
        var descriptor = await analyzer.AnalyzeAsync(detection);

        descriptor.Flavor.Should().Be(AppFlavor.DotNetAspNetCore);
        descriptor.Network.Ports.Should().Contain(8080);
        descriptor.Warnings.Should().Contain(w => w.Contains("8080", StringComparison.Ordinal));
    }
}
