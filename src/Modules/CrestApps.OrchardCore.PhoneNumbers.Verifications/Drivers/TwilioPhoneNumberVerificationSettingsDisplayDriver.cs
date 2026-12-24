using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.PhoneNumbers.Core;
using CrestApps.OrchardCore.PhoneNumbers.Core.Models;
using CrestApps.OrchardCore.PhoneNumbers.Core.Permissions;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.Models;
using CrestApps.OrchardCore.PhoneNumbers.Verifications.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PhoneNumbers.Verifications.Drivers;

/// <summary>
/// Site settings display driver for the Twilio Lookup provider connection. Rendered as a
/// dedicated tab within the Phone Number Verifications settings group.
/// </summary>
public sealed class TwilioPhoneNumberVerificationSettingsDisplayDriver : SiteDisplayDriver<TwilioPhoneNumberVerificationSettings>
{
    private static readonly LocalizationSource _twilioSource = LocalizationSource.Create<TwilioPhoneNumberVerificationSettingsDisplayDriver>("Twilio");
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<TwilioPhoneNumberVerificationSettingsDisplayDriver>("Connection");

    private const string ProtectorPurpose = "PhoneNumberVerifications.Twilio";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="TwilioPhoneNumberVerificationSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="notifier">The notifier used to surface admin messages.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public TwilioPhoneNumberVerificationSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        INotifier notifier,
        IStringLocalizer<TwilioPhoneNumberVerificationSettingsDisplayDriver> stringLocalizer,
        IHtmlLocalizer<TwilioPhoneNumberVerificationSettingsDisplayDriver> htmlLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _notifier = notifier;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    protected override string SettingsGroupId
        => PhoneNumberVerificationsConstants.SettingsGroupIds.Verifications;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, TwilioPhoneNumberVerificationSettings settings, BuildEditorContext context)
    {
        return Initialize<TwilioPhoneNumberVerificationSettingsViewModel>("TwilioPhoneNumberVerificationSettings_Edit", viewModel =>
        {
            viewModel.IsEnabled = settings.IsEnabled;
            viewModel.AuthenticationType = settings.AuthenticationType;
            viewModel.ApiKeySid = settings.ApiKeySid;
            viewModel.AccountSid = settings.AccountSid;
            viewModel.CountryCode = settings.CountryCode;
            viewModel.Fields = settings.Fields;
            viewModel.ApiKeySecret = settings.StoredApiKeySecret.ToInput();
            viewModel.HasApiKeySecret = settings.StoredApiKeySecret.IsSet;
            viewModel.AuthToken = settings.StoredAuthToken.ToInput();
            viewModel.HasAuthToken = settings.StoredAuthToken.IsSet;
        }).Location(l => l.Zone("Content", "7").Tab(_twilioSource, "7").Card(_connectionSource, "10"))
        .OnGroup(SettingsGroupId)
        .RenderWhen(() => _authorizationService.AuthorizeAsync(
            _httpContextAccessor.HttpContext?.User,
            PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, TwilioPhoneNumberVerificationSettings settings, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings))
        {
            return null;
        }

        var viewModel = new TwilioPhoneNumberVerificationSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(viewModel, Prefix);

        settings.AuthenticationType = viewModel.AuthenticationType;
        settings.ApiKeySid = viewModel.ApiKeySid?.Trim();
        settings.AccountSid = viewModel.AccountSid?.Trim();
        settings.CountryCode = viewModel.CountryCode?.Trim();
        settings.Fields = viewModel.Fields?.Trim();

        if (viewModel.IsEnabled)
        {
            settings.IsEnabled = true;

            // Only the credential of the chosen authentication type is on screen.
            if (settings.AuthenticationType == TwilioPhoneNumberVerificationAuthenticationType.ApiKey)
            {
                (settings.ProtectedApiKeySecret, settings.ApiKeySecretSecretName) = await _serviceProvider.ApplySecretAsync(ProtectorPurpose, settings.StoredApiKeySecret, viewModel.ApiKeySecret, context.Updater.ModelState, $"{Prefix}.{nameof(viewModel.ApiKeySecret)}");
            }
            else
            {
                (settings.ProtectedAuthToken, settings.AuthTokenSecretName) = await _serviceProvider.ApplySecretAsync(ProtectorPurpose, settings.StoredAuthToken, viewModel.AuthToken, context.Updater.ModelState, $"{Prefix}.{nameof(viewModel.AuthToken)}");
            }

            ValidateSettings(settings, viewModel, context);
        }
        else
        {
            await DisableProviderAsync(site, settings);
        }

        return Edit(site, settings, context);
    }

    private async Task DisableProviderAsync(ISite site, TwilioPhoneNumberVerificationSettings settings)
    {
        if (settings.IsEnabled)
        {
            var mainSettings = site.GetOrCreate<PhoneNumberVerificationsSettings>();

            if (string.Equals(mainSettings.SelectedProvider, PhoneNumberVerificationsConstants.Providers.Twilio, StringComparison.OrdinalIgnoreCase))
            {
                mainSettings.SelectedProvider = null;
                site.Put(mainSettings);

                await _notifier.WarningAsync(H["The Twilio provider was the default provider. The default provider has been cleared until you select a new one."]);
            }
        }

        settings.IsEnabled = false;
    }

    private void ValidateSettings(
        TwilioPhoneNumberVerificationSettings settings,
        TwilioPhoneNumberVerificationSettingsViewModel viewModel,
        UpdateEditorContext context)
    {
        if (settings.AuthenticationType == TwilioPhoneNumberVerificationAuthenticationType.ApiKey)
        {
            if (string.IsNullOrWhiteSpace(settings.ApiKeySid))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.ApiKeySid), S["An API key SID is required when using API key authentication."]);
            }

            if (!settings.StoredApiKeySecret.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.ApiKeySecret), S["An API key secret is required when using API key authentication."]);
            }
        }

        if (settings.AuthenticationType == TwilioPhoneNumberVerificationAuthenticationType.AccountCredentials)
        {
            if (string.IsNullOrWhiteSpace(settings.AccountSid))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.AccountSid), S["An account SID is required when using account credential authentication."]);
            }

            if (!settings.StoredAuthToken.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.AuthToken), S["An auth token is required when using account credential authentication."]);
            }
        }
    }
}
