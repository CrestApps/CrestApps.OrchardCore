using System.Text.Json;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

internal sealed class SubscriptionBillingEditor(IStringLocalizer<SubscriptionPartDisplayDriver> localizer) : IProductBillingEditor
{
    public (Action<ContentItem> Apply, string Error) Prepare(ContentItem product, JsonElement changes)
    {
        if (changes.ValueKind != JsonValueKind.Object || !changes.EnumerateObject().Any())
        {
            return (null, "Give at least one subscription billing field.");
        }

        var current = product.TryGet<SubscriptionPart>(out var existing) ? existing : new SubscriptionPart();
        var model = new SubscriptionPartViewModel
        {
            InitialAmount = current.InitialAmount,
            InitialAmountDescription = current.InitialAmountDescription,
            BillingDuration = Math.Max(1, current.BillingDuration),
            DurationType = current.DurationType,
            BillingCycleLimit = current.BillingCycleLimit,
            SubscriptionDayDelay = current.SubscriptionDayDelay,
            TrialDays = current.TrialDays,
        };

        foreach (var field in changes.EnumerateObject())
        {
            var value = field.Value;
            var clear = value.ValueKind == JsonValueKind.Null;

            switch (field.Name)
            {
                case "initialAmount" when clear || value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out _):
                    model.InitialAmount = clear ? null : value.GetDecimal();
                    break;
                case "initialAmountDescription" when clear || value.ValueKind == JsonValueKind.String:
                    model.InitialAmountDescription = value.GetString();
                    break;
                case "durationType" when value.ValueKind == JsonValueKind.String &&
                    Enum.GetNames<DurationType>().Contains(value.GetString(), StringComparer.OrdinalIgnoreCase):
                    model.DurationType = Enum.Parse<DurationType>(value.GetString(), true);
                    break;
                case "billingDuration" when IsInteger(value):
                    model.BillingDuration = value.GetInt32();
                    break;
                case "billingCycleLimit" when clear || IsInteger(value):
                    model.BillingCycleLimit = clear ? null : value.GetInt32();
                    break;
                case "subscriptionDayDelay" when clear || IsInteger(value):
                    model.SubscriptionDayDelay = clear ? null : value.GetInt32();
                    break;
                case "trialDays" when clear || IsInteger(value):
                    model.TrialDays = clear ? null : value.GetInt32();
                    break;
                default:
                    return (null, $"Invalid subscription billing field or value for '{field.Name}'.");
            }
        }

        var error = Validate(model, localizer).FirstOrDefault().Message;

        if (error is not null)
        {
            return (null, error);
        }

        return (item => item.Alter<SubscriptionPart>(part => Apply(part, model)), null);
    }

    private static bool IsInteger(JsonElement value)
        => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _);

    internal static IEnumerable<(string Field, string Message)> Validate(SubscriptionPartViewModel model, IStringLocalizer S)
    {
        if (model.InitialAmount.HasValue && model.InitialAmount.Value < 0)
        {
            yield return (nameof(model.InitialAmount), S["Initial Amount cannot be negative."]);
        }

        if (model.InitialAmount > 0 && string.IsNullOrWhiteSpace(model.InitialAmountDescription))
        {
            yield return (nameof(model.InitialAmount), S["Initial Amount Description is required."]);
        }

        if (model.BillingDuration < 1)
        {
            yield return (nameof(model.BillingDuration), S["Billing Duration cannot be less than one."]);
        }

        if (model.BillingCycleLimit.HasValue && model.BillingCycleLimit.Value < 0)
        {
            yield return (nameof(model.BillingCycleLimit), S["Billing Cycle Limit cannot be negative."]);
        }

        if (model.SubscriptionDayDelay.HasValue && model.SubscriptionDayDelay.Value < 0)
        {
            yield return (nameof(model.SubscriptionDayDelay), S["Subscription Day Delay cannot be negative."]);
        }

        if (model.TrialDays.HasValue && model.TrialDays.Value < 0)
        {
            yield return (nameof(model.TrialDays), S["Trial Days cannot be negative."]);
        }
    }

    internal static void Apply(SubscriptionPart part, SubscriptionPartViewModel model)
    {
        part.InitialAmountDescription = model.InitialAmountDescription;
        part.InitialAmount = model.InitialAmount;
        part.BillingDuration = model.BillingDuration;
        part.DurationType = model.DurationType;
        part.BillingCycleLimit = model.BillingCycleLimit;
        part.SubscriptionDayDelay = model.SubscriptionDayDelay;
        part.TrialDays = model.TrialDays;
    }
}
