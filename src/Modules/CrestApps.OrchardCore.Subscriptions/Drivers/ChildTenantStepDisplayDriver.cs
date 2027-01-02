using System.Text.Json.Nodes;
using System.Text.Json;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using CrestApps.OrchardCore.TenantHierarchy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Json;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;
using OrchardCore.Users.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// The checkout step of a site that a parent tenant sells. It asks for no password: the person who runs the site chooses one from
/// an e-mail once the site is ready.
/// </summary>
public sealed class ChildTenantStepDisplayDriver : CheckoutFlowDisplayDriver
{
    private const int MaxNameLength = 200;
    private const int MaxAddressLength = 40;
    private const string AddressSample = "your-site";

    private readonly SoldChildTenants _children;
    private readonly ITenantPurchaseRulesProvider _rulesProvider;
    private readonly UserManager<IUser> _userManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly DocumentJsonSerializerOptions _jsonOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantStepDisplayDriver"/> class.
    /// </summary>
    /// <param name="children">The child tenants a parent tenant sells.</param>
    /// <param name="rulesProvider">The rules a sold site is held to.</param>
    /// <param name="userManager">The user manager, for the address of a buyer who is signed in.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="jsonOptions">The options the step is saved with.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChildTenantStepDisplayDriver(
        SoldChildTenants children,
        ITenantPurchaseRulesProvider rulesProvider,
        UserManager<IUser> userManager,
        IHttpContextAccessor httpContextAccessor,
        IOptions<DocumentJsonSerializerOptions> jsonOptions,
        IStringLocalizer<ChildTenantStepDisplayDriver> stringLocalizer)
    {
        _children = children;
        _rulesProvider = rulesProvider;
        _userManager = userManager;
        _httpContextAccessor = httpContextAccessor;
        _jsonOptions = jsonOptions.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string StepKey
        => SubscriptionConstants.StepKey.TenantProvisioning;

    /// <inheritdoc/>
    protected override async Task<IDisplayResult> EditStepAsync(CheckoutFlow flow, BuildEditorContext context)
    {
        var saved = ReadSaved(flow);
        var sample = await _children.GetAddressAsync(AddressSample);
        var split = sample.IndexOf(AddressSample, StringComparison.Ordinal);
        var email = saved is null ? await GetOwnEmailAsync() : saved.AdminEmail;

        return Initialize<ChildTenantStepViewModel>("ChildTenantStep", model =>
        {
            model.SiteTitle = saved?.TenantTitle;
            model.Address = saved?.TenantName;
            model.AdminName = saved?.AdminName;
            model.AdminEmail = email;
            model.AddressStart = split < 0 ? null : sample[..split];
            model.AddressEnd = split < 0 ? null : sample[(split + AddressSample.Length)..];
        }).Location("Content:5");
    }

    /// <inheritdoc/>
    protected override async Task<IDisplayResult> UpdateStepAsync(CheckoutFlow flow, UpdateEditorContext context)
    {
        var model = new ChildTenantStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var title = model.SiteTitle?.Trim();
        var email = model.AdminEmail?.Trim();
        var address = string.IsNullOrWhiteSpace(model.Address) ? TenantAddresses.SuggestLabel(title, MaxAddressLength) : model.Address.Trim().ToLowerInvariant();
        var modelState = context.Updater.ModelState;

        if (string.IsNullOrEmpty(title))
        {
            modelState.AddModelError(Prefix, nameof(model.SiteTitle), S["Enter a name for your site."]);
        }
        else if (title.Length > MaxNameLength)
        {
            modelState.AddModelError(Prefix, nameof(model.SiteTitle), S["The name can be at most {0} characters long.", MaxNameLength]);
        }

        if (model.AdminName?.Trim().Length > MaxNameLength)
        {
            modelState.AddModelError(Prefix, nameof(model.AdminName), S["The name can be at most {0} characters long.", MaxNameLength]);
        }

        if (!EmailAddresses.IsValid(email))
        {
            modelState.AddModelError(Prefix, nameof(model.AdminEmail), S["Enter a valid e-mail address."]);
        }

        // The recipe and the feature profile come from the plan, never from the form.
        var request = new TenantPurchaseRequest
        {
            TenantName = address,
            Domains = [],
            RecipeName = GetStepData(flow, "RecipeName"),
            FeatureProfile = GetStepData(flow, "FeatureProfile"),
            OwnerId = flow.Session?.OwnerId,
        };

        if (!string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(address))
        {
            foreach (var error in await _rulesProvider.ValidateAsync(request, rules: null, tenants: []))
            {
                modelState.AddModelError(Prefix, nameof(model.Address), GetMessage(error));
            }
        }

        if (modelState.IsValid)
        {
            flow.Session.SavedSteps[StepKey] = JsonSerializer.SerializeToNode(
                new TenantProvisioningStep
                {
                    TenantName = address,
                    TenantTitle = title,
                    Domains = [],
                    AdminName = string.IsNullOrWhiteSpace(model.AdminName) ? null : model.AdminName.Trim(),
                    AdminEmail = email,
                    RecipeName = request.RecipeName,
                    FeatureProfile = request.FeatureProfile,
                },
                _jsonOptions.SerializerOptions);
        }

        return await EditStepAsync(flow, context);
    }

    private async Task<string> GetOwnEmailAsync()
        => _httpContextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true } principal && await _userManager.GetUserAsync(principal) is { } user
            ? await _userManager.GetEmailAsync(user)
            : null;

    private TenantProvisioningStep ReadSaved(CheckoutFlow flow)
    {
        if (!flow.Session.SavedSteps.TryGetPropertyValue(StepKey, out var node) || node is null)
        {
            return null;
        }

        try
        {
            return node.Deserialize<TenantProvisioningStep>(_jsonOptions.SerializerOptions);
        }
        catch (JsonException)
        {
            // The buyer fills in the step again.
            return null;
        }
    }

    private string GetStepData(CheckoutFlow flow, string key)
        => flow.Session.Steps.FirstOrDefault(step => step.Key == StepKey)?.Data.TryGetValue(key, out var value) != true
            ? null
            : value switch
            {
                string text => text,
                JsonNode node => node.GetValue<string>(),
                _ => value?.ToString(),
            };

    private string GetMessage(TenantPurchaseError error)
        => error.Code switch
        {
            TenantPurchaseErrorCode.NameRequired => S["Enter an address for your site."],
            TenantPurchaseErrorCode.NameTaken => S["This address is already in use."],
            TenantPurchaseErrorCode.AddressRefused => error.Value,
            TenantPurchaseErrorCode.StoreFull => S["No more sites can be bought right now. Nothing was charged."],
            _ => S["This plan can't be bought yet: the store hasn't finished setting it up."],
        };
}
