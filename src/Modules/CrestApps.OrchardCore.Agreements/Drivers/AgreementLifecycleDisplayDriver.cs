using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The Lifecycle card of the agreement editor: the moves its state allows, the renewal policy, the fixed-price milestones,
/// and the agreement's versions and amendments.
/// </summary>
internal sealed class AgreementLifecycleDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _lifecycleSource = LocalizationSource.Create<AgreementLifecycleDisplayDriver>("Lifecycle");

    private readonly IAgreementAmendmentService _amendments;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IServiceProvider _services;
    private readonly IAgreementManager _agreements;
    private readonly IClock _clock;
    private readonly AgreementBillingOptions _billing;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// The record kind of project tasks, whose milestones an agreement milestone can wait for.
    /// </summary>
    internal const string ProjectTaskKind = "ProjectTask";

    public AgreementLifecycleDisplayDriver(
        IAgreementAmendmentService amendments,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IServiceProvider services,
        IAgreementManager agreements,
        IClock clock,
        IOptions<AgreementBillingOptions> billing,
        IStringLocalizer<AgreementLifecycleDisplayDriver> stringLocalizer)
    {
        _services = services;
        _agreements = agreements;
        _clock = clock;
        _billing = billing.Value;
        _amendments = amendments;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <summary>
    /// The name the card's fields are posted under, apart from the other cards'.
    /// </summary>
    internal const string FieldPrefix = "AgreementLifecycle";

    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => BuildEditor(agreement, context, []);

    /// <inheritdoc/>
    protected override void BuildPrefix(Agreement model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? FieldPrefix : $"{htmlFieldPrefix}.{FieldPrefix}";

    // A removed milestone, or a new one left without a name, is dropped. So is a new one of someone who may not see
    // money: the page offers them none, since its amount can't be given.
    private static bool Keeps(MilestoneRowViewModel row, bool showMoney)
        => !row.Remove && !(row.IsNew && (!showMoney || string.IsNullOrWhiteSpace(row.Name)));

    private ShapeResult BuildEditor(Agreement agreement, BuildEditorContext context, IReadOnlyList<string> postedKeys)
        => Initialize<AgreementLifecycleViewModel>("AgreementLifecycle_Edit", async model =>
        {
            var user = _httpContextAccessor.HttpContext?.User;

            model.AgreementId = context.IsNew ? null : agreement.ItemId;
            model.Status = agreement.Status;
            model.VersionNumber = agreement.VersionNumber;
            model.ShowMoney = await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor);
            model.ShowMilestones = _billing.Milestones && model.ShowMoney || agreement.Milestones is { Count: > 0 };
            model.Currency = agreement.Currency;
            model.ParentAgreementId = agreement.ParentAgreementId;
            model.RenewedById = agreement.RenewedById;
            model.AutoRenew = agreement.RenewalPolicy?.AutoRenew ?? false;
            model.UpliftPercent = agreement.RenewalPolicy?.UpliftPercent ?? 0;
            model.RenewalTermMonths = agreement.RenewalPolicy?.TermMonths;
            model.Actions = context.IsNew ? [] : [.. Enum.GetValues<AgreementAction>().Where(action => AgreementStates.CanApply(agreement.Status, action))];

            if (model.Actions.Contains(AgreementAction.Cancel) && !string.IsNullOrEmpty(agreement.RenewedById)
                && await _agreements.FindByIdAsync(agreement.RenewedById) is { } renewal && AgreementStates.IsCanceledWithItsParent(renewal, _clock.UtcNow))
            {
                model.RenewalCanceledToo = renewal.Number;
            }

            if (model.Actions.Contains(AgreementAction.Cancel) && !string.IsNullOrEmpty(agreement.ParentAgreementId) && AgreementStates.IsCanceledWithItsParent(agreement, _clock.UtcNow)
                && await _agreements.FindByIdAsync(agreement.ParentAgreementId) is { RenewalPolicy.AutoRenew: true } renewed && string.Equals(renewed.RenewedById, agreement.ItemId, StringComparison.Ordinal))
            {
                model.NoLongerRenews = renewed.Number;
            }

            model.CanRenew = !context.IsNew && agreement.EndDate is not null && AgreementStates.Moves.CanMove(agreement.Status, AgreementStatus.Renewed)
                && user is not null && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.RenewAgreements);
            model.Milestones = [.. (agreement.Milestones ?? []).Select(milestone => new MilestoneRowViewModel
            {
                Id = milestone.Id,
                Name = milestone.Name,
                Amount = model.ShowMoney ? milestone.Amount : 0,
                DueDate = milestone.DueDate,
                DueOn = milestone.DueOn,
                Status = milestone.Status,
            })];
            model.MilestoneKeys = postedKeys;
            model.Amendments = context.IsNew ? [] : await _amendments.ListAsync(agreement.ItemId);

            var changes = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

            foreach (var amendment in model.Amendments)
            {
                changes[amendment.ItemId] = await _amendments.DescribeAsync(amendment, model.ShowMoney);
            }

            model.AmendmentChanges = changes;

            // A change of an agreement in force is an amendment (AgreementChanges); a draft's terms are still being written.
            model.CanAmend = !context.IsNew && CanAmend(agreement);
            model.Today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);
            model.CanPickProjectMilestones = _services.GetService<IRecordDirectory>()?.GetSource(ProjectTaskKind) is not null;
        }).Location(l => l.Zone("Content", "5").Card(_lifecycleSource, "50"));

    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        var model = new AgreementLifecycleViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        agreement.RenewalPolicy = new AgreementRenewalPolicy
        {
            AutoRenew = model.AutoRenew,
            UpliftPercent = model.UpliftPercent,
            TermMonths = model.RenewalTermMonths,
        };

        var showMoney = await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor);
        var rows = model.Milestones ?? [];
        var keys = AgreementRepeaterRows.KeysOfKept(rows, await AgreementRepeaterRows.ReadPostedKeysAsync(context.Updater, $"{Prefix}.{nameof(model.Milestones)}"), row => Keeps(row, showMoney));
        var existing = (agreement.Milestones ?? []).Where(milestone => !string.IsNullOrEmpty(milestone.Id)).ToDictionary(milestone => milestone.Id, StringComparer.Ordinal);
        agreement.Milestones = [.. rows
            .Where(row => Keeps(row, showMoney))
            .Select(row =>
            {
                var milestone = !string.IsNullOrEmpty(row.Id) && existing.TryGetValue(row.Id, out var found) ? found : new AgreementMilestone { Id = Guid.NewGuid().ToString("n")[..12] };

                // A billable or billed milestone keeps its amount: it is already on its way to an invoice.
                if (milestone.Status == MilestoneStatus.Pending)
                {
                    milestone.Name = row.Name?.Trim();
                    milestone.Amount = showMoney ? row.Amount : milestone.Amount;
                    milestone.DueDate = row.DueDate;
                    milestone.DueOn = string.IsNullOrWhiteSpace(row.DueOn) ? null : row.DueOn.Trim();
                }

                return milestone;
            })];

        if (!context.IsNew && CanAmend(agreement))
        {
            StateChange(agreement, model, context);
        }

        return BuildEditor(agreement, context, keys);
    }

    private static bool CanAmend(Agreement agreement)
        => agreement.Status is AgreementStatus.Active or AgreementStatus.Paused or AgreementStatus.Expired;

    // Why the agreement changes and from when, for the amendment the save leaves.
    private void StateChange(Agreement agreement, AgreementLifecycleViewModel model, UpdateEditorContext context)
    {
        var reason = model.AmendmentReason?.Trim();

        if (model.AmendmentDate > AgreementPeriods.DayOf(agreement, _clock.UtcNow))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.AmendmentDate), S["A change takes effect today or earlier. Make one that takes effect later on that day."]);
        }
        else if (string.IsNullOrEmpty(reason))
        {
            if (model.AmendmentDate is not null)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.AmendmentReason), S["Say why the agreement changes from that day."]);
            }
        }
        else
        {
            _services.GetRequiredService<AgreementChanges>().State(reason, model.AmendmentDate);
        }
    }
}
