namespace Kubernator.Core.Containers;

public sealed class BuildStaging : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("kubernator-build-");

    public string ContextDirectory => directory.FullName;

    public static string ResolveOutput(string source, string output)
    {
        var fullOutput = Path.GetFullPath(output);
        if (IsWithin(ResolveDirectory(source), ResolveDirectory(fullOutput)))
        {
            throw new ArgumentException("Choose an output folder separate from the application, such as its .kubernator subfolder.", nameof(output));
        }
        return fullOutput;
    }

    public Task PrepareAsync(string source, string output, CancellationToken ct = default) =>
        Task.Run(() =>
        {
            var root = ResolveDirectory(source);
            var excluded = ResolveDirectory(output);
            var scratch = ResolveDirectory(ContextDirectory);
            HashSet<string> ancestors = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            CopyTree(root, ContextDirectory);
            CopyFile(Path.Combine(output, "Dockerfile"), Path.Combine(ContextDirectory, "Dockerfile"));
            var ignore = Path.Combine(output, ".dockerignore");
            if (File.Exists(ignore)) CopyFile(ignore, Path.Combine(ContextDirectory, ".dockerignore"));

            void CopyTree(string current, string target)
            {
                if (!ancestors.Add(current)) throw new IOException($"The application contains a directory link cycle at {current}.");
                Directory.CreateDirectory(target);
                foreach (var entry in new DirectoryInfo(current).EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    var resolved = (entry.Attributes & FileAttributes.ReparsePoint) == 0
                        ? entry.FullName
                        : entry.ResolveLinkTarget(true)?.FullName ?? throw new IOException($"Could not resolve {entry.FullName}.");
                    if (!IsWithin(resolved, root)) throw new IOException($"The application contains a link outside its folder: {entry.FullName}.");
                    if (IsWithin(resolved, excluded) || IsWithin(resolved, scratch)) continue;
                    var destination = Path.Combine(target, entry.Name);
                    if (entry is DirectoryInfo) CopyTree(resolved, destination);
                    else CopyFile(resolved, destination);
                }
                ancestors.Remove(current);
            }
        }, ct);

    private static void CopyFile(string source, string destination)
    {
        File.Copy(source, destination, overwrite: true);
        if (OperatingSystem.IsWindows() && File.GetAttributes(destination).HasFlag(FileAttributes.ReadOnly))
        {
            File.SetAttributes(destination, File.GetAttributes(destination) & ~FileAttributes.ReadOnly);
        }
    }

    private static bool IsWithin(string candidate, string root)
    {
        var relative = Path.GetRelativePath(root, candidate);
        return relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !Path.IsPathRooted(relative);
    }

    private static string ResolveDirectory(string path)
    {
        var info = new DirectoryInfo(path);
        if (info.Parent is null) return info.FullName;
        var absolute = Path.Combine(ResolveDirectory(info.Parent.FullName), info.Name);
        var resolved = new DirectoryInfo(absolute);
        return resolved.Exists && resolved.LinkTarget is not null
            ? resolved.ResolveLinkTarget(true)!.FullName
            : absolute;
    }

    public void Dispose() => directory.Delete(recursive: true);
}
