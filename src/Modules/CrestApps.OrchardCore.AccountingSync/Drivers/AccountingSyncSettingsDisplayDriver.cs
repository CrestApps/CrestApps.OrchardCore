using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.DataConnectors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.Drivers;

internal sealed class AccountingSyncSettingsDisplayDriver : SiteDisplayDriver<AccountingSyncSettings>
{
    private static readonly LocalizationSource _accountingPackageSource = LocalizationSource.Create<AccountingSyncSettingsDisplayDriver>("Accounting package");
    private static readonly LocalizationSource _whatIsSyncedSource = LocalizationSource.Create<AccountingSyncSettingsDisplayDriver>("What is synced");
    private static readonly LocalizationSource _prepaidRevenueSource = LocalizationSource.Create<AccountingSyncSettingsDisplayDriver>("Prepaid revenue");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISecretManager _secretManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly IEnumerable<IAccountingProvider> _providers;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public AccountingSyncSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        ISecretManager secretManager,
        IServiceProvider serviceProvider,
        IEnumerable<IAccountingProvider> providers,
        ILocalClock localClock,
        IStringLocalizer<AccountingSyncSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _secretManager = secretManager;
        _serviceProvider = serviceProvider;
        _providers = providers;
        _localClock = localClock;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => AccountingSyncConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, AccountingSyncSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<AccountingSyncSettingsViewModel>("AccountingSyncConnection_Edit", async model =>
                {
                    Populate(model, settings);
                    model.Providers = _providers
                        .OrderBy(provider => provider.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                        .Select(provider => new SelectListItem(provider.DisplayName, provider.Name, provider.Name == settings.ProviderName))
                        .ToList();
                    model.Secrets = await TextSecretSelectList.BuildAsync(_secretManager, null, S);

                    // The connections are a Data Connectors feature's; without it the page says how to turn it on.
                    if (_httpContextAccessor.HttpContext?.RequestServices.GetService<IDataConnectionResolver>() is { } connections)
                    {
                        model.Connections = (await connections.ListAsync([DataConnectorConstants.Connectors.HttpApi]))
                            .Select(connection => new SelectListItem(string.IsNullOrWhiteSpace(connection.DisplayText) ? connection.Name : connection.DisplayText, connection.ItemId, connection.ItemId == settings.ConnectionId))
                            .ToList();
                    }

                    if (_providers.FirstOrDefault(provider => provider.Name == settings.ProviderName) is { } chosen)
                    {
                        var request = _httpContextAccessor.HttpContext?.Request;

                        model.WebhookUrl = request is null ? null : $"{request.Scheme}://{request.Host}{request.PathBase}/{AccountingSyncConstants.WebhookRoutePrefix}/{chosen.Name}";
                        model.NotReadyReason = await chosen.GetNotReadyReasonAsync();
                    }
                })
                .Location(l => l.Zone("Content", "10").Card(_accountingPackageSource, "10"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<AccountingSyncSettingsViewModel>("AccountingSyncExport_Edit", async model =>
                {
                    Populate(model, settings);
                    model.CanPickFromPackage = await AccountingRecordSearchEndpoints.FindSearchAsync(_providers, settings) is not null;
                })
                .Location(l => l.Zone("Content", "10").Card(_whatIsSyncedSource, "20"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<AccountingSyncSettingsViewModel>("AccountingSyncDeferredRevenue_Edit", async model =>
                {
                    Populate(model, settings);
                    model.CanPickFromPackage = await AccountingRecordSearchEndpoints.FindSearchAsync(_providers, settings) is not null;
                })
                .Location(l => l.Zone("Content", "10").Card(_prepaidRevenueSource, "30"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId));

    public override async Task<IDisplayResult> UpdateAsync(ISite site, AccountingSyncSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new AccountingSyncSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var providerName = Clean(model.ProviderName);

        if (providerName is not null && !_providers.Any(provider => provider.Name == providerName))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.ProviderName), S["Choose an accounting package whose feature is on."]);
        }

        if (model.ExportPrepaidUsage && (Clean(model.DeferredRevenueAccountId) is null || Clean(model.RevenueAccountId) is null))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.DeferredRevenueAccountId), S["Enter the deferred revenue and revenue accounts to release prepaid revenue."]);
        }

        // Documents issued before the package is chosen are not sent, so turning the sync on never floods the package
        // with the past; the day can be moved back to send them.
        if (providerName is not null && model.ExportFrom is null && settings.ExportFrom is null)
        {
            model.ExportFrom = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        }

        settings.ProviderName = providerName;
        settings.ConnectionId = Clean(model.ConnectionId);
        settings.CompanyId = Clean(model.CompanyId);
        settings.RefreshTokenSecretName = Clean(model.RefreshTokenSecretName);
        (settings.WebhookKey, settings.WebhookKeySecretName) = await _serviceProvider.ApplySecretAsync(
            AccountingSyncConstants.WebhookKeyProtectionPurpose,
            new StoredSecret(settings.WebhookKey, settings.WebhookKeySecretName),
            model.WebhookKey,
            context.Updater.ModelState,
            $"{Prefix}.{nameof(model.WebhookKey)}",
            model.RemoveWebhookKey);
        settings.ExportInvoices = model.ExportInvoices;
        settings.ExportCreditNotes = model.ExportCreditNotes;
        settings.ImportPayments = model.ImportPayments;
        settings.ExportFrom = model.ExportFrom ?? settings.ExportFrom;
        settings.DefaultItemId = Clean(model.DefaultItemId);
        settings.DeferredRevenueItemId = Clean(model.DeferredRevenueItemId);
        settings.DeferredRevenueAccountId = Clean(model.DeferredRevenueAccountId);
        settings.RevenueAccountId = Clean(model.RevenueAccountId);
        settings.ExportPrepaidUsage = model.ExportPrepaidUsage;

        return Edit(site, settings, context);
    }

    private static void Populate(AccountingSyncSettingsViewModel model, AccountingSyncSettings settings)
    {
        var webhookKey = new StoredSecret(settings.WebhookKey, settings.WebhookKeySecretName);

        model.ProviderName = settings.ProviderName;
        model.ConnectionId = settings.ConnectionId;
        model.CompanyId = settings.CompanyId;
        model.RefreshTokenSecretName = settings.RefreshTokenSecretName;
        model.WebhookKey = webhookKey.ToInput();
        model.HasWebhookKey = webhookKey.IsSet;
        model.ExportInvoices = settings.ExportInvoices;
        model.ExportCreditNotes = settings.ExportCreditNotes;
        model.ImportPayments = settings.ImportPayments;
        model.ExportFrom = settings.ExportFrom;
        model.DefaultItemId = settings.DefaultItemId;
        model.DeferredRevenueItemId = settings.DeferredRevenueItemId;
        model.DeferredRevenueAccountId = settings.DeferredRevenueAccountId;
        model.RevenueAccountId = settings.RevenueAccountId;
        model.ExportPrepaidUsage = settings.ExportPrepaidUsage;
    }

    private async Task<bool> AuthorizeAsync()
        => await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AccountingSyncPermissions.ManageIntegrations);

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
