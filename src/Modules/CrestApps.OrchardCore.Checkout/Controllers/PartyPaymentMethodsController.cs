using System.Security.Claims;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Checkout.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Checkout.Controllers;

/// <summary>
/// The saved payment methods of a party the signed-in person pays for, such as the account they are a billing admin of,
/// in their storefront account: they list them, add one through a payment provider, choose the default the party's
/// automatic payments charge, and remove one. Anyone else gets "not found".
/// </summary>
[Authorize]
public sealed class PartyPaymentMethodsController : Controller
{
    private readonly ISavedPaymentMethodStore _store;
    private readonly PartyPaymentMethodsAccess _access;
    private readonly IEnumerable<ICheckoutPaymentMethodSetupProvider> _setupProviders;
    private readonly IEnumerable<ICheckoutPaymentProvider> _paymentProviders;
    private readonly IEnumerable<ICheckoutGatewayModeProvider> _modeProviders;
    private readonly PaymentMethodSetupLinks _setupLinks;
    private readonly IShapeFactory _shapeFactory;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;

    public PartyPaymentMethodsController(
        ISavedPaymentMethodStore store,
        PartyPaymentMethodsAccess access,
        IEnumerable<ICheckoutPaymentMethodSetupProvider> setupProviders,
        IEnumerable<ICheckoutPaymentProvider> paymentProviders,
        IEnumerable<ICheckoutGatewayModeProvider> modeProviders,
        PaymentMethodSetupLinks setupLinks,
        IShapeFactory shapeFactory,
        INotifier notifier,
        ILogger<PartyPaymentMethodsController> logger,
        IHtmlLocalizer<PartyPaymentMethodsController> htmlLocalizer)
    {
        _store = store;
        _access = access;
        _setupProviders = setupProviders;
        _paymentProviders = paymentProviders;
        _modeProviders = modeProviders;
        _setupLinks = setupLinks;
        _shapeFactory = shapeFactory;
        _notifier = notifier;
        _logger = logger;
        H = htmlLocalizer;
    }

    [HttpGet("account/billing/{kind}/{id}/payment-methods", Name = CheckoutConstants.RouteNames.PartyPaymentMethods)]
    public async Task<IActionResult> Index(string kind, string id)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        var name = await _access.GetNameAsync(party, HttpContext.RequestAborted);
        var methods = await _store.ListAsync(party, HttpContext.RequestAborted);
        var addedByNames = await _access.GetUserNamesAsync(methods.Select(method => method.AddedById), HttpContext.RequestAborted);

        // The list is the PartyPaymentMethods shape, so a theme can override it.
        return View(await _shapeFactory.CreateAsync<PartyPaymentMethodsViewModel>("PartyPaymentMethods", model =>
        {
            model.Party = party;
            model.PartyName = name;
            model.PaymentMethods = methods;
            model.DefaultId = methods.FindDefault(_modeProviders)?.ItemId;
            model.AddedByNames = addedByNames;
            model.OtherModeIds = methods
                .Where(method => !method.PaymentMethod.IsOfCurrentMode(_modeProviders))
                .Select(method => method.ItemId)
                .ToHashSet(StringComparer.Ordinal);
            model.SetupProviders = GetSetupOptions();
        }));
    }

    [HttpPost("account/billing/{kind}/{id}/payment-methods/add")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Payment)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string kind, string id, string providerKey)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        var provider = FindSetupProvider(providerKey);

        if (provider is null)
        {
            await _notifier.ErrorAsync(H["Choose a payment provider to add the payment method with."]);

            return RedirectToList(party);
        }

        var (name, email) = await _access.GetBillingContactAsync(party, HttpContext.RequestAborted);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var state = _setupLinks.Create(party, provider.Key, userId);

        var result = await provider.BeginSetupAsync(new PaymentMethodSetupContext
        {
            Owner = party,
            OwnerName = name,
            OwnerEmail = email,
            UserId = userId,
            ReturnUrl = Url.Action(nameof(Added), null, new { kind = party.Kind, id = party.Id, state }, Request.Scheme),
            CancelUrl = Url.RouteUrl(CheckoutConstants.RouteNames.PartyPaymentMethods, new { kind = party.Kind, id = party.Id }, Request.Scheme),
            ProviderData = Request.Form.Keys
                .Where(key => !string.Equals(key, "__RequestVerificationToken", StringComparison.Ordinal) && !string.Equals(key, nameof(providerKey), StringComparison.Ordinal))
                .ToDictionary(key => key, key => Request.Form[key].ToString(), StringComparer.Ordinal),
        }, HttpContext.RequestAborted);

        if (!string.IsNullOrEmpty(result.RedirectUrl) && result.PaymentMethod is null && string.IsNullOrEmpty(result.ErrorMessage))
        {
            return Redirect(result.RedirectUrl);
        }

        return await KeepAsync(party, provider.Key, result);
    }

    [HttpGet("account/billing/{kind}/{id}/payment-methods/added")]
    public async Task<IActionResult> Added(string kind, string id, string state)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        // The state says which setup the person comes back from; one begun for another party, by another person or too
        // long ago is not finished.
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (_setupLinks.Read(state, party, userId) is not { } setup || FindSetupProvider(setup.ProviderKey) is not { } provider)
        {
            await _notifier.ErrorAsync(H["The payment method could not be added, because the link has expired. Add it again."]);

            return RedirectToList(party);
        }

        // Opened again after it was finished, for example from the browser's history: the payment method may have been removed
        // since, and must not come back.
        if (await _setupLinks.IsFinishedAsync(setup, HttpContext.RequestAborted))
        {
            await _notifier.InformationAsync(H["This payment method was already added, so nothing was changed. If you removed it, add it again."]);

            return RedirectToList(party);
        }

        var result = await provider.CompleteSetupAsync(new PaymentMethodSetupContext
        {
            Owner = party,
            UserId = userId,
            ProviderData = Request.Query.Keys
                .Where(key => !string.Equals(key, nameof(state), StringComparison.Ordinal))
                .ToDictionary(key => key, key => Request.Query[key].ToString(), StringComparer.Ordinal),
        }, HttpContext.RequestAborted);

        return await KeepAsync(party, provider.Key, result, setup);
    }

    [HttpPost("account/billing/{kind}/{id}/payment-methods/{methodId}/default")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MakeDefault(string kind, string id, string methodId)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        if (await _store.SetDefaultAsync(party, methodId, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The payment method is now the default for automatic payments."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["That payment method couldn't be found."]);
        }

        return RedirectToList(party);
    }

    [HttpPost("account/billing/{kind}/{id}/payment-methods/{methodId}/remove")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(string kind, string id, string methodId)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        if (await _store.RemoveAsync(party, methodId, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The payment method was removed. It is no longer charged for new automatic payments."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["That payment method couldn't be found."]);
        }

        return RedirectToList(party);
    }

    private async Task<IActionResult> KeepAsync(PartyRef party, string providerKey, PaymentMethodSetupResult result, PaymentMethodSetupLink setup = null)
    {
        var method = result.PaymentMethod;

        if (!result.Succeeded ||
            !string.Equals(method.ProviderKey, providerKey, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(method.PaymentMethodReference))
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("The payment provider '{ProviderKey}' kept no payment method: {Reason}", providerKey.SanitizeLogValue(), result.ErrorMessage.SanitizeLogValue());
            }

            await _notifier.ErrorAsync(string.IsNullOrEmpty(result.ErrorMessage)
                ? H["The payment method could not be added. Try again."]
                : H["The payment method could not be added: {0}", result.ErrorMessage]);

            return RedirectToList(party);
        }

        var kept = await _store.SaveAsync(party, method, addedById: User.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken: HttpContext.RequestAborted);

        if (setup is not null)
        {
            await _setupLinks.FinishAsync(setup, HttpContext.RequestAborted);
        }

        var isDefault = (await _store.ListAsync(party, HttpContext.RequestAborted)).FindDefault(_modeProviders)?.ItemId == kept.ItemId;

        await _notifier.SuccessAsync(isDefault
            ? H["{0} was added. It is the default for automatic payments.", method.Describe()]
            : H["{0} was added.", method.Describe()]);

        return RedirectToList(party);
    }

    private ICheckoutPaymentMethodSetupProvider FindSetupProvider(string providerKey)
        => string.IsNullOrEmpty(providerKey)
            ? null
            : GetSetupOptions().Any(option => string.Equals(option.Key, providerKey, StringComparison.OrdinalIgnoreCase))
                ? _setupProviders.FirstOrDefault(provider => string.Equals(provider.Key, providerKey, StringComparison.OrdinalIgnoreCase))
                : null;

    // Only a provider the checkout offers can add a payment method: its setup is the same gateway the payments go through.
    private List<PaymentMethodSetupOption> GetSetupOptions()
        => [.. _setupProviders
            .Select(setup => _paymentProviders.FirstOrDefault(provider => string.Equals(provider.Key, setup.Key, StringComparison.OrdinalIgnoreCase)))
            .Where(provider => provider is not null)
            .DistinctBy(provider => provider.Key, StringComparer.OrdinalIgnoreCase)
            .Select(provider => new PaymentMethodSetupOption(provider.Key, provider.DisplayName))];

    private RedirectToRouteResult RedirectToList(PartyRef party)
        => RedirectToRoute(CheckoutConstants.RouteNames.PartyPaymentMethods, new { kind = party.Kind, id = party.Id });
}
