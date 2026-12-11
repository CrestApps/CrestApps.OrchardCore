using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Customers.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Customers.AI;

/// <summary>
/// A self-service customer tool. It acts only for the signed-in person, on their own customer profile as their account
/// pages find it (<see cref="CustomerAccountPages.GetCustomerAsync"/>, which needs
/// <see cref="CustomerPermissions.ManageOwnCustomerProfile"/> and makes the profile the first time), and never takes a
/// customer id, so nobody reaches another person's profile through it.
/// </summary>
internal abstract class MyCustomerToolBase : CustomersAIToolBase
{
    /// <summary>
    /// The answer to a caller who has no profile they may manage.
    /// </summary>
    public const string NoProfileMessage = "Nothing was found: your account has no customer profile you may manage. Sign in with the account you buy with.";

    /// <summary>
    /// The answer when the profile was changed somewhere else at the same time.
    /// </summary>
    public const string ConflictMessage = "Nothing was saved: your details were changed somewhere else at the same time. Read them again with getMyCustomerProfile and retry.";

    /// <inheritdoc/>
    protected sealed override Permission Permission => CustomerPermissions.ManageOwnCustomerProfile;

    /// <inheritdoc/>
    protected sealed override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var pages = services.GetRequiredService<CustomerAccountPages>();

        if (await pages.GetCustomerAsync(caller, cancellationToken) is not { } customer)
        {
            return NoProfileMessage;
        }

        return await InvokeAsync(arguments, services, pages, customer, cancellationToken);
    }

    /// <summary>
    /// Runs the tool on the caller's own customer profile.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="pages">What the customer's own account pages share.</param>
    /// <param name="customer">The caller's customer profile.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CustomerAccountPages pages, Customer customer, CancellationToken cancellationToken);

    /// <summary>
    /// Writes what the account pages saved now, so a change someone else made meanwhile is found before the tool answers.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="null"/> when it was written, or the sentence that says it was not.</returns>
    protected static async Task<string> CommitAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (services.GetService<ISession>() is not { } session)
        {
            return null;
        }

        try
        {
            await session.SaveChangesAsync(cancellationToken);

            return null;
        }
        catch (ConcurrencyException)
        {
            await session.ResetAsync();

            return ConflictMessage;
        }
    }

    /// <summary>
    /// Describes an entry of the customer's address book.
    /// </summary>
    /// <param name="customer">The customer.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The fields.</returns>
    protected static object DescribeAddress(Customer customer, CustomerAddress entry)
        => new
        {
            addressId = entry.AddressId,
            label = entry.Label,
            address = AddressArguments.Describe(entry.Address),
            isDefaultBilling = string.Equals(customer.DefaultBillingAddressId, entry.AddressId, StringComparison.Ordinal),
            isDefaultShipping = string.Equals(customer.DefaultShippingAddressId, entry.AddressId, StringComparison.Ordinal),
        };

    /// <summary>
    /// Describes the customer's own details. The tax id is never returned, only whether one is kept.
    /// </summary>
    /// <param name="customer">The customer.</param>
    /// <returns>The fields.</returns>
    protected static object DescribeProfile(Customer customer)
        => new
        {
            name = customer.GetName(),
            kind = customer.Kind.ToString(),
            displayName = customer.DisplayName,
            firstName = customer.FirstName,
            lastName = customer.LastName,
            companyName = customer.CompanyName,
            hasTaxId = !string.IsNullOrEmpty(customer.TaxId),
            email = customer.Email,
            phone = customer.Phone,
            acceptsMarketing = customer.AcceptsMarketing,
        };
}

/// <summary>
/// Shows the signed-in customer their own details, as their account pages do: their profile, their address book and,
/// when those features are on, their store credit, their loyalty points and their referral link. The tax id is never
/// returned.
/// </summary>
internal sealed class GetMyCustomerProfileTool : MyCustomerToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMyCustomerProfile";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows the signed-in customer's own details: names, kind, company, email, phone and marketing choice, their address book, and, when the store offers them, their store credit, loyalty points and referral link. It takes no customer and works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CustomerAccountPages pages, Customer customer, CancellationToken cancellationToken)
    {
        object storeCredit = null;

        if (services.GetService<IStoreCreditStore>() is { } creditStore)
        {
            storeCredit = (await creditStore.ListByCustomerAsync(customer.ItemId, cancellationToken))
                .Select(account => new { currency = account.Currency, balance = account.Balance })
                .ToList();
        }

        object loyalty = null;

        if (services.GetService<ILoyaltyStore>() is { } loyaltyStore && services.GetService<LoyaltyService>() is { } loyaltyService)
        {
            var account = await loyaltyStore.FindByCustomerAsync(customer.ItemId, cancellationToken);
            var settings = await loyaltyService.GetSettingsAsync();
            var currency = (await services.GetRequiredService<ISiteService>().GetSettingsAsync<CheckoutSettings>()).Currency;
            var points = account?.Points ?? 0;

            loyalty = new
            {
                program = settings.ProgramName,
                points,
                worth = LoyaltyService.GetValue(points, settings, currency),
                currency,
            };
        }

        object referral = null;

        // As the Refer a friend page: the customer's link is made the first time they ask for it.
        if (services.GetService<ReferralService>() is { } referrals)
        {
            var profile = await referrals.GetOrCreateAsync(customer.ItemId, cancellationToken);
            var request = services.GetService<IHttpContextAccessor>()?.HttpContext?.Request;

            referral = new
            {
                link = request is null ? null : ReferralService.GetLink(request, profile.Code),
                code = profile.Code,
                friendsRewarded = profile.Referrals?.Count ?? 0,
            };
        }

        // The account pages make the profile the first time it is opened; keep it.
        if (await CommitAsync(services, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return Json(new
        {
            profile = DescribeProfile(customer),
            addresses = (customer.Addresses ?? []).Select(entry => DescribeAddress(customer, entry)).ToList(),
            storeCredit,
            loyalty,
            referral,
            note = "Change your details with saveMyCustomerProfile and your addresses with saveMyAddress and deleteMyAddress. Your tax id is changed on your account page only.",
        });
    }
}

/// <summary>
/// Changes the signed-in customer's own details, as the profile form of their account page does
/// (<see cref="CustomerAccountPages.SaveProfileAsync"/>): only the fields given change, a business needs a company name,
/// and a changed marketing choice is recorded through the consent service, so every place consent is kept hears it.
/// The tax id is not taken: it is entered on the account page only, so it never passes through the chat.
/// </summary>
internal sealed class SaveMyCustomerProfileTool : MyCustomerToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveMyCustomerProfile";

    private static readonly string[] _fieldNames =
    [
        "kind", "displayName", "firstName", "lastName", "companyName", "phone", "acceptsMarketing",
    ];

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "kind": {
          "type": "string",
          "enum": ["Person", "Business"],
          "description": "Person when the customer buys for themselves, Business when they buy for a business, which needs a company name."
        },
        "displayName": {
          "type": "string",
          "description": "The name the store addresses them by. An empty text removes it."
        },
        "firstName": {
          "type": "string",
          "description": "Their first name. An empty text removes it."
        },
        "lastName": {
          "type": "string",
          "description": "Their last name. An empty text removes it."
        },
        "companyName": {
          "type": "string",
          "description": "The business's name, needed when kind is Business. An empty text removes it."
        },
        "phone": {
          "type": "string",
          "description": "Their phone number. An empty text removes it."
        },
        "acceptsMarketing": {
          "type": "boolean",
          "description": "Whether they agree to receive marketing e-mail. Order and payment messages are always sent."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes the signed-in customer's own details: whether they buy as a person or a business, names, company name, phone and whether they accept marketing e-mail. Only the fields given change. Their e-mail belongs to their user account and their tax id is changed on their account page only.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override string DescribeUnknownArgument(string name)
        => name switch
        {
            "taxId" => "Nothing was changed: your tax id is entered on your account page only, so it never passes through the chat.",
            "email" => "Nothing was changed: your e-mail belongs to your user account; change it in your account's settings.",
            _ => base.DescribeUnknownArgument(name),
        };

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CustomerAccountPages pages, Customer customer, CancellationToken cancellationToken)
    {
        if (!_fieldNames.Any(name => Has(arguments, name)))
        {
            return "Nothing was changed: give at least one field to change.";
        }

        // The form starts with what is stored, the tax id included, so a field left out keeps its value.
        var model = new MyAccountViewModel
        {
            Kind = customer.Kind,
            DisplayName = customer.DisplayName,
            FirstName = customer.FirstName,
            LastName = customer.LastName,
            CompanyName = customer.CompanyName,
            TaxId = customer.TaxId,
            Phone = customer.Phone,
            AcceptsMarketing = customer.AcceptsMarketing,
        };

        if (Has(arguments, "kind"))
        {
            if (!TryReadEnum(arguments, "kind", [CustomerKind.Person, CustomerKind.Business], out CustomerKind kind))
            {
                return "Nothing was changed: kind must be Person or Business.";
            }

            model.Kind = kind;
        }

        model.DisplayName = Has(arguments, "displayName") ? ReadString(arguments, "displayName") : model.DisplayName;
        model.FirstName = Has(arguments, "firstName") ? ReadString(arguments, "firstName") : model.FirstName;
        model.LastName = Has(arguments, "lastName") ? ReadString(arguments, "lastName") : model.LastName;
        model.CompanyName = Has(arguments, "companyName") ? ReadString(arguments, "companyName") : model.CompanyName;
        model.Phone = Has(arguments, "phone") ? ReadString(arguments, "phone") : model.Phone;

        if (Has(arguments, "acceptsMarketing"))
        {
            if (ReadBool(arguments, "acceptsMarketing") is not { } accepts)
            {
                return "Nothing was changed: acceptsMarketing must be true or false.";
            }

            model.AcceptsMarketing = accepts;
        }

        var modelState = new ModelStateDictionary();
        var result = await pages.SaveProfileAsync(customer, model, modelState, cancellationToken);

        if (result == CustomerAccountSaveResult.Invalid)
        {
            return $"Nothing was changed: {DescribeErrors(modelState)}";
        }

        if (result == CustomerAccountSaveResult.Conflict || await CommitAsync(services, cancellationToken) is not null)
        {
            return ConflictMessage;
        }

        return Json(new
        {
            profile = DescribeProfile(customer),
            message = "Your details were saved.",
        });
    }
}

/// <summary>
/// Adds an address to the signed-in customer's own address book or changes one, as the address editor of their account
/// page does (<see cref="CustomerAccountPages.SaveAddressAsync"/>): the address is checked against its country's rules
/// and names who receives it, a book holds up to 20 addresses, and an address can become the default billing or shipping
/// address.
/// </summary>
internal sealed class SaveMyAddressTool : MyCustomerToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveMyAddress";

    private static readonly JsonElement _jsonSchema = JsonSerializer.SerializeToElement(new JsonObject
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["addressId"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "The id of the address to change, from getMyCustomerProfile. Leave it out to add an address.",
            },
            ["label"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "A short label, such as 'Home' or 'Office'. An empty text removes it.",
            },
            ["address"] = AddressArguments.CreateSchema("The address, with its two-letter country code. Required for a new address, which starts with the customer's name and company when they are left out; when changing an address, leave it out to keep it."),
            ["isDefaultBilling"] = new JsonObject
            {
                ["type"] = "boolean",
                ["description"] = "true to bill this address first, false to stop. Leave it out to keep it as it is (a first address becomes the default).",
            },
            ["isDefaultShipping"] = new JsonObject
            {
                ["type"] = "boolean",
                ["description"] = "true to ship to this address first, false to stop. Leave it out to keep it as it is (a first address becomes the default).",
            },
        },
        ["additionalProperties"] = false,
    });

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds an address to the signed-in customer's own address book or changes one by its id, after checking it against the country's rules; can make it their default billing or shipping address. It works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CustomerAccountPages pages, Customer customer, CancellationToken cancellationToken)
    {
        var addressId = ReadString(arguments, "addressId");
        var existing = addressId is null ? null : customer.FindAddress(addressId);

        if (addressId is not null && existing is null)
        {
            return $"Nothing was changed: your address book has no address with the id '{addressId}'. Use getMyCustomerProfile for your addresses, or leave addressId out to add one.";
        }

        var (model, formError) = BuildAddressForm(arguments, customer, existing);

        if (model is null)
        {
            return $"Nothing was changed: {formError}";
        }

        if (model.Address is null)
        {
            if (existing is null)
            {
                return "Nothing was changed: a new address needs the address.";
            }

            // The address stays as it is; the page posts it back with the other fields.
            model.Address = AddressEditorViewModel.From(existing.Address ?? new Address());
        }

        var modelState = new ModelStateDictionary();
        var (result, entry) = await pages.SaveAddressAsync(customer, addressId, model, modelState, cancellationToken);

        if (result == CustomerAccountSaveResult.Invalid)
        {
            return $"Nothing was changed: {DescribeErrors(modelState)}";
        }

        if (result == CustomerAccountSaveResult.Conflict || await CommitAsync(services, cancellationToken) is not null)
        {
            return ConflictMessage;
        }

        return Json(new
        {
            entry = DescribeAddress(customer, entry),
            created = existing is null,
            message = existing is null ? "The address was added to your address book." : "Your address was saved.",
        });
    }
}

/// <summary>
/// Deletes an address from the signed-in customer's own address book, as the Delete button of their account page does
/// (<see cref="CustomerAccountPages.DeleteAddressAsync"/>). Orders that used it keep their copy of the address.
/// </summary>
internal sealed class DeleteMyAddressTool : MyCustomerToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteMyAddress";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "addressId": {
          "type": "string",
          "description": "The id of the address to delete, from getMyCustomerProfile."
        }
      },
      "required": ["addressId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an address from the signed-in customer's own address book. Orders that used it keep their copy of the address. It works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CustomerAccountPages pages, Customer customer, CancellationToken cancellationToken)
    {
        var addressId = ReadString(arguments, "addressId");
        var entry = addressId is null ? null : customer.FindAddress(addressId);

        if (entry is null)
        {
            return $"Nothing was deleted: your address book has no address with the id '{addressId}'. Use getMyCustomerProfile for your addresses.";
        }

        var result = await pages.DeleteAddressAsync(customer, addressId, cancellationToken);

        if (result == CustomerAccountSaveResult.NotFound)
        {
            return $"Nothing was deleted: your address book has no address with the id '{addressId}'.";
        }

        if (result == CustomerAccountSaveResult.Conflict || await CommitAsync(services, cancellationToken) is not null)
        {
            return ConflictMessage;
        }

        return Json(new
        {
            deleted = true,
            addressId,
            label = entry.Label,
            message = "The address was deleted from your address book.",
        });
    }
}
