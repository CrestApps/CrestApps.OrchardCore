using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Fundraising.Models;
using CrestApps.OrchardCore.Fundraising.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Fundraising.AI;

/// <summary>
/// Sets a fundraising campaign's settings, as its Fundraising campaign card does: the goal, when it stops taking donations
/// (in the site's time zone), the suggested amounts, the least a donor can give and whether donations get a tax receipt,
/// with the card's rules (<see cref="FundraisingCampaignRules"/>). Stricter than the card: more than
/// <see cref="FundraisingCampaignRules.MaxSuggestedAmounts"/> suggested amounts are refused, not cut. A field left out keeps
/// its value. A campaign is a product, so it needs <c>EditContent</c> on it and saves through
/// <see cref="ProductChangeService"/>: published unless a draft is asked for.
/// </summary>
internal sealed class SaveFundraisingCampaignSettingsTool : FundraisingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveFundraisingCampaignSettings";

    private static readonly string[] _dateFormats = ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];

    private static readonly string[] _fields = ["goal", "endsAt", "suggestedAmounts", "minimumAmount", "taxDeductible"];

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "campaignId": { "type": "string", "description": "The campaign's content item id: a product with the Fundraising campaign part." },
            "goal": { "type": "number", "description": "What the campaign raises toward, in the product's currency; 0 for no goal." },
            "endsAt": { "type": ["string", "null"], "description": "When it stops taking donations, as yyyy-MM-ddTHH:mm in the store's time zone; null for no end." },
            "suggestedAmounts": { "type": "array", "items": { "type": "number" }, "description": "The amounts offered as buttons, each more than 0, at most 6; they are shown smallest first. An empty list offers none." },
            "minimumAmount": { "type": "number", "description": "The least a donor can give, in the product's currency; 0 for the default of 1." },
            "taxDeductible": { "type": "boolean", "description": "Whether donations get a tax receipt." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["campaignId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a fundraising campaign's goal, end date (store's time zone), suggested amounts, least gift and whether donations get a tax receipt, with its editor's checks. Fields left out keep their values. Publishes the change unless asked to save a draft.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var changes = ProductChangeService.From(services);
        var (latest, type, error) = await changes.LoadAsync(ReadString(arguments, "campaignId"));

        if (latest is null)
        {
            return error;
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!ProductChangeService.HasPart(type, nameof(FundraisingCampaignPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Fundraising campaign part, so '{latest.DisplayText}' is not a campaign. Add the part to the content type first.";
        }

        if (!_fields.Any(arguments.ContainsKey))
        {
            return "Nothing was changed: give goal, endsAt, suggestedAmounts, minimumAmount or taxDeductible.";
        }

        var stored = latest.TryGet<FundraisingCampaignPart>(out var part) ? part : new FundraisingCampaignPart();
        var goal = stored.Goal;
        var minimum = stored.MinimumAmount;
        var amounts = stored.SuggestedAmounts ?? [];
        var endsUtc = stored.EndsUtc;

        if (arguments.ContainsKey("goal"))
        {
            if (!TryReadDecimal(arguments, "goal", out var value) || value is null || !FundraisingCampaignRules.IsValidGoal(value.Value))
            {
                return "Nothing was changed: goal must be a number of zero (no goal) or more, such as 10000.";
            }

            goal = value.Value;
        }

        if (arguments.ContainsKey("minimumAmount"))
        {
            if (!TryReadDecimal(arguments, "minimumAmount", out var value) || value is null || !FundraisingCampaignRules.IsValidMinimumAmount(value.Value))
            {
                return "Nothing was changed: minimumAmount must be a number of zero or more, such as 5.";
            }

            minimum = FundraisingCampaignRules.NormalizeMinimumAmount(value.Value);
        }

        if (arguments.ContainsKey("suggestedAmounts"))
        {
            if (ReadJson(arguments, "suggestedAmounts") is not { ValueKind: JsonValueKind.Array } list)
            {
                return "Nothing was changed: suggestedAmounts must be a list of numbers, such as [25, 50, 100].";
            }

            var values = new List<decimal>();

            foreach (var entry in list.EnumerateArray())
            {
                if (!TryNumber(entry, out var amount) || !FundraisingCampaignRules.IsValidSuggestedAmount(amount))
                {
                    return "Nothing was changed: every suggested amount must be a number more than zero, such as 25.";
                }

                values.Add(amount);
            }

            if (values.Distinct().Count() > FundraisingCampaignRules.MaxSuggestedAmounts)
            {
                return $"Nothing was changed: a campaign offers at most {FundraisingCampaignRules.MaxSuggestedAmounts} suggested amounts.";
            }

            amounts = FundraisingCampaignRules.NormalizeSuggestedAmounts(values);
        }

        if (arguments.ContainsKey("endsAt"))
        {
            var text = ReadString(arguments, "endsAt");

            if (text is null)
            {
                endsUtc = null;
            }
            else if (!DateTime.TryParseExact(text, _dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            {
                return $"Nothing was changed: '{text}' is not a date and time. Give endsAt as yyyy-MM-ddTHH:mm in the store's time zone, without an offset.";
            }
            else
            {
                endsUtc = await services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(local);
            }
        }

        var taxDeductible = ReadBool(arguments, "taxDeductible") ?? stored.TaxDeductible;

        var (item, published, saveError) = await changes.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<FundraisingCampaignPart>(campaign =>
            {
                campaign.Goal = goal;
                campaign.MinimumAmount = minimum;
                campaign.SuggestedAmounts = amounts;
                campaign.EndsUtc = endsUtc;
                campaign.TaxDeductible = taxDeductible;
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = item.TryGet<FundraisingCampaignPart>(out var campaignPart) ? campaignPart : new FundraisingCampaignPart();

        return Json(new
        {
            campaignId = item.ContentItemId,
            title = item.DisplayText,
            goal = saved.Goal == 0m ? (decimal?)null : saved.Goal,
            endsAt = await LocalTimeAsync(services, saved.EndsUtc),
            suggestedAmounts = saved.SuggestedAmounts,
            minimumAmount = saved.MinimumAmount,
            taxDeductible = saved.TaxDeductible,
            published,
            message = published ? "The campaign's settings were saved and published." : "The campaign's settings were saved in a draft; donors see them once the campaign is published.",
        });
    }

    private static bool TryNumber(JsonElement element, out decimal number)
    {
        number = 0m;

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDecimal(out number),
            JsonValueKind.String => decimal.TryParse(element.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out number),
            _ => false,
        };
    }
}
