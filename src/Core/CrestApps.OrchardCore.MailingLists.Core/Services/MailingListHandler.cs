using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.MailingLists.Core.Sync;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.AspNetCore.Http;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Stamps and checks mailing lists, for the editor and recipes alike.
/// </summary>
public sealed partial class MailingListHandler : AuditedCatalogEntryHandlerBase<MailingList>
{
    /// <summary>
    /// The shortest time a confirmation link may work.
    /// </summary>
    public static readonly TimeSpan MinLinkLifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// The longest time a confirmation link may work.
    /// </summary>
    public static readonly TimeSpan MaxLinkLifetime = TimeSpan.FromDays(30);

    private readonly MailingListStore _store;
    private readonly IEnumerable<IMailingListSettingsValidator> _settingsValidators;
    private readonly ResumableSteps _steps;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListHandler"/> class.
    /// </summary>
    /// <param name="store">The list store, to keep names unique.</param>
    /// <param name="settingsValidators">The checks of the settings other modules keep on a list.</param>
    /// <param name="httpContextAccessor">The accessor that gives the user making the change.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MailingListHandler(
        MailingListStore store,
        IEnumerable<IMailingListSettingsValidator> settingsValidators,
        ResumableSteps steps,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<MailingListHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _store = store;
        _settingsValidators = settingsValidators;
        _steps = steps;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task CreatingAsync(CreatingContext<MailingList> context, CancellationToken cancellationToken = default)
    {
        await base.CreatingAsync(context, cancellationToken);

        context.Model.Put(new MailingListProviderMarker { ProviderName = context.Model.GetProviderName() });
        MailingListConsentTextMarker.Apply(context.Model);
    }

    /// <inheritdoc/>
    public override async Task UpdatingAsync(UpdatingContext<MailingList> context, CancellationToken cancellationToken = default)
    {
        // Read before the new values are applied: a recipe that sends the list's properties replaces the marker.
        var consentTextBefore = MailingListConsentTextMarker.Before(context.Model);

        await base.UpdatingAsync(context, cancellationToken);

        var list = context.Model;
        var provider = list.GetProviderName();

        // A list that moved to another provider, from the editor or a recipe, sends its members there in the background,
        // and the new provider's first reconciliation starts afresh.
        if (list.TryGet<MailingListProviderMarker>(out var marker)
            && marker is not null
            && !string.Equals(marker.ProviderName, provider, StringComparison.Ordinal)
            && !list.IsLocal())
        {
            await _steps.RequestAsync(MailingListProviderResyncStep.StepName, new Dictionary<string, string> { [list.ItemId] = provider });
            list.Put(new MailingListReconciliationState());
        }

        list.Put(new MailingListProviderMarker { ProviderName = provider });

        // A new wording is a new version, so the evidence of each member says which one they agreed to.
        MailingListConsentTextMarker.Apply(list, consentTextBefore);
    }

    public override async Task ValidatingAsync(ValidatingContext<MailingList> context, CancellationToken cancellationToken = default)
    {
        var list = context.Model;

        list.Name = list.Name?.Trim();
        list.DisplayText = list.DisplayText?.Trim();

        if (string.IsNullOrWhiteSpace(list.Name))
        {
            context.Result.Fail(new ValidationResult(S["The technical name is required."], [nameof(MailingList.Name)]));
        }
        else if (!TechnicalName().IsMatch(list.Name))
        {
            context.Result.Fail(new ValidationResult(S["The technical name may hold letters, digits, dashes and underscores only, and starts with a letter."], [nameof(MailingList.Name)]));
        }
        else if (await _store.FindByNameAsync(list.Name, cancellationToken) is { } other && other.ItemId != list.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["Another mailing list has this technical name."], [nameof(MailingList.Name)]));
        }

        if (string.IsNullOrWhiteSpace(list.DisplayText))
        {
            context.Result.Fail(new ValidationResult(S["The name people see is required."], [nameof(MailingList.DisplayText)]));
        }

        if (!Enum.IsDefined(list.Confirmation))
        {
            context.Result.Fail(new ValidationResult(S["Choose how a sign-up is confirmed."], [nameof(MailingList.Confirmation)]));
        }

        if (list.ConfirmationLinkLifetime < MinLinkLifetime || list.ConfirmationLinkLifetime > MaxLinkLifetime)
        {
            context.Result.Fail(new ValidationResult(S["A confirmation link works between one hour and 30 days."], [nameof(MailingList.ConfirmationLinkLifetime)]));
        }

        if (string.IsNullOrWhiteSpace(list.ProviderName))
        {
            list.ProviderName = MailingListsConstants.LocalProviderName;
        }

        foreach (var validator in _settingsValidators)
        {
            foreach (var error in await validator.ValidateAsync(list, cancellationToken) ?? [])
            {
                context.Result.Fail(error);
            }
        }
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,127}$")]
    private static partial Regex TechnicalName();
}
