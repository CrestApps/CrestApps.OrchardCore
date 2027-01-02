using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The Knowledge Base Lifecycle permissions.
/// </summary>
public static class KnowledgeLifecyclePermissions
{
    /// <summary>
    /// Retire articles and read the articles' lifecycle data set.
    /// </summary>
    public static readonly Permission ManageArticles = new("ManageKnowledgeArticles", LocalizationSource.Create("Manage knowledge article lifecycle", typeof(KnowledgeLifecyclePermissions)));
}
