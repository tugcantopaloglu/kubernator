using System.ComponentModel;
using Kubernator.Core.Abstractions;
using Kubernator.Core.Generation;
using Kubernator.Core.Strategy;
using Kubernator.Core.Containers;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Kubernator.Cli.Commands;

internal sealed class BuildCommand : AsyncCommand<BuildCommand.Settings>
{
    private readonly IAnalysisService analysis;
    private readonly IStrategySelector strategy;
    private readonly IGenerationService generation;
    private readonly IContainerEngineProvider engineProvider;

    public BuildCommand(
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

    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<path>")]
        [Description("Path to a published application output.")]
        public string Path { get; init; } = string.Empty;

        [CommandOption("-o|--output <dir>")]
        [Description("Output directory for generated files (default: <path>/.kubernator).")]
        public string? OutputDirectory { get; init; }

        [CommandOption("--name <image>")]
        [Description("Container image name.")]
        public string? ImageName { get; init; }

        [CommandOption("--tag <tag>")]
        [Description("Container image tag.")]
        public string? ImageTag { get; init; }

        [CommandOption("--no-build")]
        [Description("Generate files but skip the container build.")]
        public bool NoBuild { get; init; }

        public override ValidationResult Validate()
        {
            if (string.IsNullOrWhiteSpace(Path))
            {
                return ValidationResult.Error("path is required");
            }
            return ValidationResult.Success();
        }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var path = System.IO.Path.GetFullPath(settings.Path);

        var descriptor = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync($"Analyzing [cyan]{Markup.Escape(path)}[/]", async _ => await analysis.AnalyzeAsync(path));

        var plan = strategy.Plan(descriptor, new StrategyOptions
        {
            ImageName = settings.ImageName,
            ImageTag = settings.ImageTag
        });

        var output = settings.OutputDirectory ?? System.IO.Path.Combine(path, ".kubernator");
        output = BuildStaging.ResolveOutput(descriptor.SourcePath, output);
        var options = new GenerationOptions { OutputDirectory = output };

        var result = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync("Generating Dockerfile and Kubernetes manifests", async _ => await generation.GenerateAsync(plan, options));

        AnsiConsole.MarkupLine($"[green]generated[/] {result.WrittenFiles.Count} files in [cyan]{Markup.Escape(result.OutputDirectory)}[/]");

        if (settings.NoBuild)
        {
            AnsiConsole.MarkupLine("[grey]--no-build set, skipping container build.[/]");
            return 0;
        }

        IContainerEngine engine;
        try
        {
            engine = await engineProvider.ResolveAsync();
        }
        catch (InvalidOperationException ex)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(ex.Message)}[/]");
            return 3;
        }

        var info = await engine.GetInfoAsync();
        AnsiConsole.MarkupLine($"[green]engine[/]   {info.Name} {info.Version} ({info.OperatingSystem}/{info.Architecture})");

        using var staging = new BuildStaging();
        await staging.PrepareAsync(descriptor.SourcePath, output);

        var buildCtx = new BuildContext
        {
            ContextDirectory = staging.ContextDirectory,
            DockerfilePath = System.IO.Path.Combine(staging.ContextDirectory, "Dockerfile"),
            ImageName = plan.ImageName,
            ImageTag = plan.ImageTag
        };

        AnsiConsole.MarkupLine($"[green]building[/] [cyan]{Markup.Escape(plan.FullImageReference)}[/]");
        AnsiConsole.WriteLine();

        try
        {
            await foreach (var line in engine.BuildAsync(buildCtx))
            {
                AnsiConsole.WriteLine(line);
            }
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]build failed:[/] {Markup.Escape(ex.Message)}");
            return 4;
        }

        AnsiConsole.WriteLine();
        var image = await engine.GetImageAsync(plan.FullImageReference);
        if (image is null)
        {
            AnsiConsole.MarkupLine($"[red]The engine could not find the local image {Markup.Escape(plan.FullImageReference)} after the build.[/]");
            return 4;
        }
        AnsiConsole.MarkupLine($"[green]done[/]    {Markup.Escape(plan.FullImageReference)} ([grey]{image.SizeBytes / 1024 / 1024} MB[/])");

        return 0;
    }
}
