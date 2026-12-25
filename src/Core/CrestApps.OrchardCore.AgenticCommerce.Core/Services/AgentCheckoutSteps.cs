using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Stores;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// The store checkout's steps an agent fills: the Contact step with the buyer's details and the Shipping step with where
/// the order goes. Either is absent when no module offers it.
/// </summary>
public sealed class AgentCheckoutSteps
{
    private readonly ICheckoutContactStep _contactStep;
    private readonly ICheckoutFulfillmentStep _fulfillmentStep;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentCheckoutSteps"/> class.
    /// </summary>
    /// <param name="contactSteps">The Contact step, when a module offers one.</param>
    /// <param name="fulfillmentSteps">The Shipping step, when a module offers one.</param>
    /// <param name="stringLocalizer">The agent checkout's string localizer, so the messages keep their translations.</param>
    public AgentCheckoutSteps(
        IEnumerable<ICheckoutContactStep> contactSteps,
        IEnumerable<ICheckoutFulfillmentStep> fulfillmentSteps,
        IStringLocalizer<AgentCheckoutService> stringLocalizer)
    {
        _contactStep = contactSteps.FirstOrDefault();
        _fulfillmentStep = fulfillmentSteps.FirstOrDefault();
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the key of the Contact step, or <see langword="null"/> when no module offers one.
    /// </summary>
    public string ContactStepKey => _contactStep?.StepKey;

    /// <summary>
    /// Gets the key of the Shipping step, or <see langword="null"/> when no module offers one.
    /// </summary>
    public string FulfillmentStepKey => _fulfillmentStep?.StepKey;

    /// <summary>
    /// Saves the buyer's contact details to the store checkout's Contact step, when the checkout has one and the details
    /// changed since they were last saved.
    /// </summary>
    /// <param name="checkout">The agent checkout.</param>
    /// <param name="flow">The store checkout.</param>
    /// <param name="messages">The messages the step's errors are added to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task ApplyContactAsync(AgentCheckout checkout, CheckoutFlow flow, List<AgentCheckoutMessage> messages, CancellationToken cancellationToken)
    {
        var step = _contactStep;

        if (step is null || !HasStep(flow, step.StepKey) || string.IsNullOrWhiteSpace(checkout.Buyer?.Email))
        {
            return;
        }

        var shippingAddress = checkout.Fulfillment?.Address;
        var details = new CheckoutContactDetails
        {
            Name = checkout.Buyer.GetFullName() ?? shippingAddress?.Name ?? checkout.BillingAddress?.Name ?? checkout.Buyer.Email,
            Email = checkout.Buyer.Email,
            Phone = checkout.Buyer.Phone ?? shippingAddress?.Phone,

            // A buyer who gives no billing address is billed where the order ships.
            BillingAddress = checkout.BillingAddress ?? shippingAddress,
        };

        var key = AgentCheckoutService.Fingerprint(details);

        if (string.Equals(checkout.AppliedContact, key, StringComparison.Ordinal) && flow.Session.SavedSteps.ContainsKey(step.StepKey))
        {
            return;
        }

        var result = await step.SaveAsync(flow, details, cancellationToken);

        if (result.Saved)
        {
            checkout.AppliedContact = key;

            return;
        }

        checkout.AppliedContact = null;

        foreach (var error in result.Errors)
        {
            messages.Add(AgentCheckoutMessage.Error(AgentMessageCodes.Invalid, ToContactField(error.Field), error.Message, AgentMessageSeverity.RequiresBuyerInput));
        }
    }

    /// <summary>
    /// Saves where the order ships, or where it is collected, to the store checkout's Shipping step, and returns what the
    /// agent may choose from.
    /// </summary>
    /// <param name="checkout">The agent checkout.</param>
    /// <param name="flow">The store checkout.</param>
    /// <param name="messages">The messages the step's errors are added to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<AgentFulfillmentView> ApplyFulfillmentAsync(AgentCheckout checkout, CheckoutFlow flow, List<AgentCheckoutMessage> messages, CancellationToken cancellationToken)
    {
        var step = _fulfillmentStep;

        if (step is null || !HasStep(flow, step.StepKey))
        {
            return new AgentFulfillmentView { Required = false };
        }

        var view = new AgentFulfillmentView
        {
            Required = true,
            PickupLocations = (await step.GetPickupOptionsAsync(flow, cancellationToken))
                .Select(location => new AgentPickupLocationView
                {
                    Id = location.Id,
                    Name = location.Name,
                    Address = location.Address,
                    Fee = location.Fee,
                })
                .ToList(),
        };

        var fulfillment = checkout.Fulfillment;

        if (!string.IsNullOrEmpty(fulfillment?.PickupLocationId))
        {
            view.SelectedPickupLocationId = fulfillment.PickupLocationId;

            var pickupKey = "pickup:" + fulfillment.PickupLocationId;

            if (!string.Equals(checkout.AppliedFulfillment, pickupKey, StringComparison.Ordinal) || !flow.Session.SavedSteps.ContainsKey(step.StepKey))
            {
                var saved = await step.SaveAsync(flow, new CheckoutFulfillmentChoice { PickupLocationId = fulfillment.PickupLocationId }, cancellationToken);

                checkout.AppliedFulfillment = saved.Saved ? pickupKey : null;
                AddErrors(messages, saved, AgentCheckoutFields.FulfillmentPickup);
            }

            return view;
        }

        if (fulfillment?.Address is null)
        {
            return view;
        }

        var address = Complete(fulfillment.Address, checkout.Buyer);
        view.Address = address;

        var quote = await step.QuoteAsync(flow, address, cancellationToken);

        view.Options = quote.Options
            .Select(option => new AgentFulfillmentOptionView
            {
                Id = option.Id,
                Title = option.Title,
                Description = option.Description,
                Carrier = option.Carrier,
                Amount = option.Amount,
            })
            .ToList();

        if (view.Options.Count == 0)
        {
            messages.Add(AgentCheckoutMessage.Error(AgentMessageCodes.AddressUndeliverable, AgentCheckoutFields.FulfillmentAddress, quote.Problem ?? S["The store doesn't ship to this address."]));
            checkout.AppliedFulfillment = null;

            return view;
        }

        // Without a choice, the cheapest way ships; the agent may pick another from the options.
        var optionId = fulfillment.OptionId;

        if (string.IsNullOrEmpty(optionId) || !view.Options.Any(option => option.Id == optionId))
        {
            if (!string.IsNullOrEmpty(optionId))
            {
                messages.Add(AgentCheckoutMessage.Warning(AgentMessageCodes.Invalid, AgentCheckoutFields.FulfillmentOption, S["That way to ship isn't offered for this address; the cheapest one is chosen instead."]));
            }

            optionId = view.Options.OrderBy(option => option.Amount).First().Id;
        }

        view.SelectedOptionId = optionId;

        var key = AgentCheckoutService.Fingerprint(new { address, optionId });

        if (!string.Equals(checkout.AppliedFulfillment, key, StringComparison.Ordinal) || !flow.Session.SavedSteps.ContainsKey(step.StepKey))
        {
            var saved = await step.SaveAsync(flow, new CheckoutFulfillmentChoice
            {
                Address = address,
                OptionId = optionId,
            }, cancellationToken);

            checkout.AppliedFulfillment = saved.Saved ? key : null;
            AddErrors(messages, saved, AgentCheckoutFields.FulfillmentAddress);
        }

        return view;
    }

    private static bool HasStep(CheckoutFlow flow, string key)
        => flow.Session.Steps?.Any(step => string.Equals(step.Key, key, StringComparison.Ordinal)) == true;

    // An address an agent gives may leave the recipient out; it is the buyer.
    private static Address Complete(Address address, AgentBuyer buyer)
        => new()
        {
            Name = string.IsNullOrWhiteSpace(address.Name) ? buyer?.GetFullName() : address.Name,
            Company = address.Company,
            AddressLine1 = address.AddressLine1,
            AddressLine2 = address.AddressLine2,
            DependentLocality = address.DependentLocality,
            City = address.City,
            Region = address.Region,
            PostalCode = address.PostalCode,
            SortingCode = address.SortingCode,
            Country = address.Country,
            Phone = string.IsNullOrWhiteSpace(address.Phone) ? buyer?.Phone : address.Phone,
        };

    private static void AddErrors(List<AgentCheckoutMessage> messages, CheckoutStepSaveResult result, string field)
    {
        if (result.Saved)
        {
            return;
        }

        if (result.Errors.Count == 0)
        {
            messages.Add(AgentCheckoutMessage.Error(AgentMessageCodes.Invalid, field, result.Choosing ? "Choose one of the options." : "This can't be saved as it is.", AgentMessageSeverity.RequiresBuyerInput));

            return;
        }

        foreach (var error in result.Errors)
        {
            var errorField = error.Field?.Contains("Rate", StringComparison.OrdinalIgnoreCase) == true ? AgentCheckoutFields.FulfillmentOption : field;

            messages.Add(AgentCheckoutMessage.Error(AgentMessageCodes.Invalid, errorField, error.Message, AgentMessageSeverity.RequiresBuyerInput));
        }
    }

    private static string ToContactField(string field)
    {
        if (string.IsNullOrEmpty(field))
        {
            return null;
        }

        if (field.StartsWith("Email", StringComparison.OrdinalIgnoreCase))
        {
            return AgentCheckoutFields.BuyerEmail;
        }

        if (field.StartsWith("Name", StringComparison.OrdinalIgnoreCase))
        {
            return AgentCheckoutFields.BuyerName;
        }

        if (field.StartsWith("Phone", StringComparison.OrdinalIgnoreCase))
        {
            return AgentCheckoutFields.BuyerPhone;
        }

        return field.StartsWith("Billing", StringComparison.OrdinalIgnoreCase) ? AgentCheckoutFields.BillingAddress : null;
    }
}
