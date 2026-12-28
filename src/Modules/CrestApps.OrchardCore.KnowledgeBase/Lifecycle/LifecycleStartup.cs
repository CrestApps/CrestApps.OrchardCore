using System.Linq.Expressions;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.KnowledgeBase.Migrations;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.KnowledgeBase.Recipes;
using CrestApps.OrchardCore.KnowledgeBase.Reports;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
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
using OrchardCore.DisplayManagement.Handlers;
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
        services.TryAddScoped<KnowledgeArticlePublishGate>();
        services.AddScoped<IContentHandler, KnowledgeArticleLifecycleHandler>();
        services.AddPermissionProvider<KnowledgeLifecyclePermissionProvider>();
    }
}

/// <summary>
/// Publishing an article of a governed category asks Approvals.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(ApprovalsConstants.Features.Approvals)]
public sealed class LifecycleApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<IKnowledgeArticleApprovalGateway, KnowledgeArticleApprovalGateway>();
        services.AddDisplayDriver<ApprovalRequest, KnowledgeArticleApprovalDisplayDriver>();
        services.AddApprovalType<KnowledgeArticleApprovalHandler>(KnowledgeLifecycleConstants.ApprovalType, type =>
        {
            type.DisplayName = LocalizationSource.Create<LifecycleApprovalsStartup>("Knowledge article");
            type.Description = LocalizationSource.Create<LifecycleApprovalsStartup>("Publishing an article of a governed knowledge base category.");

            // A forwarded e-mail must not be enough to publish an article.
            type.RequireSignedInDecision = true;
        });
    }
}

/// <summary>
/// Reminds an article's owner to review it on its review date, as a kind of follow-up.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(FollowUpsConstants.Features.FollowUps)]
public sealed class LifecycleFollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<SiteCalendar>();
        services.TryAddScoped<KnowledgeArticleReviewScheduler>();
        services.AddFollowUpKind<KnowledgeArticleReviewFollowUpHandler>(KnowledgeLifecycleConstants.ReviewFollowUpKind, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<LifecycleFollowUpsStartup>("Knowledge article review");
            kind.Description = LocalizationSource.Create<LifecycleFollowUpsStartup>("Reminds the owner of a published article to review it. The days are counted from the article's review date: 0 is the day itself.");
            kind.DefaultOffsets = [TimeSpan.Zero];
        });
        services.AddScoped<IContentHandler, KnowledgeArticleReviewFollowUpTrigger>();
        services.AddResumableStep<KnowledgeArticleReviewFollowUpsStep>();
        services.AddDataMigration<KnowledgeArticleReviewFollowUpsMigrations>();
    }
}

/// <summary>
/// Create Article from a ticket, the ticket's Knowledge panel and the DocumentedBy link kind.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(TicketsConstants.Features.Tickets)]
public sealed class LifecycleTicketsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecordLinkKind(
            KnowledgeLifecycleConstants.DocumentedBy,
            KnowledgeLifecycleConstants.Documents,
            LocalizationSource.Create<LifecycleTicketsStartup>("Documented by"),
            LocalizationSource.Create<LifecycleTicketsStartup>("Documents"));
        services.TryAddScoped<KnowledgeArticleDrafts>();
        services.AddContentPart<global::CrestApps.OrchardCore.Tickets.Models.TicketPart>()
            .UseDisplayDriver<TicketKnowledgeArticlesDisplayDriver>();
    }
}

/// <summary>
/// The lifecycle workflow events and the Retire Knowledge Article task.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class LifecycleWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IKnowledgeArticleLifecycleObserver, KnowledgeArticleWorkflowObserver>());
        services.AddActivity<KnowledgeArticleStateChangedEvent, KnowledgeArticleEventDisplayDriver<KnowledgeArticleStateChangedEvent>>();
        services.AddActivity<KnowledgeArticleReviewDueEvent, KnowledgeArticleEventDisplayDriver<KnowledgeArticleReviewDueEvent>>();
        services.AddActivity<RetireKnowledgeArticleTask, RetireKnowledgeArticleTaskDisplayDriver>();
    }
}

/// <summary>
/// Describes the lifecycle and governance parts to CrestApps Recipes.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class LifecycleRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddScoped<IContentSchemaDefinition, KnowledgeArticleLifecyclePartSchemaDefinition>()
            .AddScoped<IContentSchemaDefinition, KnowledgeCategoryGovernancePartSchemaDefinition>();
}

/// <summary>
/// The schemas of the lifecycle workflow activities.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class LifecycleWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<KnowledgeArticleStateChangedEventSchema>()
            .AddWorkflowActivitySchema<KnowledgeArticleReviewDueEventSchema>()
            .AddWorkflowActivitySchema<RetireKnowledgeArticleTaskSchema>();
}

/// <summary>
/// The knowledge articles data set of the Knowledge Base data source.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class LifecycleDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IKnowledgeBaseReportDataSet, KnowledgeArticlesReportDataSet>();
}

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
    private readonly IServiceProvider _services;

    // The approval gateway is there only with Approvals on.
    public KnowledgeArticleLifecyclePartDisplayDriver(IServiceProvider services)
    {
        _services = services;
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
                && _services.GetService<IKnowledgeArticleApprovalGateway>() is { } gateway
                && await gateway.HasChangedSinceRequestAsync(part.ContentItem);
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
/// The lifecycle editor of an article.
/// </summary>
public class KnowledgeArticleLifecycleViewModel
{
    public List<string> Owner { get; set; } = [];

    public DateOnly? ReviewDate { get; set; }

    public bool KnownError { get; set; }

    public string KnownErrorTicketId { get; set; }

    [BindNever]
    public KnowledgeArticleState State { get; set; }

    [BindNever]
    public bool ChangedSinceRequest { get; set; }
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
/// The governance editor of a category.
/// </summary>
public class KnowledgeCategoryGovernanceViewModel
{
    public bool RequiresApproval { get; set; }
}

/// <summary>
/// Starts when an article moves to another state. Input: ContentItemId, Title, State, Previous, OwnerId.
/// </summary>
public sealed class KnowledgeArticleStateChangedEvent : EventActivity
{
    private readonly IStringLocalizer S;

    public KnowledgeArticleStateChangedEvent(IStringLocalizer<KnowledgeArticleStateChangedEvent> stringLocalizer) => S = stringLocalizer;

    public override string Name => nameof(KnowledgeArticleStateChangedEvent);

    public override LocalizedString DisplayText => S["Knowledge Article State Changed"];

    public override LocalizedString Category => S["Knowledge base"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => [new Outcome(S["Done"])];

    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => Outcome("Done");
}

/// <summary>
/// Starts when an article is due for review, with each step of its follow-up, after its owner was told. Input:
/// ContentItemId, Title, OwnerId, ReviewDate (yyyy-MM-dd).
/// </summary>
public sealed class KnowledgeArticleReviewDueEvent : EventActivity
{
    private readonly IStringLocalizer S;

    public KnowledgeArticleReviewDueEvent(IStringLocalizer<KnowledgeArticleReviewDueEvent> stringLocalizer) => S = stringLocalizer;

    public override string Name => nameof(KnowledgeArticleReviewDueEvent);

    public override LocalizedString DisplayText => S["Knowledge Article Review Due"];

    public override LocalizedString Category => S["Knowledge base"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => [new Outcome(S["Done"])];

    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => Outcome("Done");
}

/// <summary>
/// Shows a knowledge article event in the workflow editor; it has nothing to set.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class KnowledgeArticleEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : EventActivity
{
}

/// <summary>
/// Retires an article: it leaves the help center and stays, Retired, for the record. Its field is Liquid giving the
/// article's content item id.
/// </summary>
public sealed class RetireKnowledgeArticleTask : TaskActivity<RetireKnowledgeArticleTask>
{
    private readonly IContentManager _contentManager;
    private readonly KnowledgeArticlePublishGate _gate;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;
    private readonly IStringLocalizer S;

    public RetireKnowledgeArticleTask(IContentManager contentManager, KnowledgeArticlePublishGate gate, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RetireKnowledgeArticleTask> stringLocalizer)
    {
        _contentManager = contentManager;
        _gate = gate;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    public override LocalizedString DisplayText => S["Retire Knowledge Article"];

    public override LocalizedString Category => S["Knowledge base"];

    /// <summary>
    /// Gets or sets the Liquid that gives the article's content item id.
    /// </summary>
    public string ArticleIdExpression
    {
        get => GetProperty(() => "{{ Workflow.Input.ContentItemId }}");
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Failed"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(ArticleIdExpression), workflowContext, null))?.Trim();

        if (string.IsNullOrEmpty(id) || await _contentManager.GetAsync(id, VersionOptions.Published) is not { } article || !article.Has<KnowledgeArticleLifecyclePart>())
        {
            workflowContext.LastResult = S["The published article wasn't found."].Value;

            return Outcome("Failed");
        }

        _gate.Retire(article.ContentItemId);
        await _contentManager.UnpublishAsync(article);

        return Outcome("Done");
    }
}

/// <summary>
/// The editor of <see cref="RetireKnowledgeArticleTask"/>.
/// </summary>
public sealed class RetireKnowledgeArticleTaskDisplayDriver : ActivityDisplayDriver<RetireKnowledgeArticleTask, RetireKnowledgeArticleTaskViewModel>
{
    protected override void EditActivity(RetireKnowledgeArticleTask activity, RetireKnowledgeArticleTaskViewModel model)
        => model.ArticleIdExpression = activity.ArticleIdExpression;

    protected override void UpdateActivity(RetireKnowledgeArticleTaskViewModel model, RetireKnowledgeArticleTask activity)
        => activity.ArticleIdExpression = model.ArticleIdExpression?.Trim();
}

/// <summary>
/// The fields of <see cref="RetireKnowledgeArticleTask"/>.
/// </summary>
public class RetireKnowledgeArticleTaskViewModel
{
    public string ArticleIdExpression { get; set; }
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
