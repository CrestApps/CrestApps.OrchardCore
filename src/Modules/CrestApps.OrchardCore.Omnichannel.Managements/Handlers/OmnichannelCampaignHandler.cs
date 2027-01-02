using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Handlers;

internal sealed class OmnichannelCampaignHandler : AuditedCatalogEntryHandlerBase<OmnichannelCampaign>
{
    private readonly OutboundPurposeClaims _purposeClaims;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelCampaignHandler"/> class.
    /// </summary>
    /// <param name="purposeClaims">What a person may say calls and texts are for.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OmnichannelCampaignHandler(
        OutboundPurposeClaims purposeClaims,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<OmnichannelCampaignHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _purposeClaims = purposeClaims;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<OmnichannelCampaign> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(context.Model.DisplayText))
        {
            context.Result.Fail(new ValidationResult(S["Name is required."], [nameof(OmnichannelCampaign.DisplayText)]));
        }

        if (!OutboundPurposeClaims.IsChoosable(context.Model.ContactPurpose))
        {
            context.Result.Fail(new ValidationResult(S["'{0}' isn't a purpose a campaign can have.", context.Model.ContactPurpose], [nameof(OmnichannelCampaign.ContactPurpose)]));
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override void Populate(OmnichannelCampaign campaign, JsonNode data)
    {
        base.Populate(campaign, data);

        if (data is null)
        {
            return;
        }

        var displayText = data[nameof(OmnichannelCampaign.DisplayText)]?.GetValue<string>()?.Trim();

        if (!string.IsNullOrEmpty(displayText))
        {
            campaign.DisplayText = displayText;
        }

        CompletePurpose(campaign);

        var properties = data[nameof(OmnichannelCampaign.Properties)]?.AsObject();

        if (properties != null)
        {
            campaign.Properties ??= new Dictionary<string, object>();

            foreach (var (key, value) in properties)
            {
                campaign.Properties[key] = value;
            }
        }
    }

    // A recipe that says what the campaign is for without saying who decided it makes the person who runs it the one.
    private void CompletePurpose(OmnichannelCampaign campaign)
    {
        if (!OutboundPurposeClaims.IsChoosable(campaign.ContactPurpose))
        {
            return;
        }

        var claim = _purposeClaims.Complete(
            _httpContextAccessor.HttpContext?.User,
            new OutboundPurposeClaim(campaign.ContactPurpose, campaign.ContactPurposeSetBy, campaign.ContactPurposeSetUtc));

        campaign.ContactPurpose = claim.Purpose;
        campaign.ContactPurposeSetBy = claim.SetBy;
        campaign.ContactPurposeSetUtc = claim.SetUtc;
    }
}
