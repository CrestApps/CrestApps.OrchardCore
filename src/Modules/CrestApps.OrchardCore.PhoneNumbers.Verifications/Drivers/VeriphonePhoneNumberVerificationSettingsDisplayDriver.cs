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
/// Site settings display driver for the Veriphone provider connection. Rendered as a
/// dedicated tab within the Phone Number Verifications settings group.
/// </summary>
public sealed class VeriphonePhoneNumberVerificationSettingsDisplayDriver : SiteDisplayDriver<VeriphonePhoneNumberVerificationSettings>
{
    private static readonly LocalizationSource _veriphoneSource = LocalizationSource.Create<VeriphonePhoneNumberVerificationSettingsDisplayDriver>("Veriphone");
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<VeriphonePhoneNumberVerificationSettingsDisplayDriver>("Connection");

    private const string ProtectorPurpose = "PhoneNumberVerifications.Veriphone";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="VeriphonePhoneNumberVerificationSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="notifier">The notifier used to surface admin messages.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public VeriphonePhoneNumberVerificationSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        INotifier notifier,
        IStringLocalizer<VeriphonePhoneNumberVerificationSettingsDisplayDriver> stringLocalizer,
        IHtmlLocalizer<VeriphonePhoneNumberVerificationSettingsDisplayDriver> htmlLocalizer)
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
    public override IDisplayResult Edit(ISite site, VeriphonePhoneNumberVerificationSettings settings, BuildEditorContext context)
    {
        return Initialize<VeriphonePhoneNumberVerificationSettingsViewModel>("VeriphonePhoneNumberVerificationSettings_Edit", viewModel =>
        {
            viewModel.IsEnabled = settings.IsEnabled;
            viewModel.ApiKey = settings.StoredApiKey.ToInput();
            viewModel.HasApiKey = settings.StoredApiKey.IsSet;
        }).Location(l => l.Zone("Content", "6").Tab(_veriphoneSource, "6").Card(_connectionSource, "10"))
        .OnGroup(SettingsGroupId)
        .RenderWhen(() => _authorizationService.AuthorizeAsync(
            _httpContextAccessor.HttpContext?.User,
            PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, VeriphonePhoneNumberVerificationSettings settings, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, PhoneNumberVerificationsPermissions.ManagePhoneNumberVerificationSettings))
        {
            return null;
        }

        var viewModel = new VeriphonePhoneNumberVerificationSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(viewModel, Prefix);

        if (viewModel.IsEnabled)
        {
            settings.IsEnabled = true;

            (settings.ProtectedApiKey, settings.ApiKeySecretName) = await _serviceProvider.ApplySecretAsync(ProtectorPurpose, settings.StoredApiKey, viewModel.ApiKey, context.Updater.ModelState, $"{Prefix}.{nameof(viewModel.ApiKey)}");

            if (!settings.StoredApiKey.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(viewModel.ApiKey), S["An API key is required to call the Veriphone API."]);
            }
        }
        else
        {
            await DisableProviderAsync(site, settings);
        }

        return Edit(site, settings, context);
    }

    private async Task DisableProviderAsync(ISite site, VeriphonePhoneNumberVerificationSettings settings)
    {
        if (settings.IsEnabled)
        {
            var mainSettings = site.GetOrCreate<PhoneNumberVerificationsSettings>();

            if (string.Equals(mainSettings.SelectedProvider, PhoneNumberVerificationsConstants.Providers.Veriphone, StringComparison.OrdinalIgnoreCase))
            {
                mainSettings.SelectedProvider = null;
                site.Put(mainSettings);

                await _notifier.WarningAsync(H["The Veriphone provider was the default provider. The default provider has been cleared until you select a new one."]);
            }
        }

        settings.IsEnabled = false;
    }
}
