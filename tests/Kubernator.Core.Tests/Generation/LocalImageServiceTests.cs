using Kubernator.Core.Containers;
using Kubernator.Core.Generation;
using Kubernator.Core.Tests.Fixtures;
using NSubstitute;

namespace Kubernator.Core.Tests.Generation;

public sealed class LocalImageServiceTests
{
    private const string Reference = "localhost:5000/team/example:v2";
    private static readonly ImageInfo Image = new()
    {
        Id = "sha256:" + new string('a', 64),
        Tags = [Reference],
        SizeBytes = 100,
        CreatedAt = DateTimeOffset.UnixEpoch,
        OperatingSystem = "linux",
        Architecture = "arm64",
        ConfiguredUser = "1001:2001",
        HasStartupCommand = true,
        TcpPorts = [8080, 8443]
    };

    private readonly IContainerEngine engine = Substitute.For<IContainerEngine>();
    private readonly LocalImageService service;

    public LocalImageServiceTests()
    {
        var provider = Substitute.For<IContainerEngineProvider>();
        provider.ResolveAsync(Arg.Any<CancellationToken>()).Returns(engine);
        engine.GetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Image);
        service = new LocalImageService(provider);
    }

    [Fact]
    public async Task Named_digest_generates_only_manifests_and_preserves_image_startup()
    {
        using var output = TempPublishOutput.Create();
        var digest = "localhost:5000/team/example@sha256:" + new string('b', 64);
        var result = await service.GenerateAsync(digest, output.Path, expectedImageId: Image.Id);

        result.WrittenFiles.Select(Path.GetFileName).Should().BeEquivalentTo("deployment.yaml", "service.yaml", "networkpolicy.yaml");
        var deployment = await File.ReadAllTextAsync(Path.Combine(output.Path, "kubernetes", "deployment.yaml"));
        deployment.Should().Contain(digest).And.Contain("imagePullPolicy: Never").And.Contain("kubernetes.io/arch: arm64");
        deployment.Should().Contain("runAsUser: 1001").And.Contain("runAsGroup: 2001");
        deployment.Should().Contain("containerPort: 8080").And.Contain("containerPort: 8443");
        deployment.Should().NotContain("command:").And.NotContain("args:").And.NotContain("env:");
        engine.ReceivedCalls().Select(c => c.GetMethodInfo().Name).Should().Equal(nameof(IContainerEngine.GetImageAsync));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(9090)]
    public async Task Image_without_declared_ports_accepts_workers_and_tcp_override(int? port)
    {
        using var output = TempPublishOutput.Create();
        engine.GetImageAsync(Reference, Arg.Any<CancellationToken>()).Returns(Image with { TcpPorts = [], ConfiguredUser = "worker" });

        var inspection = await service.InspectAsync(Reference);
        inspection.Warnings.Should().Contain(w => w.Contains("UID 65532", StringComparison.Ordinal));
        var result = await service.GenerateAsync(Reference, output.Path, port);

        var deployment = await File.ReadAllTextAsync(Path.Combine(output.Path, "kubernetes", "deployment.yaml"));
        result.WrittenFiles.Any(path => Path.GetFileName(path) == "service.yaml").Should().Be(port.HasValue);
        deployment.Contains("tcpSocket:", StringComparison.Ordinal).Should().Be(port.HasValue);
        if (port.HasValue) deployment.Should().Contain($"containerPort: {port}");
    }

    [Fact]
    public async Task Missing_image_and_unsupported_platform_stop_at_inspection()
    {
        engine.GetImageAsync(Reference, Arg.Any<CancellationToken>()).Returns((ImageInfo?)null);
        var inspect = () => service.InspectAsync(Reference);
        await inspect.Should().ThrowAsync<InvalidOperationException>().WithMessage("*not found*");
        engine.GetImageAsync(Reference, Arg.Any<CancellationToken>()).Returns(Image with { OperatingSystem = "windows" });
        await inspect.Should().ThrowAsync<InvalidOperationException>().WithMessage("*windows*Linux*");
        engine.GetImageAsync(Reference, Arg.Any<CancellationToken>()).Returns(Image with { HasStartupCommand = false });
        await inspect.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no default entry point*");
        engine.ReceivedCalls().Should().OnlyContain(c => c.GetMethodInfo().Name == nameof(IContainerEngine.GetImageAsync));
    }

    [Fact]
    public async Task Explicit_port_replaces_declared_ports_across_the_manifest_set()
    {
        using var output = TempPublishOutput.Create();
        var result = await service.GenerateAsync(Reference, output.Path, 9090);

        foreach (var path in result.WrittenFiles)
        {
            var yaml = await File.ReadAllTextAsync(path);
            yaml.Should().Contain("9090").And.NotContain("8080").And.NotContain("8443");
        }
    }

    [Fact]
    public async Task Generation_rejects_changed_image_invalid_port_and_nonempty_output()
    {
        using var output = TempPublishOutput.Create();
        var stale = () => service.GenerateAsync(Reference, output.Path, expectedImageId: "changed");
        await stale.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed*");
        var badPort = () => service.GenerateAsync(Reference, output.Path, 65536);
        await badPort.Should().ThrowAsync<ArgumentOutOfRangeException>();
        Directory.EnumerateFileSystemEntries(output.Path).Should().BeEmpty();
        var sentinel = output.WriteFile("retain.txt", "existing");
        var overwrite = () => service.GenerateAsync(Reference, output.Path);
        await overwrite.Should().ThrowAsync<IOException>().WithMessage("*empty*");
        Directory.EnumerateFileSystemEntries(output.Path).Should().Equal(sentinel);
    }
}
