using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Keeps project types in the Projects collection.
/// </summary>
public sealed class ProjectTypeStore : DocumentCatalog<ProjectType, ProjectTypeIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTypeStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ProjectTypeStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Finds the type with a name, whatever its case.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The type, or <see langword="null"/>.</returns>
    public async Task<ProjectType> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var type = await Session.Query<ProjectType, ProjectTypeIndex>(index => index.Name == name.Trim(), collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return type is null ? null : await LoadedAsync(type);
    }
}
