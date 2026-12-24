using System.Globalization;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists.Models;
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

namespace CrestApps.OrchardCore.MailingLists.Drivers;

/// <summary>
/// The e-mail template cards of <b>Settings &gt; Mailing Lists</b>: the layout and the site's own template of the
/// confirmation, welcome and claim e-mails (a card each), through the shared templated e-mail editor.
/// </summary>
internal sealed class MailingListEmailSettingsDisplayDriver : SiteDisplayDriver<MailingListEmailSettings>
{
    private static readonly LocalizationSource _eMailLayoutSource = LocalizationSource.Create<MailingListEmailSettingsDisplayDriver>("E-mail layout");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly TemplatedEmailOptions _emailOptions;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    public MailingListEmailSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IOptions<TemplatedEmailOptions> emailOptions,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<MailingListEmailSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _emailOptions = emailOptions.Value;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => MailingListsConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, MailingListEmailSettings settings, BuildEditorContext context)
    {
        var kinds = _emailOptions.GetKinds(MailingListsConstants.EmailGroup).ToList();

        void Fill(TemplatedEmailTemplatesEditorViewModel model, int index)
        {
            TemplatedEmailTemplatesEditor.Build(model, kinds, settings.Templates, settings.Layout, _localizerFactory);
            model.Index = index;
        }

        // The layout is one card and each kind of e-mail its own, so the templates are not frames inside a card.
        var results = new List<IDisplayResult>
        {
            Initialize<TemplatedEmailTemplatesEditorViewModel>(TemplatedEmailTemplatesEditor.LayoutShapeType, model =>
            {
                Fill(model, 0);
                model.Introduction =S["Write the e-mails people get when they sign up to a mailing list. In each, {{ Content }} is the e-mail as the site would send it and {{ Subject }} its subject; {{ List.Name }}, {{ List.Description }}, {{ Member.Name }}, {{ Member.Email }}, {{ Links.Verify }} and {{ Links.Unsubscribe }} describe the sign-up, and {{ Values.Name }} and {{ Blocks }} (each with Title, Highlight, Text, Until, LinkText and LinkUrl) what other features add, such as a welcome offer; each feature's documentation names its values. Dates show in the site's time zone. Keep the unsubscribe link in every template. An e-mail whose template can't render is sent as built."];
            }).Location(l => l.Zone("Content", "5").Card(_eMailLayoutSource, "10"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MailingListsPermissions.ManageMailingListSettings))
            .OnGroup(SettingsGroupId),
        };

        for (var i = 0; i < kinds.Count; i++)
        {
            var index = i;
            var title = _localizerFactory.Localize(kinds[i].Title).Value;

            results.Add(Initialize<TemplatedEmailTemplatesEditorViewModel>(TemplatedEmailTemplatesEditor.TemplateShapeType, model => Fill(model, index))
                .Differentiator(kinds[i].Name)
                .Location(l => l.Zone("Content", "5").Card(title, (11 + index).ToString(CultureInfo.InvariantCulture)))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MailingListsPermissions.ManageMailingListSettings))
                .OnGroup(SettingsGroupId));
        }

        return Combine(results.ToArray());
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, MailingListEmailSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MailingListsPermissions.ManageMailingListSettings))
        {
            return null;
        }

        var model = new TemplatedEmailTemplatesEditorViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var edit = TemplatedEmailTemplatesEditor.Apply(model, _emailOptions.GetKinds(MailingListsConstants.EmailGroup), settings.Templates);

        foreach (var (field, error) in edit.Errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, S["The Liquid can't be used: {0}", error]);
        }

        settings.Layout = edit.Layout;
        settings.Templates = edit.Templates;

        return Edit(site, settings, context);
    }
}
