using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Models;
using CrestApps.OrchardCore.Stripe.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Stripe.Drivers;

/// <summary>
/// Displays and updates tenant-level Stripe settings in the Orchard Core admin site settings UI.
/// </summary>
/// <remarks>
/// A value supplied by the application configuration (the <c>CrestApps_Stripe</c> section) wins over the stored one, so
/// the editor shows it as configured from the application settings and never overwrites the stored value with what the
/// form posts for it.
/// </remarks>
public sealed class StripeSettingsDisplayDriver : SiteDisplayDriver<StripeSettings>
{
    private static readonly LocalizationSource _environmentSource = LocalizationSource.Create<StripeSettingsDisplayDriver>("Environment");
    private static readonly LocalizationSource _productionSource = LocalizationSource.Create<StripeSettingsDisplayDriver>("Production");
    private static readonly LocalizationSource _testSource = LocalizationSource.Create<StripeSettingsDisplayDriver>("Test");

    /// <summary>
    /// The data protection purpose used to protect Stripe secrets stored in site settings.
    /// </summary>
    public const string ProtectionPurpose = "StripeSettings";

    /// <summary>
    /// The site settings group identifier used for the Stripe settings editor.
    /// </summary>
    public const string GroupId = "stripe";

    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;
    private readonly StripeConfigurationOptions _configurationOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service used to verify access to Stripe settings.</param>
    /// <param name="httpContextAccessor">The accessor used to read the current HTTP context.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="optionsUpdateNotifier">The notifier that refreshes the runtime Stripe options after settings change.</param>
    /// <param name="configurationOptions">The Stripe values supplied by the application configuration.</param>
    /// <param name="stringLocalizer">The localizer used to build validation messages.</param>
    public StripeSettingsDisplayDriver(
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IServiceProvider serviceProvider,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IOptions<StripeConfigurationOptions> configurationOptions,
        IStringLocalizer<StripeSettingsDisplayDriver> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _serviceProvider = serviceProvider;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        _configurationOptions = configurationOptions.Value;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the site settings group identifier handled by this display driver.
    /// </summary>
    protected override string SettingsGroupId
        => GroupId;

    /// <summary>
    /// Builds the Stripe settings editor when the current user can manage Stripe settings.
    /// </summary>
    /// <param name="site">The site whose settings are being edited.</param>
    /// <param name="settings">The current Stripe settings.</param>
    /// <param name="context">The editor build context.</param>
    /// <returns>The display result for the Stripe settings editor, or <see langword="null"/> when unauthorized.</returns>
    public override async Task<IDisplayResult> EditAsync(ISite site, StripeSettings settings, BuildEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, StripePermissions.ManageStripeSettings))
        {
            return null;
        }

        var live = _configurationOptions.GetKeys(isLive: true);
        var test = _configurationOptions.GetKeys(isLive: false);

        ShapeResult Card(string shapeType, string position, LocalizationSource card, string cardPosition)
            => Initialize<StripeSettingsViewModel>(shapeType, model =>
            {
                // A configured value is shown as the one in effect; a configured secret is never shown, only reported.
                model.IsLive = _configurationOptions.IsLive ?? settings.IsLive;
                model.IsLiveFromConfiguration = _configurationOptions.IsLive.HasValue;

                model.LivePublishableKey = live.HasPublishableKey ? live.PublishableKey.Trim() : settings.LivePublishableKey;
                model.LivePublishableKeyFromConfiguration = live.HasPublishableKey;
                model.LivePrivateSecret = settings.GetPrivateSecret(true).ToInput();
                model.HasLivePrivateSecret = live.HasSecretKey || settings.GetPrivateSecret(true).IsSet;
                model.LivePrivateSecretFromConfiguration = live.HasSecretKey;
                model.LiveWebhookSecret = settings.GetWebhookSecret(true).ToInput();
                model.HasLiveWebhookSecret = live.HasWebhookSecret || settings.GetWebhookSecret(true).IsSet;
                model.LiveWebhookSecretFromConfiguration = live.HasWebhookSecret;
                model.LiveAccountId = settings.LiveAccountId;

                model.TestPublishableKey = test.HasPublishableKey ? test.PublishableKey.Trim() : settings.TestPublishableKey;
                model.TestPublishableKeyFromConfiguration = test.HasPublishableKey;
                model.TestPrivateSecret = settings.GetPrivateSecret(false).ToInput();
                model.HasTestPrivateSecret = test.HasSecretKey || settings.GetPrivateSecret(false).IsSet;
                model.TestPrivateSecretFromConfiguration = test.HasSecretKey;
                model.TestWebhookSecret = settings.GetWebhookSecret(false).ToInput();
                model.HasTestWebhookSecret = test.HasWebhookSecret || settings.GetWebhookSecret(false).IsSet;
                model.TestWebhookSecretFromConfiguration = test.HasWebhookSecret;
                model.TestAccountId = settings.TestAccountId;
            }).Location(l => l.Zone("Content", position).Card(card, cardPosition))
            .OnGroup(SettingsGroupId);

        return Combine(
            Card("StripeSettingsEnvironment_Edit", "5", _environmentSource, "10"),
            Card("StripeSettingsProduction_Edit", "5.1", _productionSource, "20"),
            Card("StripeSettingsTest_Edit", "5.2", _testSource, "30"));
    }

    /// <summary>
    /// Updates Stripe settings from the submitted editor model and protects secret values before storage.
    /// </summary>
    /// <param name="site">The site whose settings are being updated.</param>
    /// <param name="settings">The Stripe settings to update.</param>
    /// <param name="context">The editor update context.</param>
    /// <returns>The display result for the Stripe settings editor, or <see langword="null"/> when unauthorized.</returns>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, StripeSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, StripePermissions.ManageStripeSettings))
        {
            return null;
        }

        var model = new StripeSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // IsLive is projected into the runtime StripeOptions, so a change to it must refresh them even when no
        // secret value changed. The checkout mode is no longer edited here: the payment step always collects
        // the card on the site, so the stored value is left as it is. A mode set by the application configuration
        // wins, so the posted value is ignored and the stored one is left as it is.
        var changed = false;

        if (!_configurationOptions.IsLive.HasValue)
        {
            changed = settings.IsLive != model.IsLive;
            settings.IsLive = model.IsLive;
        }

        // The page shows the card of one environment and hides the other, and both are posted. What was typed or chosen in
        // the hidden card is saved too. A field of it that was left as it was keeps its stored value without a word, even
        // when it can't be applied: a secret of it that was deleted since would otherwise stop the page from saving with an
        // error on a field nobody can see.
        var isLive = _configurationOptions.IsLive ?? model.IsLive;

        changed |= await UpdateEnvironmentAsync(settings, model, context, isLive, isShown: true);

        var errorCount = context.Updater.ModelState.ErrorCount;

        changed |= await UpdateEnvironmentAsync(settings, model, context, !isLive, isShown: false);

        // An error in a field of the hidden card can't be seen where it is, so the switch says where to look.
        if (context.Updater.ModelState.ErrorCount > errorCount)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.IsLive), isLive
                ? S["The test keys you changed can't be saved. Turn off 'Enable production' to see why."]
                : S["The production keys you changed can't be saved. Turn on 'Enable production' to see why."]);
        }

        // StripeOptions keeps the keys it was built with, so saving the page is also how a secret that was changed since is
        // picked up.
        if (changed ||
            !string.IsNullOrEmpty(settings.GetPrivateSecret(isLive).SecretName) ||
            !string.IsNullOrEmpty(settings.GetWebhookSecret(isLive).SecretName))
        {
            _optionsUpdateNotifier.RequestUpdate<StripeOptions>();
        }

        return await EditAsync(site, settings, context);
    }

    private async Task<bool> UpdateEnvironmentAsync(
        StripeSettings settings,
        StripeSettingsViewModel model,
        UpdateEditorContext context,
        bool isLive,
        bool isShown)
    {
        // A field of the hidden card reports its errors only when it was changed.
        ModelStateDictionary Errors(bool edited)
            => isShown || edited ? context.Updater.ModelState : new ModelStateDictionary();

        var publishable = (isLive ? model.LivePublishableKey : model.TestPublishableKey)?.Trim();

        var publishablePrefix = isLive ? "pk_live_" : "pk_test_";
        var secretPrefix = isLive ? "sk_live_" : "sk_test_";
        var storedPublishable = isLive ? settings.LivePublishableKey : settings.TestPublishableKey;

        // A value the application configuration supplies is shown read-only and wins at runtime, so whatever the form
        // posts for it (usually nothing, since a disabled field is not posted) must never replace the stored value.
        var configured = _configurationOptions.GetKeys(isLive);

        var changed = false;

        if (!configured.HasPublishableKey)
        {
            var edited = !string.Equals(storedPublishable, publishable, StringComparison.Ordinal);

            if (!string.IsNullOrEmpty(publishable) && !publishable.StartsWith(publishablePrefix, StringComparison.Ordinal))
            {
                Errors(edited).AddModelError(Prefix, isLive ? nameof(model.LivePublishableKey) : nameof(model.TestPublishableKey), S["The publishable key must start with: {0}", publishablePrefix]);
            }
            else if (edited)
            {
                if (isLive)
                {
                    settings.LivePublishableKey = publishable;
                }
                else
                {
                    settings.TestPublishableKey = publishable;
                }

                changed = true;
            }
        }

        if (!configured.HasSecretKey)
        {
            var stored = settings.GetPrivateSecret(isLive);
            var posted = isLive ? model.LivePrivateSecret : model.TestPrivateSecret;
            var secret = await ApplySecretAsync(
                Errors(IsEdited(stored, posted)),
                stored,
                posted,
                isLive ? nameof(model.LivePrivateSecret) : nameof(model.TestPrivateSecret),
                secretPrefix,
                S["The secret key must start with: {0}", secretPrefix]);

            settings.SetPrivateSecret(isLive, secret);
            changed |= secret != stored;
        }

        if (!configured.HasWebhookSecret)
        {
            var stored = settings.GetWebhookSecret(isLive);
            var posted = isLive ? model.LiveWebhookSecret : model.TestWebhookSecret;
            var webhook = await ApplySecretAsync(
                Errors(IsEdited(stored, posted)),
                stored,
                posted,
                isLive ? nameof(model.LiveWebhookSecret) : nameof(model.TestWebhookSecret),
                "whsec_",
                S["The webhook signing secret must start with: {0}", "whsec_"],
                isLive ? model.RemoveLiveWebhookSecret : model.RemoveTestWebhookSecret);

            settings.SetWebhookSecret(isLive, webhook);
            changed |= webhook != stored;
        }

        return changed;
    }

    // A key typed in and a key kept in a secret are checked the same way: Stripe gives each kind of key its own prefix, so
    // a test key, or another service's secret, is refused before it is used.
    private async Task<StoredSecret> ApplySecretAsync(
        ModelStateDictionary modelState,
        StoredSecret stored,
        SecretInputViewModel posted,
        string fieldName,
        string prefix,
        LocalizedString prefixError,
        bool remove = false)
    {
        var secret = await _serviceProvider.ApplySecretAsync(ProtectionPurpose, stored, posted, modelState, $"{Prefix}.{fieldName}", remove);

        if (remove || secret == stored)
        {
            return secret;
        }

        var value = await _serviceProvider.ReadSecretAsync(ProtectionPurpose, secret, logger: null);

        if (value?.StartsWith(prefix, StringComparison.Ordinal) == true)
        {
            return secret;
        }

        modelState.AddModelError(Prefix, fieldName, prefixError);

        return stored;
    }

    // A key typed in, or a secret other than the stored one chosen, is a change. A blank box, or the stored secret posted back
    // (or none, when it was deleted since and the list no longer holds it), is not.
    private static bool IsEdited(StoredSecret stored, SecretInputViewModel posted)
        => posted is not null &&
            (posted.Source == SecretInputSource.Secret
                ? !string.IsNullOrWhiteSpace(posted.SecretName) && !string.Equals(posted.SecretName.Trim(), stored.SecretName, StringComparison.OrdinalIgnoreCase)
                : !string.IsNullOrWhiteSpace(posted.Value));
}
