using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Drivers;

/// <summary>
/// <b>Settings</b> → <b>Payment authorizations</b>: the texts payers sign, with a version that goes up each time a text
/// changes, what the texts say about the business, and how long authorizations are kept.
/// </summary>
internal sealed class PaymentAuthorizationSettingsDisplayDriver : SiteDisplayDriver<PaymentAuthorizationSettings>
{
    private const int MaxCompanyNameLength = 255;
    private const int MaxInstructionsLength = 1_000;

    private static readonly LocalizationSource _textsSource = LocalizationSource.Create<PaymentAuthorizationSettingsDisplayDriver>("Texts payers sign");
    private static readonly LocalizationSource _businessSource = LocalizationSource.Create<PaymentAuthorizationSettingsDisplayDriver>("What the texts say");
    private static readonly LocalizationSource _retentionSource = LocalizationSource.Create<PaymentAuthorizationSettingsDisplayDriver>("How long they are kept");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IPaymentAuthorizationTextService _texts;
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly PaymentAuthorizationRailOptions _rails;

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IPaymentAuthorizationTextService texts,
        PaymentAuthorizationDescriptions descriptions,
        IOptions<PaymentAuthorizationRailOptions> rails,
        IStringLocalizer<PaymentAuthorizationSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _texts = texts;
        _descriptions = descriptions;
        _rails = rails.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => PaymentAuthorizationsConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, PaymentAuthorizationSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<PaymentAuthorizationSettingsViewModel>("PaymentAuthorizationSettingsTexts_Edit", model => model.Templates = GetTemplates(settings))
                .Location(l => l.Zone("Content", "1").Card(_textsSource, "1"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId),
            Initialize<PaymentAuthorizationSettingsViewModel>("PaymentAuthorizationSettingsBusiness_Edit", model =>
            {
                model.CompanyName = settings.CompanyName;
                model.SiteName = site.SiteName;
                model.RevocationInstructions = settings.RevocationInstructions;
            })
                .Location(l => l.Zone("Content", "2").Card(_businessSource, "2"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId),
            Initialize<PaymentAuthorizationSettingsViewModel>("PaymentAuthorizationSettingsRetention_Edit", model => model.RetentionYears = settings.RetentionYears)
                .Location(l => l.Zone("Content", "3").Card(_retentionSource, "3"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, PaymentAuthorizationSettings settings, UpdateEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        var model = new PaymentAuthorizationSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        for (var i = 0; i < model.Templates.Count; i++)
        {
            var template = model.Templates[i];

            if (string.IsNullOrEmpty(template?.Rail) || !_rails.Rails.ContainsKey(template.Rail))
            {
                continue;
            }

            if (_texts.TryValidate(template.Text, out var error))
            {
                _texts.SetTemplate(settings, template.Rail, template.Text);
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix, $"{nameof(model.Templates)}[{i}].{nameof(template.Text)}", S["The text for {0} can't be used: {1}", _descriptions.GetRail(template.Rail), error]);
            }
        }

        if (model.CompanyName?.Length > MaxCompanyNameLength)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.CompanyName), S["The name can't be longer than {0} characters.", MaxCompanyNameLength]);
        }
        else
        {
            settings.CompanyName = string.IsNullOrWhiteSpace(model.CompanyName) ? null : model.CompanyName.Trim();
        }

        if (model.RevocationInstructions?.Length > MaxInstructionsLength)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.RevocationInstructions), S["The instructions can't be longer than {0} characters.", MaxInstructionsLength]);
        }
        else
        {
            settings.RevocationInstructions = string.IsNullOrWhiteSpace(model.RevocationInstructions) ? null : model.RevocationInstructions.Trim();
        }

        if (model.RetentionYears is < 1 or > PaymentAuthorizationSettings.MaxRetentionYears)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.RetentionYears), S["Keep authorizations between 1 and {0} years.", PaymentAuthorizationSettings.MaxRetentionYears]);
        }
        else
        {
            settings.RetentionYears = model.RetentionYears;
        }

        return Edit(site, settings, context);
    }

    private List<PaymentAuthorizationTemplateViewModel> GetTemplates(PaymentAuthorizationSettings settings)
    {
        var templates = new List<PaymentAuthorizationTemplateViewModel>();

        foreach (var (key, name) in _descriptions.GetRails())
        {
            var own = settings.Templates?.TryGetValue(key, out var found) == true ? found : null;

            templates.Add(new PaymentAuthorizationTemplateViewModel
            {
                Rail = key,
                Name = name,
                Text = own?.Text,
                Version = own?.Version ?? 0,
                DefaultText = _rails.Rails[key].DefaultText,
            });
        }

        return templates;
    }

    private Task<bool> CanManageAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations);
}
