using System.Linq.Expressions;
using CrestApps.OrchardCore.KnowledgeBase.Reports;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore;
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
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Registers the Knowledge Base Lifecycle feature: owners, review dates, the states and the approval of
/// governed categories.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
public sealed class LifecycleStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<KnowledgeLifecycleMigrations>()
            .AddIndexProvider<KnowledgeArticleLifecycleIndexProvider>();
        services.AddContentPart<KnowledgeArticleLifecyclePart>()
            .UseDisplayDriver<KnowledgeArticleLifecyclePartDisplayDriver>();
        services.AddContentPart<KnowledgeCategoryGovernancePart>()
            .UseDisplayDriver<KnowledgeCategoryGovernancePartDisplayDriver>();
        services.TryAddScoped<KnowledgeArticleGovernance>();
        services.AddLazy<IContentManager>();
        services.AddLazy<IEnumerable<IKnowledgeArticleLifecycleObserver>>();
        services.TryAddScoped<KnowledgeArticlePublishGate>();
        services.AddScoped<IContentHandler, KnowledgeArticleLifecycleHandler>();
        services.AddPermissionProvider<KnowledgeLifecyclePermissionProvider>();
    }
}

internal sealed class KnowledgeLifecyclePermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [KnowledgeLifecyclePermissions.ManageArticles];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _permissions },
            new PermissionStereotype { Name = OrchardCoreConstants.Roles.Editor, Permissions = _permissions },
        ];
}

/// <summary>
/// Edits an article's lifecycle: owner, review date, known error; shows its state.
/// </summary>
internal sealed class KnowledgeArticleLifecyclePartDisplayDriver : ContentPartDisplayDriver<KnowledgeArticleLifecyclePart>
{
    private readonly IKnowledgeArticleApprovalGateway _approvals;

    // The approval gateway is there only with Approvals on.
    public KnowledgeArticleLifecyclePartDisplayDriver(IKnowledgeArticleApprovalGateway approvals = null)
    {
        _approvals = approvals;
    }

    public override IDisplayResult Edit(KnowledgeArticleLifecyclePart part, BuildPartEditorContext context)
        => Initialize<KnowledgeArticleLifecycleViewModel>(GetEditorShapeType(context), async model =>
        {
            model.Owner = string.IsNullOrEmpty(part.OwnerId) ? [] : [part.OwnerId];
            model.ReviewDate = part.ReviewDate;
            model.KnownError = part.KnownError;
            model.KnownErrorTicketId = part.KnownErrorTicketId;
            model.State = part.State;
            model.ChangedSinceRequest = part.State == KnowledgeArticleState.InReview
                && _approvals is not null
                && await _approvals.HasChangedSinceRequestAsync(part.ContentItem);
        });

    public override async Task<IDisplayResult> UpdateAsync(KnowledgeArticleLifecyclePart part, UpdatePartEditorContext context)
    {
        var model = new KnowledgeArticleLifecycleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        part.OwnerId = model.Owner?.FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));
        part.ReviewDate = model.ReviewDate;
        part.KnownError = model.KnownError;
        part.KnownErrorTicketId = model.KnownError && !string.IsNullOrWhiteSpace(model.KnownErrorTicketId) ? model.KnownErrorTicketId.Trim() : null;

        return Edit(part, context);
    }
}

/// <summary>
/// Edits whether a category is governed.
/// </summary>
internal sealed class KnowledgeCategoryGovernancePartDisplayDriver : ContentPartDisplayDriver<KnowledgeCategoryGovernancePart>
{
    public override IDisplayResult Edit(KnowledgeCategoryGovernancePart part, BuildPartEditorContext context)
        => Initialize<KnowledgeCategoryGovernanceViewModel>(GetEditorShapeType(context), model => model.RequiresApproval = part.RequiresApproval);

    public override async Task<IDisplayResult> UpdateAsync(KnowledgeCategoryGovernancePart part, UpdatePartEditorContext context)
    {
        var model = new KnowledgeCategoryGovernanceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        part.RequiresApproval = model.RequiresApproval;

        return Edit(part, context);
    }
}

/// <summary>
/// Starts the lifecycle workflow events after the work commits.
/// </summary>
internal sealed class KnowledgeArticleWorkflowObserver : IKnowledgeArticleLifecycleObserver
{
    public Task StateChangedAsync(ContentItem article, KnowledgeArticleState previous, KnowledgeArticleState current, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(KnowledgeArticleStateChangedEvent), article, new Dictionary<string, object>
        {
            ["State"] = current.ToString(),
            ["Previous"] = previous.ToString(),
        });

    public Task ReviewDueAsync(ContentItem article, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(KnowledgeArticleReviewDueEvent), article, new Dictionary<string, object>
        {
            ["ReviewDate"] = article.GetOrCreate<KnowledgeArticleLifecyclePart>().ReviewDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        });

    private static Task TriggerAsync(string name, ContentItem article, Dictionary<string, object> input)
    {
        input["ContentItemId"] = article.ContentItemId;
        input["Title"] = article.DisplayText;
        input["OwnerId"] = article.GetOrCreate<KnowledgeArticleLifecyclePart>().OwnerId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, article.ContentItemId));

        return Task.CompletedTask;
    }
}

internal abstract class KnowledgeArticleEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Knowledge Base";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class KnowledgeArticleStateChangedEventSchema : KnowledgeArticleEventSchemaBase
{
    public override string Name => nameof(KnowledgeArticleStateChangedEvent);

    protected override string DisplayText => "Knowledge Article State Changed";

    protected override string Description => "Starts when an article moves to another state (Draft, InReview, Published, Retired). Input: ContentItemId, Title, State, Previous, OwnerId.";
}

internal sealed class KnowledgeArticleReviewDueEventSchema : KnowledgeArticleEventSchemaBase
{
    public override string Name => nameof(KnowledgeArticleReviewDueEvent);

    protected override string DisplayText => "Knowledge Article Review Due";

    protected override string Description => "Starts when an article is due for review, with each step of its follow-up, after its owner was told. Needs the Follow-ups feature. Input: ContentItemId, Title, OwnerId, ReviewDate.";
}

internal sealed class RetireKnowledgeArticleTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RetireKnowledgeArticleTask);

    protected override string DisplayText => "Retire Knowledge Article";

    protected override string Description => "Retires a published article: it leaves the help center and stays, Retired, for the record.";

    protected override string Category => "Knowledge Base";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return (nameof(RetireKnowledgeArticleTask.ArticleIdExpression), WorkflowActivitySchemaBuilders.String("Liquid giving the article's content item id; the default is {{ Workflow.Input.ContentItemId }}."));
    }
}

/// <summary>
/// One row per article with a lifecycle (its latest version): state, owner, review date and known error, for people who
/// manage the knowledge base.
/// </summary>
internal sealed class KnowledgeArticlesReportDataSet : IndexedReportDataSet<ContentItem, KnowledgeArticleLifecycleIndex, KnowledgeArticleRow>, IKnowledgeBaseReportDataSet
{
    public const string DataSetName = "KnowledgeArticles";

    public KnowledgeArticlesReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<KnowledgeArticlesReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Knowledge articles"], stringLocalizer["One row per knowledge article: its state, owner, review date and whether it is a known error."]),
            session,
            authorizationService,
            null,
            KnowledgeLifecyclePermissions.ManageArticles)
    {
        var S = stringLocalizer;
        var group = S["Article"].Value;

        AddField("ContentItemId", S["Article ID"], DataFieldType.Text, row => row.Article.ContentItemId, group).Identifier();
        AddField("Title", S["Title"], DataFieldType.Text, row => row.Article.DisplayText, group);
        AddField("State", S["State"], DataFieldType.Text, row => row.Part.State.ToString(), group);
        AddField("OwnerId", S["Owner ID"], DataFieldType.Text, row => row.Part.OwnerId, group).Identifier(ReportDataReferences.User());
        AddField("ReviewDate", S["Review date"], DataFieldType.Date, row => row.Part.ReviewDate?.ToDateTime(TimeOnly.MinValue), group);
        AddField("KnownError", S["Known error"], DataFieldType.Boolean, row => row.Part.KnownError, group);
        AddField("KnownErrorTicketId", S["Problem ticket ID"], DataFieldType.Text, row => row.Part.KnownErrorTicketId, group);
        AddField("ModifiedUtc", S["Changed"], DataFieldType.DateTime, row => row.Article.ModifiedUtc, group);

        CompleteDescription();
    }

    protected override bool CanAggregate => false;

    protected override IEnumerable<KnowledgeArticleRow> GetRows(ContentItem document)
        => [new KnowledgeArticleRow(document, document.GetOrCreate<KnowledgeArticleLifecyclePart>())];

    protected override IReadOnlyDictionary<string, Expression<Func<KnowledgeArticleLifecycleIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<KnowledgeArticleLifecycleIndex, string>>>(StringComparer.Ordinal)
        {
            ["ContentItemId"] = index => index.ContentItemId,
        };
}

/// <summary>
/// An article with its lifecycle, as a row of the knowledge articles data set.
/// </summary>
/// <param name="Article">The article.</param>
/// <param name="Part">Its lifecycle.</param>
internal sealed record KnowledgeArticleRow(ContentItem Article, KnowledgeArticleLifecyclePart Part);
