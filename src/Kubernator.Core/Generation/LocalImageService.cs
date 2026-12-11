using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Kubernator.Core.Containers;
using Kubernator.Core.Generation.Emitters;
using Kubernator.Core.Strategy;

namespace Kubernator.Core.Generation;

public sealed record LocalImageInspection(
    string Reference,
    string Id,
    string OperatingSystem,
    string Architecture,
    string ConfiguredUser,
    IReadOnlyList<int> TcpPorts,
    IReadOnlyList<string> RepoDigests,
    IReadOnlyList<string> Warnings)
{
    public required SecurityHardening Security { get; init; }
}

public sealed partial class LocalImageService(IContainerEngineProvider engineProvider)
{
    [GeneratedRegex(@"\A(?:(?:[A-Za-z0-9.-]+|\[[A-Fa-f0-9:]+\])(?::[0-9]+)?/)?[a-z0-9]+(?:[._-]+[a-z0-9]+)*(?:/[a-z0-9]+(?:[._-]+[a-z0-9]+)*)*(?::[A-Za-z0-9_][A-Za-z0-9_.-]{0,127})?(?:@[a-z0-9]+:[a-f0-9]{32,})?\z", RegexOptions.NonBacktracking)]
    private static partial Regex NamedReference();

    public async Task<LocalImageInspection> InspectAsync(string imageReference, CancellationToken ct = default)
    {
        var reference = imageReference?.Trim() ?? string.Empty;
        if (reference.Length is 0 or > 512 || !NamedReference().IsMatch(reference) ||
            reference.StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw new ArgumentException("Enter a named image reference, such as repository:tag or repository@sha256:digest.", nameof(imageReference));
        }

        var engine = await engineProvider.ResolveAsync(ct);
        var image = await engine.GetImageAsync(reference, ct)
            ?? throw new InvalidOperationException($"Image '{reference}' was not found in the selected local container engine.");
        if (reference.All(Uri.IsHexDigit) && image.Id.StartsWith("sha256:" + reference, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Select a repository tag or a named repository digest instead of a local image ID.", nameof(imageReference));
        }
        if (!string.Equals(image.OperatingSystem, "linux", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The selected image reports OS '{image.OperatingSystem}'. This workflow supports Linux container images.");
        }
        if (string.IsNullOrEmpty(image.Architecture) || image.Architecture.Length > 63 ||
            !image.Architecture.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw new InvalidOperationException("The selected image does not report a usable Linux architecture.");
        }
        if (!image.HasStartupCommand)
        {
            throw new InvalidOperationException("The selected image has no default entry point or command. Select a runnable application image.");
        }

        var warnings = new List<string>
        {
            "Load the selected image reference onto eligible cluster nodes before deployment. The manifest uses imagePullPolicy Never.",
            "The container uses a read-only root with writable /tmp, drops all capabilities and allows DNS egress. Configure application settings, secrets, storage and additional network access for the target environment."
        };
        if (!reference.Contains('@', StringComparison.Ordinal))
        {
            warnings.Add("A tag can change. Select a named repository digest to deploy immutable image content.");
        }
        if (image.TcpPorts.Count == 0)
        {
            warnings.Add("No TCP port was declared. Supply the application's listening port to generate a Service, or leave it empty for a worker.");
        }
        else if (image.TcpPorts.Count > 1)
        {
            warnings.Add("The image declares multiple TCP ports. The Service exposes each one. Select a single port to generate a TCP startup, liveness and readiness probe.");
        }
        var identity = image.ConfiguredUser.Split(':', 2);
        var numericUser = TryNonRootId(identity[0], out var uid);
        if (!numericUser) uid = 65532;
        uint gid = uid;
        var numericGroup = identity.Length == 2 && TryNonRootId(identity[1], out gid);
        if (!numericGroup) gid = uid;
        if (!numericUser || !numericGroup)
        {
            warnings.Add($"The image does not declare both a numeric non-root UID and GID. The manifest sets UID {uid} and GID {gid}; verify application file permissions.");
        }
        return new LocalImageInspection(reference, image.Id, image.OperatingSystem, image.Architecture,
            image.ConfiguredUser, image.TcpPorts, image.RepoDigests, warnings)
        {
            Security = new SecurityHardening { RunAsUser = uid, RunAsGroup = gid }
        };
    }

    public async Task<GenerationResult> GenerateAsync(string imageReference, string outputDirectory, int? port = null,
        string? expectedImageId = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), "TCP port must be between 1 and 65535.");
        var image = await InspectAsync(imageReference, ct);
        if (expectedImageId is not null && !string.Equals(image.Id, expectedImageId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The image reference changed after inspection. Inspect it again before generating manifests.");
        }
        IReadOnlyList<int> ports = port.HasValue ? [port.Value] : image.TcpPorts;
        var probe = ports.Count == 1 ? new HealthProbe { Kind = HealthProbeKind.TcpSocket, Port = ports[0] } : null;
        var workload = new KubernetesWorkload(image.Reference, ports, new Dictionary<string, string>(), image.Security, probe, image.Architecture);
        var output = Path.GetFullPath(outputDirectory);
        var options = new GenerationOptions { OutputDirectory = output };
        var name = ResourceName(image.Reference);
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["deployment.yaml"] = KubernetesEmitter.Deployment(workload, options, name, "default"),
            ["networkpolicy.yaml"] = KubernetesEmitter.NetworkPolicy(ports, name, "default")
        };
        if (ports.Count > 0) files.Add("service.yaml", KubernetesEmitter.Service(ports, name, "default"));

        Directory.CreateDirectory(output);
        if (Directory.EnumerateFileSystemEntries(output).Any())
        {
            throw new IOException("Choose a new or empty output directory for the Kubernetes manifests.");
        }
        var staging = Path.Combine(output, $".kubernator-{Guid.NewGuid():N}");
        var destination = Path.Combine(output, "kubernetes");
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var (file, content) in files)
            {
                await File.WriteAllTextAsync(Path.Combine(staging, file), content, ct);
            }
            ct.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
        return new GenerationResult { OutputDirectory = output, WrittenFiles = files.Keys.Select(file => Path.Combine(destination, file)).ToArray() };
    }

    private static bool TryNonRootId(string value, out uint id) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id is > 0 and < uint.MaxValue;

    private static string ResourceName(string reference)
    {
        var repository = reference.Split('@')[0];
        var tag = repository.LastIndexOf(':');
        if (tag > repository.LastIndexOf('/')) repository = repository[..tag];
        var name = GenerationService.SanitizeKubernetesName(repository);
        if (!char.IsAsciiLetter(name[0])) name = "app-" + name;
        if (name.Length <= 63) return name;
        var suffix = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(repository)))[..10];
        return $"{name[..52].TrimEnd('-')}-{suffix}";
    }
}
