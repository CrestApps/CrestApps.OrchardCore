using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Keeps project templates in the Projects collection.
/// </summary>
public sealed class ProjectTemplateStore : DocumentCatalog<ProjectTemplate, ProjectTemplateIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplateStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ProjectTemplateStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Lists the templates new projects may start from, by name.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The templates.</returns>
    public async Task<IReadOnlyList<ProjectTemplate>> ListActiveAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<ProjectTemplate, ProjectTemplateIndex>(index => index.Active, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken));
}
