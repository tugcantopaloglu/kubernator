using Kubernator.Core.Abstractions;
using Kubernator.Core.Containers;
using Kubernator.Core.Generation;
using Kubernator.Core.Strategy;

namespace Kubernator.Web.Services;

public sealed record BuildPipelineRequest
{
    public required string Path { get; init; }
    public string? OutputDirectory { get; init; }
    public string? ImageName { get; init; }
    public string? ImageTag { get; init; }
    public bool NoBuild { get; init; }
    public IReadOnlyList<string>? Platforms { get; init; }
}

public sealed record BuildPipelineResult
{
    public required string OutputDirectory { get; init; }
    public required int GeneratedFileCount { get; init; }
    public string? ImageReference { get; init; }
    public long? ImageSizeBytes { get; init; }
    public string? EngineName { get; init; }
    public string? EngineVersion { get; init; }
}

public sealed class BuildPipeline
{
    private readonly IAnalysisService analysis;
    private readonly IStrategySelector strategy;
    private readonly IGenerationService generation;
    private readonly IContainerEngineProvider engineProvider;

    public BuildPipeline(
        IAnalysisService analysis,
        IStrategySelector strategy,
        IGenerationService generation,
        IContainerEngineProvider engineProvider)
    {
        this.analysis = analysis;
        this.strategy = strategy;
        this.generation = generation;
        this.engineProvider = engineProvider;
    }

    public async Task<BuildPipelineResult> RunAsync(
        BuildPipelineRequest request,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var path = Path.GetFullPath(request.Path);

        progress?.Report($"analyzing {path}");
        var descriptor = await analysis.AnalyzeAsync(path, ct);

        var plan = strategy.Plan(descriptor, new StrategyOptions
        {
            ImageName = string.IsNullOrWhiteSpace(request.ImageName) ? null : request.ImageName,
            ImageTag = string.IsNullOrWhiteSpace(request.ImageTag) ? null : request.ImageTag
        });

        var output = string.IsNullOrWhiteSpace(request.OutputDirectory)
            ? Path.Combine(path, ".kubernator")
            : Path.GetFullPath(request.OutputDirectory);

        output = BuildStaging.ResolveOutput(descriptor.SourcePath, output);
        progress?.Report($"generating into {output}");
        var genResult = await generation.GenerateAsync(plan, new GenerationOptions
        {
            OutputDirectory = output,
            OverwriteExisting = true
        }, ct);
        progress?.Report($"generated {genResult.WrittenFiles.Count} file(s)");

        if (request.NoBuild)
        {
            return new BuildPipelineResult
            {
                OutputDirectory = output,
                GeneratedFileCount = genResult.WrittenFiles.Count
            };
        }

        var requireMulti = request.Platforms is { Count: > 0 } && request.Platforms.Any(p => !string.IsNullOrWhiteSpace(p));
        var engine = await engineProvider.ResolveAsync(requireMulti, ct);
        var info = await engine.GetInfoAsync(ct);
        if (requireMulti && !engine.SupportsMultiPlatform)
        {
            throw new InvalidOperationException("the resolved container engine does not support multi-platform builds; install Docker Buildx or run a single-platform build");
        }
        progress?.Report($"engine {info.Name} {info.Version} ({info.OperatingSystem}/{info.Architecture})");

        using var staging = new BuildStaging();
        await staging.PrepareAsync(descriptor.SourcePath, output, ct);

        var buildCtx = new BuildContext
        {
            ContextDirectory = staging.ContextDirectory,
            DockerfilePath = Path.Combine(staging.ContextDirectory, "Dockerfile"),
            ImageName = plan.ImageName,
            ImageTag = plan.ImageTag,
            Platforms = request.Platforms is { Count: > 0 } ? request.Platforms.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() : Array.Empty<string>()
        };

        progress?.Report($"building {plan.FullImageReference}");
        await foreach (var line in engine.BuildAsync(buildCtx, ct))
        {
            progress?.Report(line);
        }

        var image = await engine.GetImageAsync(plan.FullImageReference, ct)
            ?? throw new InvalidOperationException($"The build finished but the engine could not find the local image {plan.FullImageReference}.");

        return new BuildPipelineResult
        {
            OutputDirectory = output,
            GeneratedFileCount = genResult.WrittenFiles.Count,
            ImageReference = plan.FullImageReference,
            ImageSizeBytes = image.SizeBytes,
            EngineName = info.Name,
            EngineVersion = info.Version
        };
    }
}
