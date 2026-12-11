using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Marketing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Marketing.AI;

/// <summary>
/// Emails one test of a campaign, rendered for a sample customer of its segment, through the test the campaign's page sends
/// (<see cref="CampaignService.SendTestAsync"/>). The address is checked against the consent service first, so a test never
/// goes to an address that opted out.
/// </summary>
internal sealed class SendMarketingCampaignTestTool : MarketingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "sendMarketingCampaignTest";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "campaignId": {
          "type": "string",
          "description": "The campaign's id, from listRecords with kind marketingCampaign."
        },
        "to": {
          "type": "string",
          "description": "The one email address the test goes to, as the user typed it."
        }
      },
      "required": ["campaignId", "to"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sends one test email of a campaign, rendered with a sample recipient from its audience (a customer of its segment or a member of its mailing list), to the address given. Use it to check the content before sending the campaign. An address that opted out of email is refused.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "campaignId") is not { } campaignId)
        {
            return "Nothing was sent: give the campaign's id. Use listRecords with kind marketingCampaign to find it.";
        }

        var to = ReadString(arguments, "to");

        if (to is null || to.Contains(',', StringComparison.Ordinal) || to.Contains(';', StringComparison.Ordinal) || to.IndexOf('@', StringComparison.Ordinal) <= 0)
        {
            return "Nothing was sent: give one email address for the test.";
        }

        if (await services.GetRequiredService<ICampaignStore>().FindByIdAsync(campaignId, cancellationToken) is not { } campaign)
        {
            return $"Nothing was sent: no campaign has the id '{campaignId}'. Use listRecords with kind marketingCampaign to find it.";
        }

        if (services.GetService<IConsentService>() is not { } consentService)
        {
            return "Nothing was sent: the site can't check email consent right now, so a test can't be sent from a chat. Send it from the campaign's page.";
        }

        if ((await consentService.GetAsync(ConsentChannels.Email, to, cancellationToken: cancellationToken))?.HasOptedOut == true)
        {
            return $"Nothing was sent: {to} has opted out of email. Use another address for the test.";
        }

        // The campaign's page sends its test the same way: from the campaign's e-mail address, through the Email
        // Messaging Channel, with an unsubscribe link for the test address.
        var test = await services.GetRequiredService<CampaignService>().SendTestAsync(campaign, to, cancellationToken);

        if (test.Status == CampaignTestStatus.Failed)
        {
            return $"Nothing was sent: {test.Error} Finish the campaign on its page, then try again.";
        }

        return Json(new
        {
            campaignId = campaign.ItemId,
            name = campaign.Name,
            to,
            queued = test.Status == CampaignTestStatus.Queued,
            message = test.Status == CampaignTestStatus.Queued
                ? $"A test of '{campaign.Name}' to {to} is queued. It goes out when the campaign's e-mail address has room within its sending limits."
                : $"A test of '{campaign.Name}' was sent to {to}, with the subject marked [Test].",
        });
    }
}
