using System.ComponentModel;
using Kubernator.Core.Generation;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Kubernator.Cli.Commands;

internal sealed class ExistingImageCommand(LocalImageService images) : AsyncCommand<ExistingImageCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<image>")]
        [Description("A named Linux image in the local container engine.")]
        public string Image { get; init; } = string.Empty;

        [CommandOption("-o|--output <dir>")]
        [Description("Generate manifests in a new or empty directory. Omit to inspect the image only.")]
        public string? Output { get; init; }

        [CommandOption("--port <port>")]
        [Description("Use this TCP port instead of the ports declared by the image.")]
        public int? Port { get; init; }

        public override ValidationResult Validate()
        {
            if (Port is < 1 or > 65535) return ValidationResult.Error("Port must be between 1 and 65535.");
            if (Port.HasValue && string.IsNullOrWhiteSpace(Output)) return ValidationResult.Error("--port requires --output.");
            return ValidationResult.Success();
        }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var image = await images.InspectAsync(settings.Image);
        AnsiConsole.WriteLine($"Image: {image.Reference}");
        AnsiConsole.WriteLine($"Platform: {image.OperatingSystem}/{image.Architecture}");
        AnsiConsole.WriteLine($"Declared TCP ports: {(image.TcpPorts.Count == 0 ? "none" : string.Join(", ", image.TcpPorts))}");
        foreach (var warning in image.Warnings)
        {
            AnsiConsole.WriteLine(warning);
        }
        if (!string.IsNullOrWhiteSpace(settings.Output))
        {
            var result = await images.GenerateAsync(image.Reference, Path.GetFullPath(settings.Output), settings.Port, expectedImageId: image.Id);
            AnsiConsole.WriteLine($"Generated {result.WrittenFiles.Count} files in {result.OutputDirectory}");
        }
        return 0;
    }
}
