using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The end of the Lifecycle card of an agreement in force: why it changes and from when, for the amendment the save
/// leaves. The rules are the agreement's own (<see cref="AgreementChanges.ValidateStated"/>).
/// </summary>
internal sealed class AgreementAmendmentDisplayDriver : DisplayDriver<Agreement>
{
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    // What keeps the changes of an agreement is built from its manager, so it is resolved when needed.
    public AgreementAmendmentDisplayDriver(IServiceProvider services, IClock clock)
    {
        _services = services;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => context.IsNew || !CanAmend(agreement)
            ? null
            : Initialize<AgreementAmendmentViewModel>("AgreementAmendment_Edit", model => model.Today = AgreementPeriods.DayOf(agreement, _clock.UtcNow))
                .Location(l => l.Zone("Content", "5.5").Card(AgreementLifecycleDisplayDriver.LifecycleSource, "50"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        if (!context.IsNew && CanAmend(agreement))
        {
            var model = new AgreementAmendmentViewModel();
            await context.Updater.TryUpdateModelAsync(model, Prefix);

            // Saying neither leaves it to what the save changes.
            if (!string.IsNullOrWhiteSpace(model.Reason) || model.EffectiveDate is not null)
            {
                _services.GetRequiredService<AgreementChanges>().State(model.Reason?.Trim(), model.EffectiveDate);
            }
        }

        return Edit(agreement, context);
    }

    // A change of an agreement in force is an amendment; a draft's terms are still being written.
    private static bool CanAmend(Agreement agreement)
        => agreement.Status is AgreementStatus.Active or AgreementStatus.Paused or AgreementStatus.Expired;
}
