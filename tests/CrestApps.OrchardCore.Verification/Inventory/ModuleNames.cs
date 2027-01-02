namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Maps names found in code to modules.
/// </summary>
internal static class ModuleNames
{
    private static readonly string[] _companions = [".Abstractions", ".Core"];

    /// <summary>
    /// Gets the module a project belongs to: itself, or the module its Abstractions or Core library is for.
    /// </summary>
    /// <param name="project">The name of the project.</param>
    /// <param name="modules">The names of the modules.</param>
    public static string Owner(
        string project,
        IReadOnlySet<string> modules)
    {
        if (modules.Contains(project))
        {
            return project;
        }

        foreach (var suffix in _companions)
        {
            if (project.EndsWith(suffix, StringComparison.Ordinal))
            {
                var owner = project.Substring(0, project.Length - suffix.Length);

                return modules.Contains(owner)
                    ? owner
                    : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the longest of some names, such as those of the projects, that a namespace or ID begins with.
    /// </summary>
    /// <param name="name">The name, such as <c>CrestApps.OrchardCore.AI.Chat.Models</c>.</param>
    /// <param name="prefixes">The names to look for.</param>
    public static string LongestPrefix(
        string name,
        IReadOnlySet<string> prefixes)
    {
        while (name.Length > 0)
        {
            if (prefixes.Contains(name))
            {
                return name;
            }

            var dot = name.LastIndexOf('.');
            name = dot < 0
                ? string.Empty
                : name.Substring(0, dot);
        }

        return null;
    }

    /// <summary>
    /// Lists the ends of a qualified name that have at least two parts, such as <c>B.C</c> of <c>A.B.C</c>.
    /// </summary>
    /// <param name="name">The name.</param>
    public static IEnumerable<string> Tails(string name)
    {
        yield return name;

        for (var dot = name.IndexOf('.'); dot >= 0 && name.IndexOf('.', dot + 1) >= 0; dot = name.IndexOf('.', dot + 1))
        {
            yield return name.Substring(dot + 1);
        }
    }
}
