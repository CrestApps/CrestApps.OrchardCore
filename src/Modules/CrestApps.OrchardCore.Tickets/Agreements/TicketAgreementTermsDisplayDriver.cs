using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// The ticket terms of an agreement on its editor: whether it covers tickets, on which desks and ticket types, and the
/// service level of those tickets. The rules are the terms validator's, which the agreement's own rules call. Once the
/// agreements' coverage rules are in effect (the step that wrote them from these terms is verified, decision D-19),
/// which tickets an agreement covers is set on its Coverage card, and this card keeps only the service level.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
internal sealed class TicketAgreementTermsDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _ticketsSource = LocalizationSource.Create<TicketAgreementTermsDisplayDriver>("Tickets");

    private readonly ICatalog<TicketDesk> _desks;
    private readonly IServiceLevelPolicyManager _policies;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IAgreementShapeState _shapeState;

    internal readonly IStringLocalizer S;

    public TicketAgreementTermsDisplayDriver(
        ICatalog<TicketDesk> desks,
        IServiceLevelPolicyManager policies,
        IContentDefinitionManager contentDefinitionManager,
        IAgreementShapeState shapeState,
        IStringLocalizer<TicketAgreementTermsDisplayDriver> stringLocalizer)
    {
        _desks = desks;
        _policies = policies;
        _contentDefinitionManager = contentDefinitionManager;
        _shapeState = shapeState;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => Initialize<TicketAgreementTermsViewModel>("TicketAgreementTerms_Edit", async model =>
        {
            var terms = agreement.TryGet<TicketAgreementTerms>(out var kept) ? kept : null;

            model.CoverageByRules = await _shapeState.CoverageVerifiedAsync();
            model.CoversTickets = terms is not null;
            model.DeskIds = [.. terms?.DeskIds ?? []];
            model.TicketTypes = [.. terms?.TicketTypes ?? []];
            model.ServiceLevelPolicyId = terms?.ServiceLevelPolicyId;
            model.Desks = [.. (await _desks.GetAllAsync())
                .OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(desk => new SelectListItem(desk.Name, desk.ItemId, model.DeskIds.Contains(desk.ItemId)))];
            model.Types = [.. (await _contentDefinitionManager.ListTypeDefinitionsAsync())
                .Where(type => type.Parts.Any(part => part.PartDefinition.Name == TicketsConstants.PartName))
                .Select(type => new SelectListItem(type.DisplayName, type.Name, model.TicketTypes.Contains(type.Name, StringComparer.OrdinalIgnoreCase)))];
            model.Policies = [.. (await _policies.ListByScopeAsync(TicketsConstants.ServiceLevelScope))
                .Select(policy => new SelectListItem(policy.Name, policy.ItemId, policy.ItemId == model.ServiceLevelPolicyId))];
        }).Location(l => l.Zone("Content", "3").Card(_ticketsSource, "35"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        var model = new TicketAgreementTermsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var serviceLevelPolicyId = string.IsNullOrWhiteSpace(model.ServiceLevelPolicyId) ? null : model.ServiceLevelPolicyId;

        // With coverage rules in effect only the service level is edited here; the desks and types kept from before stay.
        if (await _shapeState.CoverageVerifiedAsync())
        {
            if (agreement.TryGet<TicketAgreementTerms>(out var kept))
            {
                kept.ServiceLevelPolicyId = serviceLevelPolicyId;
                agreement.Put(kept);
            }
            else if (serviceLevelPolicyId is not null)
            {
                agreement.Put(new TicketAgreementTerms { ServiceLevelPolicyId = serviceLevelPolicyId });
            }

            return Edit(agreement, context);
        }

        if (model.CoversTickets)
        {
            agreement.Put(new TicketAgreementTerms
            {
                DeskIds = [.. (model.DeskIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)],
                TicketTypes = [.. (model.TicketTypes ?? []).Where(type => !string.IsNullOrEmpty(type)).Distinct(StringComparer.OrdinalIgnoreCase)],
                ServiceLevelPolicyId = serviceLevelPolicyId,
            });
        }
        else if (agreement.Properties?.ContainsKey(nameof(TicketAgreementTerms)) == true)
        {
            agreement.Properties.Remove(nameof(TicketAgreementTerms));
        }

        return Edit(agreement, context);
    }
}
