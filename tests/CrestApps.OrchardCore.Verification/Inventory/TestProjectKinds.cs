namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Tells the kind of a test project by its name.
/// </summary>
internal static class TestProjectKinds
{
    private static readonly (string Suffix, TestKind Kind)[] _kinds =
    [
        (".PlaywrightTests", TestKind.Browser),
        (".FeatureActivationTests", TestKind.Activation),
        (".DistributedTests", TestKind.Distributed),
        (".IntegrationTests", TestKind.Integration),
        ("CrestApps.OrchardCore.Tests", TestKind.Unit),
    ];

    /// <summary>
    /// Gets the kind, or <see langword="null"/> for a project without tests of modules, such as a shared host.
    /// </summary>
    /// <param name="project">The name of the project.</param>
    public static TestKind? Find(string project)
    {
        ArgumentNullException.ThrowIfNull(project);

        foreach (var (suffix, kind) in _kinds)
        {
            if (project.EndsWith(suffix, StringComparison.Ordinal))
            {
                return kind;
            }
        }

        return null;
    }
}
