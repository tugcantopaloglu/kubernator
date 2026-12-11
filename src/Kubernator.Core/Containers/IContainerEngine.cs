namespace Kubernator.Core.Containers;

public sealed record BuildContext
{
    public required string ContextDirectory { get; init; }
    public required string DockerfilePath { get; init; }
    public required string ImageName { get; init; }
    public required string ImageTag { get; init; }
    public IReadOnlyDictionary<string, string> BuildArgs { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
    public IReadOnlyList<string> AdditionalTags { get; init; } = [];
    public IReadOnlyList<string> Platforms { get; init; } = [];
}

public sealed record ImageInfo
{
    public required string Id { get; init; }
    public required IReadOnlyList<string> Tags { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public string OperatingSystem { get; init; } = string.Empty;
    public string Architecture { get; init; } = string.Empty;
    public string ConfiguredUser { get; init; } = string.Empty;
    public bool HasStartupCommand { get; init; }
    public IReadOnlyList<string> RepoDigests { get; init; } = [];
    public IReadOnlyList<int> TcpPorts { get; init; } = [];
}

public sealed record EngineInfo
{
    public required string Name { get; init; }
    public required string Version { get; init; }
    public required string ApiVersion { get; init; }
    public required string OperatingSystem { get; init; }
    public required string Architecture { get; init; }
}

public interface IContainerEngine
{
    string Kind { get; }

    Task<EngineInfo> GetInfoAsync(CancellationToken ct = default);

    IAsyncEnumerable<string> BuildAsync(BuildContext context, CancellationToken ct = default);

    Task<ImageInfo?> GetImageAsync(string reference, CancellationToken ct = default);

    Task SaveImageAsync(string reference, string outputTarPath, CancellationToken ct = default);

    Task SaveImageAsync(string reference, string platform, string outputTarPath, CancellationToken ct = default)
        => SaveImageAsync(reference, outputTarPath, ct);

    IAsyncEnumerable<string> PullImageAsync(string reference, string? platform = null, CancellationToken ct = default)
        => throw new NotSupportedException($"engine '{Kind}' does not support image pull");

    Task LoadImageAsync(string tarPath, CancellationToken ct = default)
        => throw new NotSupportedException($"engine '{Kind}' does not support image load");

    Task TagImageAsync(string sourceReference, string targetReference, CancellationToken ct = default)
        => throw new NotSupportedException($"engine '{Kind}' does not support image tag");

    IAsyncEnumerable<string> PushImageAsync(string reference, CancellationToken ct = default)
        => throw new NotSupportedException($"engine '{Kind}' does not support image push");

    bool SupportsMultiPlatform => false;
}

public interface IContainerEngineProvider
{
    Task<IContainerEngine> ResolveAsync(CancellationToken ct = default);

    Task<IContainerEngine> ResolveAsync(bool requireMultiPlatform, CancellationToken ct = default)
        => ResolveAsync(ct);
}
