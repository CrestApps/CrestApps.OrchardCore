using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Sets a product's price options (its Product Price part): one-time and recurring prices with their interval, trial
/// days, setup fee, billing cycles, custom amount, quantity, default and active flags and offer dates, with the price
/// editor's rules (<see cref="ProductPriceEditor"/>: <see cref="ProductPriceEditor.Normalize"/>,
/// <see cref="ProductPriceEditor.Validate"/> and <see cref="ProductPriceEditor.SettleDefault"/>). A price named by its id
/// keeps it, because agreements and payment gateway prices name it. Offer dates are taken in the site's time zone, as the
/// editor does. Stricter than the editor: a currency must be one of the store's, every amount must fit its currency's
/// decimal places, and an unknown price id is refused. The list replaces the old one. It needs <c>EditContent</c> on the
/// product, and publishes the change unless asked to save a draft. The subscription billing settings of a plan are the Subscriptions
/// module's.
/// </summary>
internal sealed class SaveProductPlansTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveProductPlans";

    private static readonly string[] _dateFormats = ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "subscriptionBilling": {
              "type": "object",
              "description": "Change only these Subscription part defaults. Omit plans to preserve all price options.",
              "properties": {
                "durationType": { "type": "string", "enum": ["day", "week", "month", "year"] },
                "billingDuration": { "type": "integer", "minimum": 1 },
                "billingCycleLimit": { "type": ["integer", "null"], "minimum": 0 },
                "subscriptionDayDelay": { "type": ["integer", "null"], "minimum": 0 },
                "trialDays": { "type": ["integer", "null"], "minimum": 0 },
                "initialAmount": { "type": ["number", "null"], "minimum": 0 },
                "initialAmountDescription": { "type": ["string", "null"] }
              },
              "additionalProperties": false
            },
            "plans": {
              "type": "array",
              "description": "The product's price options, replacing the old ones; a price left out is removed. To stop offering a price that buyers already subscribed to, keep it with isActive false instead. Give a price's priceId (from getProduct) to change it.",
              "items": {
                "type": "object",
                "properties": {
                  "priceId": { "type": "string", "description": "The id of a price the product has, to change it; left out for a new price." },
                  "name": { "type": "string", "description": "The name the buyer sees, such as Monthly or Lifetime." },
                  "currency": { "type": ["string", "null"], "description": "The three-letter code of one of the store's currencies; null for the product's currency." },
                  "amount": { "type": "number", "description": "The amount charged, zero or more." },
                  "kind": { "type": "string", "enum": ["oneTime", "recurring"], "description": "oneTime is charged once; recurring is charged every billingDuration intervals. Default oneTime." },
                  "billingDuration": { "type": ["integer", "null"], "description": "Recurring: how many intervals make one billing cycle, 1 or more, such as 1 for every month." },
                  "interval": { "type": ["string", "null"], "enum": ["day", "week", "month", "year", null], "description": "Recurring: the billing interval." },
                  "billingCycleLimit": { "type": ["integer", "null"], "description": "Recurring: how many cycles are billed before it ends; null for no end." },
                  "startDayDelay": { "type": ["integer", "null"], "description": "Recurring: how many days pass before billing starts." },
                  "trialDays": { "type": ["integer", "null"], "description": "Recurring: how many free days the buyer gets first, zero or more." },
                  "setupFee": { "type": ["number", "null"], "description": "A one-time amount charged with the first cycle." },
                  "setupFeeDescription": { "type": ["string", "null"], "description": "What the setup fee is called." },
                  "allowCustomAmount": { "type": "boolean", "description": "true when the buyer names the amount, such as a donation." },
                  "minimumAmount": { "type": ["number", "null"], "description": "With allowCustomAmount: the least the buyer may name." },
                  "maximumAmount": { "type": ["number", "null"], "description": "With allowCustomAmount: the most the buyer may name." },
                  "allowQuantity": { "type": "boolean", "description": "true when the buyer may take more than one." },
                  "maximumQuantity": { "type": ["integer", "null"], "description": "With allowQuantity: the most the buyer may take." },
                  "isDefault": { "type": "boolean", "description": "true for the price offered by default; one price at most. With none, the first is the default." },
                  "isActive": { "type": "boolean", "description": "false to stop offering the price while keeping it for those who bought it. Default true." },
                  "effectiveFrom": { "type": ["string", "null"], "description": "When the price starts being offered, as yyyy-MM-ddTHH:mm in the store's time zone; null for now." },
                  "effectiveTo": { "type": ["string", "null"], "description": "When it stops being offered, as yyyy-MM-ddTHH:mm in the store's time zone, after effectiveFrom; null for no end." }
                },
                "required": ["name", "amount"],
                "additionalProperties": false
              }
            },
            "publish": { "type": "boolean", "description": "{{PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets subscriptionBilling defaults or replaces a product's price options (plans): one-time and recurring prices with interval, trial days, setup fee, billing cycles, custom amount, quantity, default and active flags and offer dates in the site's time zone, with the price editor's checks. The list replaces the old one; give a price's id to keep it, because agreements name it, and set isActive false rather than removing a price buyers subscribed to. Publishes the change unless asked to save a draft.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (latest, type, error) = await LoadProductAsync(services, ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        Action<ContentItem> applyBilling = null;

        if (arguments.ContainsKey("subscriptionBilling"))
        {
            if (!ProductChangeService.HasPart(type, "SubscriptionPart") || services.GetService<IProductBillingEditor>() is not { } editor)
            {
                return "Nothing was changed. Subscription billing is unavailable for this product.";
            }

            var (apply, billingError) = editor.Prepare(latest, ReadJson(arguments, "subscriptionBilling") ?? default);

            if (billingError is not null)
            {
                return billingError;
            }

            applyBilling = apply;

            if (!arguments.ContainsKey("plans"))
            {
                var (updated, live, problem) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version => applyBilling(version));

                return updated is null ? problem : Json(new { contentItemId = updated.ContentItemId, subscriptionBillingUpdated = true, published = live });
            }
        }

        if (!ProductChangeService.HasPart(type, nameof(ProductPricePart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Product Price part, so its products have no price options. Add the part to the content type first.";
        }

        if (ReadJson(arguments, "plans") is not { ValueKind: JsonValueKind.Array } list || list.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object))
        {
            return "Nothing was changed: plans must be a list of prices; an empty list removes them.";
        }

        var productCurrency = GetCurrency(GetPart<ProductPart>(latest), type);
        var known = (GetPart<ProductPricePart>(latest)?.Prices ?? []).Select(price => price.PriceId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        var prices = new List<ProductPrice>();

        foreach (var row in list.EnumerateArray())
        {
            var (price, rowError) = await ReadPriceAsync(services, row, known, productCurrency);

            if (rowError is not null)
            {
                return rowError;
            }

            if (prices.Exists(other => other.PriceId == price.PriceId))
            {
                return $"Nothing was changed: the price id '{price.PriceId}' is given twice; each price is listed once.";
            }

            prices.Add(price);
        }

        if (ProductPriceEditor.SettleDefault(prices) is not null)
        {
            return "Nothing was changed: only one price can be the default.";
        }

        var (item, published, saveError) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version =>
        {
            applyBilling?.Invoke(version);
            version.Alter<ProductPricePart>(part => part.Prices = prices);
        });

        if (item is null)
        {
            return saveError;
        }

        var saved = new List<object>();

        foreach (var price in GetPart<ProductPricePart>(item).Prices)
        {
            saved.Add(new
            {
                priceId = price.PriceId,
                name = price.Name,
                currency = price.Currency ?? productCurrency,
                amount = price.Amount,
                kind = price.Kind == PriceKind.Recurring ? "recurring" : "oneTime",
                billingDuration = price.BillingDuration,
                interval = price.Interval is { } interval ? ToCamel(interval.ToString()) : null,
                trialDays = price.TrialDays,
                setupFee = price.SetupFee,
                isDefault = price.IsDefault,
                isActive = price.IsActive,
                effectiveFrom = await LocalTimeAsync(services, price.EffectiveFromUtc),
                effectiveTo = await LocalTimeAsync(services, price.EffectiveToUtc),
            });
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            plans = saved,
            subscriptionBillingUpdated = applyBilling is not null,
            removed = known.Except(prices.Select(price => price.PriceId)).ToArray() is { Length: > 0 } removed ? removed : null,
            published,
            message = published ? "The price options were saved and published." : "The price options were saved in a draft; buyers see them once the product is published.",
        });
    }

    // One price, read and checked as the editor checks it; a known id is kept, a new price gets a new one.
    private static async Task<(ProductPrice Price, string Error)> ReadPriceAsync(IServiceProvider services, JsonElement row, HashSet<string> known, string productCurrency)
    {
        var name = Text(row, "name");
        var label = name ?? "a price";
        var priceId = Text(row, "priceId");

        if (priceId is not null && !known.Contains(priceId))
        {
            return (null, $"Nothing was changed: the product has no price with the id '{priceId}'. Leave priceId out for a new price; getProduct lists the product's prices.");
        }

        if (!TryNumber(row, "amount", out var amount) || amount is null)
        {
            return (null, $"Nothing was changed: {label} needs an amount, such as 9.99.");
        }

        var kind = Text(row, "kind");
        var interval = Text(row, "interval");

        if (kind is not (null or "oneTime" or "recurring"))
        {
            return (null, $"Nothing was changed: the kind of {label} must be oneTime or recurring.");
        }

        if (interval is not (null or "day" or "week" or "month" or "year"))
        {
            return (null, $"Nothing was changed: the interval of {label} must be day, week, month or year.");
        }

        var currency = Text(row, "currency")?.ToUpperInvariant();

        if (currency is not null && await services.GetRequiredService<IProductCurrencyProvider>().FindByCodeAsync(currency) is null)
        {
            return (null, $"Nothing was changed: '{currency}' is not one of the store's currencies.");
        }

        var price = new ProductPrice
        {
            PriceId = priceId ?? IdGenerator.GenerateId(),
            Name = name,
            Currency = currency,
            Amount = amount.Value,
            Kind = kind == "recurring" ? PriceKind.Recurring : PriceKind.OneTime,
            Interval = interval switch
            {
                "day" => BillingInterval.Day,
                "week" => BillingInterval.Week,
                "month" => BillingInterval.Month,
                "year" => BillingInterval.Year,
                _ => null,
            },
            SetupFeeDescription = Text(row, "setupFeeDescription"),
            AllowCustomAmount = Flag(row, "allowCustomAmount") ?? false,
            AllowQuantity = Flag(row, "allowQuantity") ?? false,
            IsDefault = Flag(row, "isDefault") ?? false,
            IsActive = Flag(row, "isActive") ?? true,
        };

        foreach (var field in new[] { "billingDuration", "billingCycleLimit", "startDayDelay", "trialDays", "maximumQuantity" })
        {
            if (!TryNumber(row, field, out var number) || (number is { } whole && whole != decimal.Truncate(whole)))
            {
                return (null, $"Nothing was changed: the {field} of {label} must be a whole number.");
            }

            var value = number is { } count ? (int?)Math.Clamp(count, int.MinValue, int.MaxValue) : null;

            switch (field)
            {
                case "billingDuration":
                    price.BillingDuration = value;
                    break;
                case "billingCycleLimit":
                    price.BillingCycleLimit = value;
                    break;
                case "startDayDelay":
                    price.StartDayDelay = value;
                    break;
                case "trialDays":
                    price.TrialDays = value;
                    break;
                default:
                    price.MaximumQuantity = value;
                    break;
            }
        }

        foreach (var field in new[] { "setupFee", "minimumAmount", "maximumAmount" })
        {
            if (!TryNumber(row, field, out var number))
            {
                return (null, $"Nothing was changed: the {field} of {label} must be a number.");
            }

            switch (field)
            {
                case "setupFee":
                    price.SetupFee = number;
                    break;
                case "minimumAmount":
                    price.MinimumAmount = number;
                    break;
                default:
                    price.MaximumAmount = number;
                    break;
            }
        }

        foreach (var field in new[] { "effectiveFrom", "effectiveTo" })
        {
            var text = Text(row, field);

            if (text is null)
            {
                continue;
            }

            if (!DateTime.TryParseExact(text, _dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            {
                return (null, $"Nothing was changed: '{text}' is not a date and time. Give the {field} of {label} as yyyy-MM-ddTHH:mm in the store's time zone, without an offset.");
            }

            var utc = await services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(local);

            if (field == "effectiveFrom")
            {
                price.EffectiveFromUtc = utc;
            }
            else
            {
                price.EffectiveToUtc = utc;
            }
        }

        ProductPriceEditor.Normalize(price);

        var scaleCurrency = price.Currency ?? productCurrency;

        foreach (var (field, value) in new[] { ("amount", (decimal?)price.Amount), ("setupFee", price.SetupFee), ("minimumAmount", price.MinimumAmount), ("maximumAmount", price.MaximumAmount) })
        {
            if (value >= 0m && CheckAmount($"the {field} of {label}", value, scaleCurrency) is { } amountError)
            {
                return (null, amountError);
            }
        }

        if (ProductPriceEditor.Validate(price) is { Count: > 0 } problems)
        {
            return (null, $"Nothing was changed: {label}: " + string.Join(" ", problems.Select(problem => problem.Kind switch
            {
                ProductPriceErrorKind.NegativeAmount => "Enter an amount of zero or more.",
                ProductPriceErrorKind.MissingBillingDuration => "A recurring price needs a billingDuration of at least one.",
                ProductPriceErrorKind.MissingInterval => "A recurring price needs an interval.",
                ProductPriceErrorKind.MinimumAboveMaximum => "The minimumAmount cannot be more than the maximumAmount.",
                ProductPriceErrorKind.NegativeTrial => "trialDays cannot be below zero.",
                ProductPriceErrorKind.EndsBeforeItStarts => "effectiveTo must come after effectiveFrom.",
                _ => "That price cannot be saved.",
            })));
        }

        return (price, null);
    }

    private static string Text(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) ? ToText(value) : null;

    private static bool? Flag(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    // A number, or null when the field is left out or null; false when it is not a number.
    private static bool TryNumber(JsonElement row, string name, out decimal? number)
    {
        number = null;

        if (!row.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (!TryReadDecimal(value, out var parsed))
        {
            return false;
        }

        number = parsed;

        return true;
    }
}
