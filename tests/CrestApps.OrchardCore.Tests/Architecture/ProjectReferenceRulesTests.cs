using System.IO;
using System.Xml.Linq;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Enforces the reusable module graph at the level of MSBuild project references, not only compiled
/// metadata. A <c>&lt;ProjectReference&gt;</c> is checked even when nothing in the referenced project is
/// used yet, so an inverted dependency is caught the moment it is declared rather than only once code
/// starts consuming it.
/// </summary>
public sealed class ProjectReferenceRulesTests
{
    private static readonly string[] _foundationProjectMarkers =
    [
        "CrestApps.OrchardCore.Payments",
        "CrestApps.OrchardCore.Checkout",
        "CrestApps.OrchardCore.Taxation",
        "CrestApps.OrchardCore.Addresses",
    ];

    private static readonly string[] _forbiddenFoundationReferences =
    [
        "CrestApps.OrchardCore.Stripe",
        "CrestApps.OrchardCore.PayLater",
        "CrestApps.OrchardCore.Subscriptions",
        "CrestApps.OrchardCore.Storefront",
        "CrestApps.OrchardCore.Admin",
        "CrestApps.OrchardCore.Commerce",
    ];

    // Neutral contracts that share a forbidden prefix: the API's shared shapes (money, paging, problems, idempotency)
    // depend only on abstractions, so the foundation and reusable modules may map their endpoints with them; the
    // commerce building blocks (e-mail templates, store profile and places) depend only on abstractions too.
    private static readonly string[] _neutralReferences =
    [
        "CrestApps.OrchardCore.Commerce.Api.Core",
        "CrestApps.OrchardCore.Commerce.Abstractions",
        "CrestApps.OrchardCore.Commerce.Core",
    ];

    // Reusable, purchase-agnostic modules that other commerce modules build on. Like the foundation
    // abstractions, they must never depend on a concrete gateway or a presentation/orchestration module.
    private static readonly string[] _reusableModuleMarkers =
    [
        "CrestApps.OrchardCore.Products",
        "CrestApps.OrchardCore.Users",
    ];

    // Presentation and orchestration modules a reusable module (including Subscriptions) must never
    // reference, so the dependency direction always points from presentation toward reusable contracts.
    private static readonly string[] _presentationReferences =
    [
        "CrestApps.OrchardCore.Storefront",
        "CrestApps.OrchardCore.Admin",
        "CrestApps.OrchardCore.Commerce",
    ];

    /// <summary>
    /// The payment ledger lives in Transactions and Checkout writes to it, so the reference points one
    /// way only. A Transactions project that reached back into Checkout would make the ledger unusable
    /// without the checkout that happens to fill it today.
    /// </summary>
    [Fact]
    public void TransactionsProjects_NeverReferenceCheckout()
    {
        var offenders = new List<string>();
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");

        foreach (var project in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var name = Path.GetFileNameWithoutExtension(project);

            if (!name.StartsWith("CrestApps.OrchardCore.Transactions", StringComparison.Ordinal))
            {
                continue;
            }

            // The Transactions *module* may consume the checkout's contracts to settle a transaction
            // online; what it must never take is the checkout's implementation.
            foreach (var reference in ReadProjectReferenceNames(project))
            {
                if (reference.StartsWith("CrestApps.OrchardCore.Checkout", StringComparison.Ordinal) &&
                    !string.Equals(reference, "CrestApps.OrchardCore.Checkout.Abstractions", StringComparison.Ordinal))
                {
                    offenders.Add($"{name} -> {reference}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "Transactions owns the payment ledger and must not depend on the checkout that writes to it. Offending references: " +
            string.Join(", ", offenders) + ".");
    }

    /// <summary>
    /// The second reading of the calling rules finds a mistake in the first one only while it shares nothing with it.
    /// </summary>
    [Fact]
    public void TheReferenceReadingOfTheCallingRules_ReferencesNothing()
    {
        // Arrange
        const string name = "CrestApps.OrchardCore.OutboundRules.Reference";
        var project = Path.Combine(FindRepositoryRoot(), "tests", name, $"{name}.csproj");

        // Act
        var document = XDocument.Load(project);

        // Assert
        Assert.Empty(document.Descendants("ProjectReference"));
        Assert.Empty(document.Descendants("PackageReference"));
    }

    /// <summary>
    /// The ACH library is the Nacha format and rules with no module behind it, so Banking, a bank debit bridge or any
    /// other originator reuses it. It references only its own projects: never Banking, Checkout or another domain.
    /// </summary>
    [Fact]
    public void AchProjects_ReferenceOnlyEachOther()
    {
        var offenders = new List<string>();
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");
        var achProjects = Directory.EnumerateFiles(sourceRoot, "CrestApps.OrchardCore.Ach.*.csproj", SearchOption.AllDirectories)
            .Where(project => !IsBuildOutput(project))
            .ToList();

        Assert.Equal(["CrestApps.OrchardCore.Ach.Abstractions", "CrestApps.OrchardCore.Ach.Core"], achProjects.Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal));

        foreach (var project in achProjects)
        {
            foreach (var reference in ReadProjectReferenceNames(project))
            {
                if (!reference.StartsWith("CrestApps.OrchardCore.Ach.", StringComparison.Ordinal))
                {
                    offenders.Add($"{Path.GetFileNameWithoutExtension(project)} -> {reference}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "The ACH library must not depend on the modules that originate entries. Offending references: " +
            string.Join(", ", offenders) + ".");
    }

    [Fact]
    public void AbstractionProjects_OnlyReferenceOtherAbstractions()
    {
        var abstractionsRoot = Path.Combine(FindRepositoryRoot(), "src", "Abstractions");

        foreach (var project in Directory.EnumerateFiles(abstractionsRoot, "*.csproj", SearchOption.AllDirectories))
        {
            foreach (var reference in ReadProjectReferenceNames(project))
            {
                Assert.True(
                    reference.Contains(".Abstractions", StringComparison.Ordinal),
                    $"Abstraction project '{Path.GetFileName(project)}' must only reference other abstraction " +
                    $"projects, but references '{reference}'. Abstractions are a pure contract layer.");
            }
        }
    }

    [Fact]
    public void FoundationProjects_DoNotReferenceProvidersOrPresentation()
    {
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");

        foreach (var project in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var projectName = Path.GetFileNameWithoutExtension(project);

            if (!IsFoundationProject(projectName))
            {
                continue;
            }

            foreach (var reference in ReadProjectReferenceNames(project))
            {
                var offending = _neutralReferences.Contains(reference, StringComparer.Ordinal)
                    ? null
                    : _forbiddenFoundationReferences.FirstOrDefault(forbidden =>
                        reference.StartsWith(forbidden, StringComparison.Ordinal));

                Assert.True(
                    offending is null,
                    $"Foundation project '{projectName}' must stay provider- and presentation-neutral, but " +
                    $"references '{reference}'. Concrete providers and storefront/admin adapters depend on the " +
                    "foundation, never the reverse.");
            }
        }
    }

    private static bool IsFoundationProject(string projectName)
        => _foundationProjectMarkers.Any(marker =>
            projectName.Equals(marker, StringComparison.Ordinal) ||
            projectName.StartsWith(marker + ".", StringComparison.Ordinal));

    [Fact]
    public void ReusableModules_DoNotReferenceProvidersOrPresentation()
    {
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");

        foreach (var project in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var projectName = Path.GetFileNameWithoutExtension(project);

            if (!IsReusableModule(projectName))
            {
                continue;
            }

            foreach (var reference in ReadProjectReferenceNames(project))
            {
                var offending = _neutralReferences.Contains(reference, StringComparer.Ordinal)
                    ? null
                    : _forbiddenFoundationReferences.FirstOrDefault(forbidden =>
                        reference.StartsWith(forbidden, StringComparison.Ordinal));

                Assert.True(
                    offending is null,
                    $"Reusable module '{projectName}' must stay provider- and presentation-neutral, but " +
                    $"references '{reference}'. Providers, subscriptions, and storefront/admin adapters depend " +
                    "on the reusable catalog, never the reverse.");
            }
        }
    }

    [Fact]
    public void Subscriptions_DoNotReferencePresentation()
    {
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");

        foreach (var project in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var projectName = Path.GetFileNameWithoutExtension(project);

            if (!projectName.StartsWith("CrestApps.OrchardCore.Subscriptions", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var reference in ReadProjectReferenceNames(project))
            {
                // The shared contracts and implementations of a presentation area (its .Abstractions and .Core, such
                // as the commerce e-mail templates) are reusable building blocks, not presentation.
                var offending = IsSharedLibrary(reference)
                    ? null
                    : _presentationReferences.FirstOrDefault(forbidden =>
                        reference.StartsWith(forbidden, StringComparison.Ordinal));

                Assert.True(
                    offending is null,
                    $"Subscriptions project '{projectName}' may build on shared reusable contracts (including a " +
                    $"payment gateway) but must never reference commerce presentation, yet references '{reference}'.");
            }
        }
    }

    /// <summary>
    /// Every reference to a module or theme project sets <c>PrivateAssets="none"</c>, wherever it is declared. A module
    /// package tells the host it is a module through its <c>build\&lt;package&gt;.props</c>, and NuGet drops a
    /// dependency's build assets unless the reference sets <c>PrivateAssets="none"</c>. Without it the dependency's
    /// assembly is copied but never loaded as a module, so its feature is missing and every service it registers fails
    /// to resolve (production, 2026-11-16: Messaging broadcasts could not resolve <c>IOutreachEngine</c>). Hosts and test
    /// projects are held to the same rule so a reference copied from one of them into a module is already right.
    /// </summary>
    [Fact]
    public void ModuleReferences_InEveryProject_FlowToTheHost()
    {
        var root = FindRepositoryRoot();
        var moduleRoots = new[]
        {
            Path.Combine(root, "src", "Modules") + Path.DirectorySeparatorChar,
            Path.Combine(root, "src", "Themes") + Path.DirectorySeparatorChar,
        };
        var offenders = new List<string>();

        foreach (var projectRoot in new[] { Path.Combine(root, "src"), Path.Combine(root, "tests") }.Where(Directory.Exists))
        {
            foreach (var project in Directory.EnumerateFiles(projectRoot, "*.csproj", SearchOption.AllDirectories))
            {
                if (IsBuildOutput(project))
                {
                    continue;
                }

                var document = XDocument.Load(project);

                foreach (var element in document.Descendants("ProjectReference"))
                {
                    var include = element.Attribute("Include")?.Value;

                    // A path built from an MSBuild property points outside this repository (a local Orchard Core
                    // checkout, for example), never at one of its modules.
                    if (string.IsNullOrEmpty(include) || include.Contains("$(", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var target = Path.GetFullPath(Path.Combine(
                        Path.GetDirectoryName(project)!,
                        include.Replace('\\', Path.DirectorySeparatorChar)));

                    if (!moduleRoots.Any(moduleRootPath => target.StartsWith(moduleRootPath, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    var privateAssets = element.Attribute("PrivateAssets")?.Value ?? element.Element("PrivateAssets")?.Value;

                    if (!string.Equals(privateAssets, "none", StringComparison.OrdinalIgnoreCase))
                    {
                        offenders.Add($"{Path.GetFileNameWithoutExtension(project)} -> {Path.GetFileNameWithoutExtension(target)}");
                    }
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "A reference to a module or theme project must set PrivateAssets=\"none\", or a site that installs the " +
            "package gets the referenced module's assembly without loading it as a module. Offending references: " +
            string.Join(", ", offenders) + ".");
    }

    private static bool IsBuildOutput(string path)
    {
        var separator = Path.DirectorySeparatorChar;

        return path.Contains($"{separator}bin{separator}", StringComparison.OrdinalIgnoreCase) ||
            path.Contains($"{separator}obj{separator}", StringComparison.OrdinalIgnoreCase) ||
            path.Contains($"{separator}node_modules{separator}", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSharedLibrary(string projectName)
        => projectName.EndsWith(".Abstractions", StringComparison.Ordinal) ||
            projectName.EndsWith(".Core", StringComparison.Ordinal);

    private static bool IsReusableModule(string projectName)
        => _reusableModuleMarkers.Any(marker =>
            projectName.Equals(marker, StringComparison.Ordinal) ||
            projectName.StartsWith(marker + ".", StringComparison.Ordinal));

    internal static IEnumerable<string> ReadProjectReferenceNames(string projectPath)
    {
        var document = XDocument.Load(projectPath);

        foreach (var element in document.Descendants("ProjectReference"))
        {
            var include = element.Attribute("Include")?.Value;

            if (string.IsNullOrEmpty(include))
            {
                continue;
            }

            yield return Path.GetFileNameWithoutExtension(include.Replace('\\', Path.DirectorySeparatorChar));
        }
    }

    internal static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the repository root (CrestApps.OrchardCore.slnx).");
    }
}
