using System.Linq.Expressions;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.KnowledgeBase.Reports;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Helpers;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Adds the lifecycle part to the Knowledge Article type and the governance part to the category term type, and the
/// index of the articles' lifecycle.
/// </summary>
internal sealed class KnowledgeLifecycleMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public KnowledgeLifecycleMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(KnowledgeLifecycleConstants.PartName, part => part
            .Attachable()
            .WithDisplayName("Article Lifecycle")
            .WithDescription("An article's owner, review date, state and known error."));
        await _contentDefinitionManager.AlterPartDefinitionAsync(KnowledgeLifecycleConstants.GovernancePartName, part => part
            .Attachable()
            .WithDisplayName("Category Governance")
            .WithDescription("Whether publishing an article of the category needs approval."));

        if (await _contentDefinitionManager.GetTypeDefinitionAsync(KnowledgeBaseConstants.ArticleType) is not null)
        {
            await _contentDefinitionManager.AlterTypeDefinitionAsync(KnowledgeBaseConstants.ArticleType, type => type
                .WithPart(KnowledgeLifecycleConstants.PartName, part => part.WithPosition("15")));
        }

        if (await _contentDefinitionManager.GetTypeDefinitionAsync(KnowledgeBaseConstants.CategoryTermType) is not null)
        {
            await _contentDefinitionManager.AlterTypeDefinitionAsync(KnowledgeBaseConstants.CategoryTermType, type => type
                .WithPart(KnowledgeLifecycleConstants.GovernancePartName, part => part.WithPosition("20")));
        }

        await KnowledgeArticleLifecycleIndex.CreateTableAsync(SchemaBuilder);

        return 1;
    }
}
