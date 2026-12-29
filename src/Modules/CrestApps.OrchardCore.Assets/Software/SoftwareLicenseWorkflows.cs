using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// An event of software licenses and warranties: it has no settings and one outcome.
/// </summary>
public abstract class AssetEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected AssetEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Assets"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Starts when a software license is created.
/// </summary>
public sealed class SoftwareLicenseCreatedEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseCreatedEvent(IStringLocalizer<SoftwareLicenseCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseCreated;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Created"];
}

/// <summary>
/// Starts when a software license is changed.
/// </summary>
public sealed class SoftwareLicenseUpdatedEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseUpdatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseUpdatedEvent(IStringLocalizer<SoftwareLicenseUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseUpdated;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Updated"];
}

/// <summary>
/// Starts when a software license is deleted.
/// </summary>
public sealed class SoftwareLicenseDeletedEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseDeletedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseDeletedEvent(IStringLocalizer<SoftwareLicenseDeletedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseDeleted;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Deleted"];
}

/// <summary>
/// Starts with each step of the follow-up of a software license that expires soon: once for each expiry date by default.
/// </summary>
public sealed class SoftwareLicenseExpiringEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseExpiringEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseExpiringEvent(IStringLocalizer<SoftwareLicenseExpiringEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseExpiring;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Expiring"];
}

/// <summary>
/// Starts with each step of the follow-up of a warranty that ends soon: once for each end date by default.
/// </summary>
public sealed class AssetWarrantyExpiringEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetWarrantyExpiringEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssetWarrantyExpiringEvent(IStringLocalizer<AssetWarrantyExpiringEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.AssetWarrantyExpiring;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Asset Warranty Expiring"];
}

/// <summary>
/// Installs a software license on an asset, or removes it, within the license's seats.
/// </summary>
public sealed class AssignSoftwareLicenseTask : TaskActivity<AssignSoftwareLicenseTask>
{
    private readonly SoftwareLicenseManager _licenses;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssignSoftwareLicenseTask"/> class.
    /// </summary>
    /// <param name="licenses">The license manager.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssignSoftwareLicenseTask(SoftwareLicenseManager licenses, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<AssignSoftwareLicenseTask> stringLocalizer)
    {
        _licenses = licenses;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    private IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Assets"];

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Assign Software License"];

    /// <summary>
    /// Gets or sets the license's id (Liquid).
    /// </summary>
    public string LicenseId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the asset's id (Liquid).
    /// </summary>
    public string AssetId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets whether the license is removed from the asset instead.
    /// </summary>
    public bool Remove
    {
        get => GetProperty<bool>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"]), new Outcome(S["Refused"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var licenseId = await EvaluateAsync(LicenseId, workflowContext);
        var assetId = await EvaluateAsync(AssetId, workflowContext);

        if (string.IsNullOrEmpty(licenseId) || string.IsNullOrEmpty(assetId) || await _licenses.FindByIdAsync(licenseId) is not { } license)
        {
            return Outcome("NotFound");
        }

        if (Remove)
        {
            license.AssetIds.RemoveAll(id => id == assetId);
        }
        else if (!license.AssetIds.Contains(assetId, StringComparer.Ordinal))
        {
            license.AssetIds.Add(assetId);
        }

        if (!(await _licenses.ValidateAsync(license)).Succeeded)
        {
            return Outcome("Refused");
        }

        await _licenses.UpdateAsync(license);
        workflowContext.LastResult = license.ItemId;

        return Outcome("Done");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
        => string.IsNullOrWhiteSpace(expression)
            ? null
            : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();
}

/// <summary>
/// Shows an Assets event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AssetEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AssetEventActivity
{
}

/// <summary>
/// The settings of <see cref="AssignSoftwareLicenseTask"/>.
/// </summary>
public class AssignSoftwareLicenseTaskViewModel
{
    /// <summary>
    /// Gets or sets the license's id (Liquid).
    /// </summary>
    public string LicenseId { get; set; }

    /// <summary>
    /// Gets or sets the asset's id (Liquid).
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets whether the license is removed from the asset instead.
    /// </summary>
    public bool Remove { get; set; }
}

/// <summary>
/// Shows and edits <see cref="AssignSoftwareLicenseTask"/>.
/// </summary>
public sealed class AssignSoftwareLicenseTaskDisplayDriver : ActivityDisplayDriver<AssignSoftwareLicenseTask, AssignSoftwareLicenseTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<AssignSoftwareLicenseTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssignSoftwareLicenseTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssignSoftwareLicenseTaskDisplayDriver(IStringLocalizer<AssignSoftwareLicenseTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AssignSoftwareLicenseTask activity, BuildEditorContext context)
        => Initialize<AssignSoftwareLicenseTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(AssignSoftwareLicenseTask activity, AssignSoftwareLicenseTaskViewModel model)
    {
        model.LicenseId = activity.LicenseId;
        model.AssetId = activity.AssetId;
        model.Remove = activity.Remove;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(AssignSoftwareLicenseTaskViewModel model, AssignSoftwareLicenseTask activity)
    {
        activity.LicenseId = model.LicenseId?.Trim();
        activity.AssetId = model.AssetId?.Trim();
        activity.Remove = model.Remove;
    }
}

/// <summary>
/// Starts the license events after a license is saved or deleted.
/// </summary>
internal sealed class SoftwareLicenseWorkflowHandler : CatalogEntryHandlerBase<SoftwareLicense>
{
    public override Task CreatedAsync(CreatedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseCreated, context.Model);

    public override Task UpdatedAsync(UpdatedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseUpdated, context.Model);

    public override Task DeletedAsync(DeletedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseDeleted, context.Model);
}

/// <summary>
/// Starts the expiring events when a step of the follow-up of a warranty or a software license goes out.
/// </summary>
internal sealed class AssetExpiryWorkflowObserver : IAssetExpiryObserver
{
    public Task WarrantyEndingAsync(Asset asset, CancellationToken cancellationToken = default)
    {
        var input = new Dictionary<string, object>
        {
            ["AssetId"] = asset.ItemId,
            ["Number"] = asset.Number,
            ["Name"] = asset.Name,
            ["EndDate"] = asset.Warranty?.EndDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(AssetsConstants.Events.AssetWarrantyExpiring, input, asset.ItemId));

        return Task.CompletedTask;
    }

    public Task LicenseExpiringAsync(SoftwareLicense license, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseExpiring, license);
}

/// <summary>
/// Starts the software license events after the unit of work commits.
/// </summary>
internal static class AssetWorkflowEvents
{
    public static Task TriggerAsync(string name, SoftwareLicense license)
    {
        var input = new Dictionary<string, object>
        {
            ["LicenseId"] = license.ItemId,
            ["Number"] = license.Number,
            ["Product"] = license.Product,
            ["AccountId"] = license.AccountId,
            ["Seats"] = license.Seats,
            ["AssetIds"] = license.AssetIds?.ToArray() ?? [],
            ["ExpiresOn"] = license.ExpiresOn?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, license.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes an Assets event to CrestApps Recipes.
/// </summary>
internal abstract class AssetEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Assets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class SoftwareLicenseCreatedEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseCreated;

    protected override string DisplayText => "Software License Created";

    protected override string Description => "Starts when a software license is created. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}

internal sealed class SoftwareLicenseUpdatedEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseUpdated;

    protected override string DisplayText => "Software License Updated";

    protected override string Description => "Starts when a software license is changed. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}

internal sealed class SoftwareLicenseDeletedEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseDeleted;

    protected override string DisplayText => "Software License Deleted";

    protected override string Description => "Starts when a software license is deleted. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}

internal sealed class SoftwareLicenseExpiringEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseExpiring;

    protected override string DisplayText => "Software License Expiring";

    protected override string Description => "Starts when a software license expires soon, with each step of its follow-up (30 days before by default). Needs the Follow-ups feature. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}

internal sealed class AssetWarrantyExpiringEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.AssetWarrantyExpiring;

    protected override string DisplayText => "Asset Warranty Expiring";

    protected override string Description => "Starts when an asset's warranty ends soon, with each step of its follow-up (30 days before by default). Needs the Follow-ups feature. Input: AssetId, Number, Name and EndDate.";
}

/// <summary>
/// Describes <see cref="AssignSoftwareLicenseTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class AssignSoftwareLicenseTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AssignSoftwareLicenseTask);

    protected override string DisplayText => "Assign Software License";

    protected override string Description => "Installs a software license on an asset, or removes it, within the license's seats.";

    protected override string Category => "Assets";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound", "Refused"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("LicenseId", WorkflowActivitySchemaBuilders.String("The license's id. A plain string that supports Liquid."));
        yield return ("AssetId", WorkflowActivitySchemaBuilders.String("The asset's id. A plain string that supports Liquid."));
        yield return ("Remove", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the license is removed from the asset instead."));
    }
}
