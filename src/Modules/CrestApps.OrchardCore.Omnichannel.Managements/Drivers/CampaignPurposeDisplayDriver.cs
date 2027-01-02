using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

/// <summary>
/// Asks what the calls and texts of a campaign are for, which decides the rules they have to follow.
/// </summary>
internal sealed class CampaignPurposeDisplayDriver : DisplayDriver<OmnichannelCampaign>
{
    private readonly OutboundPurposeClaims _claims;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CampaignPurposeDisplayDriver"/> class.
    /// </summary>
    /// <param name="claims">What a person may say calls and texts are for.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CampaignPurposeDisplayDriver(
        OutboundPurposeClaims claims,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<CampaignPurposeDisplayDriver> stringLocalizer)
    {
        _claims = claims;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(OmnichannelCampaign campaign, BuildEditorContext context)
        => Initialize<OutboundPurposeViewModel>("OutboundPurpose_Edit", async model =>
            await _claims.PopulateAsync(model, _httpContextAccessor.HttpContext?.User, campaign.ContactPurpose))
            .Location(l => l.Zone("Content", "2").Card(CommonLocalizationSources.General, "1"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(OmnichannelCampaign campaign, UpdateEditorContext context)
    {
        var model = new OutboundPurposeViewModel();

        // A page or a tool that doesn't know the field leaves the purpose as it is.
        if (await context.Updater.TryUpdateModelAsync(model, Prefix, field => field.ContactPurpose) && model.ContactPurpose is not null)
        {
            var claim = await _claims.ClaimAsync(
                _httpContextAccessor.HttpContext?.User,
                model.ContactPurpose,
                new OutboundPurposeClaim(campaign.ContactPurpose, campaign.ContactPurposeSetBy, campaign.ContactPurposeSetUtc));

            if (claim is null)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ContactPurpose), S["You can't choose this purpose. Only people who can manage the outbound rules can choose something else than marketing."]);
            }
            else
            {
                campaign.ContactPurpose = claim.Purpose;
                campaign.ContactPurposeSetBy = claim.SetBy;
                campaign.ContactPurposeSetUtc = claim.SetUtc;
            }
        }

        return Edit(campaign, context);
    }
}
