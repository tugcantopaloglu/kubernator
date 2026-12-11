namespace Kubernator.Web.Components.Layout;

internal sealed record WorkspaceTool(string Path, string Label, string Icon, string Description);

internal static class WorkspaceTools
{
    internal static readonly (string Name, WorkspaceTool[] Tools)[] Groups =
    [
        ("Containerize", [
            new("analyze", "Analyze application", "scope", "Detect the runtime and inspect dependencies."),
            new("build", "Build image", "package", "Generate a Dockerfile and build a local image."),
            new("existing-image", "Use existing image", "disk", "Prepare a local image for Kubernetes without rebuilding it."),
            new("generate", "Generate manifests", "file", "Create the Dockerfile and Kubernetes resources."),
            new("bundle", "Package bundle", "layers", "Pack images and manifests for offline delivery.")
        ]),
        ("Verify", [
            new("validate", "Validate deployment", "check2", "Test a workload on a disposable kind cluster."),
            new("scan", "Scan dependencies", "bug", "Find matches in the offline vulnerability database."),
            new("sign", "Sign bundle", "key", "Create keys, sign a bundle, or check its signature."),
            new("verify", "Verify bundle", "shield", "Check a bundle’s integrity and signature.")
        ]),
        ("Deployment", [
            new("deploy", "Deploy manifests", "arrow-r", "Apply manifests to a Kubernetes context."),
            new("manifests", "Manifest editor", "file", "Review and edit generated manifests."),
            new("helm", "Helm chart", "helm", "Render a chart with templates and values."),
            new("kustomize", "Kustomize", "layers", "Render a base and environment overlays."),
            new("gitops", "GitOps", "git", "Generate Argo CD application resources."),
            new("pipeline", "CI/CD pipeline", "flow", "Generate a pipeline for your CI platform."),
            new("tls-rotation", "TLS rotation", "cert", "Schedule self-signed certificate renewal.")
        ]),
        ("Infrastructure", [
            new("clusters", "Cluster contexts", "git", "Register a remote Kubernetes context."),
            new("cluster", "Cluster provisioning", "layers", "Prepare and maintain a cluster."),
            new("monitor", "Monitor workloads", "stetho", "Inspect the state of Kubernetes workloads."),
            new("pull", "Pull images", "download", "Save container images for offline transfer."),
            new("rehost", "Rehost images", "arrow-r", "Load and publish image archives to a registry.")
        ]),
        ("Administration", [
            new("doctor", "Environment check", "stetho", "Check the container engine, tools, and workspace."),
            new("vulndb", "Vulnerability database", "database", "Manage the local OSV database."),
            new("vault", "Key vault", "key", "Manage the signing keys stored on this host."),
            new("update", "Software updates", "update", "Check the release manifest for updates."),
            new("guide", "Operator guide", "info", "Follow the steps from publish output to deployment.")
        ])
    ];

    internal static WorkspaceTool? Find(string path) =>
        Groups.SelectMany(group => group.Tools).FirstOrDefault(tool => tool.Path == path);
}
