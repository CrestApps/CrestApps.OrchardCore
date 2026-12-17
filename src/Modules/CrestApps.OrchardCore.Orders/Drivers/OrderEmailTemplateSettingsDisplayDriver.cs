using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Orders.Core;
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

namespace CrestApps.OrchardCore.Orders.Drivers;

/// <summary>
/// Settings › Commerce › Emails: the store's own templates of its emails, of every kind a feature registers, and a
/// layout around them.
/// </summary>
public sealed class OrderEmailTemplateSettingsDisplayDriver : SiteDisplayDriver<OrderEmailTemplateSettings>
{
    private static readonly LocalizationSource _layoutSource = LocalizationSource.Create<OrderEmailTemplateSettingsDisplayDriver>("Layout");
    private static readonly LocalizationSource _emailTemplatesSource = LocalizationSource.Create<OrderEmailTemplateSettingsDisplayDriver>("Email templates");

    public const string GroupId = "order-emails";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IOptions<CommerceEmailOptions> _emailOptions;
    private readonly IStringLocalizerFactory _stringLocalizerFactory;

    internal readonly IStringLocalizer S;

    public OrderEmailTemplateSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IOptions<CommerceEmailOptions> emailOptions,
        IStringLocalizerFactory stringLocalizerFactory,
        IStringLocalizer<OrderEmailTemplateSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _emailOptions = emailOptions;
        _stringLocalizerFactory = stringLocalizerFactory;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => GroupId;

    public override IDisplayResult Edit(ISite site, OrderEmailTemplateSettings settings, BuildEditorContext context)
    {
        ShapeResult Card(string shapeType, string position, LocalizationSource card, string cardPosition)
            => Initialize<OrderEmailTemplateSettingsViewModel>(shapeType, model =>
            {
                model.Layout = settings.Layout;
                model.Templates = [.. _emailOptions.Value.Kinds.Select(kind =>
                {
                    var entry = settings.Templates.TryGetValue(kind.Name, out var template)
                        ? new OrderEmailTemplateViewModel { Kind = kind.Name, IsEnabled = template.IsEnabled, Subject = template.Subject, Body = template.Body }
                        : new OrderEmailTemplateViewModel { Kind = kind.Name, Body = "{{ Content }}" };

                    entry.Title = _stringLocalizerFactory.Localize(kind.Title);
                    entry.Values = kind.Values is null ? null : _stringLocalizerFactory.Localize(kind.Values);

                    return entry;
                })];
            }).Location(l => l.Zone("Content", position).Card(card, cardPosition))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, OrderPermissions.ManageOrders))
            .OnGroup(SettingsGroupId);

        return Combine(
            Card("OrderEmailTemplateSettingsLayout_Edit", "1", _layoutSource, "10"),
            Card("OrderEmailTemplateSettingsTemplates_Edit", "1.1", _emailTemplatesSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, OrderEmailTemplateSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, OrderPermissions.ManageOrders))
        {
            return null;
        }

        var model = new OrderEmailTemplateSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A template that doesn't parse is refused, so a typo is found here and not when an order is paid.
        foreach (var (field, liquid) in (model.Templates ?? []).SelectMany((template, index) => new[]
        {
            ($"Templates[{index}].Subject", template.Subject),
            ($"Templates[{index}].Body", template.Body),
        }).Append((nameof(model.Layout), model.Layout)))
        {
            // Checked with the same restricted Liquid the emails render with.
            if (!string.IsNullOrWhiteSpace(liquid) && !LiquidTemplatedEmailTemplates.TryValidate(liquid, out var error))
            {
                context.Updater.ModelState.AddModelError(Prefix, field, S["The Liquid doesn't parse: {0}", error]);
            }
        }

        var options = _emailOptions.Value;

        // A template of a kind no feature registers now, such as one whose feature is off, is kept as it was.
        var templates = settings.Templates
            .Where(pair => !options.HasKind(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        foreach (var template in (model.Templates ?? []).Where(template => options.HasKind(template.Kind)))
        {
            templates[template.Kind] = new CommerceEmailTemplate
            {
                IsEnabled = template.IsEnabled,
                Subject = string.IsNullOrWhiteSpace(template.Subject) ? null : template.Subject.Trim(),
                Body = string.IsNullOrWhiteSpace(template.Body) ? null : template.Body,
            };
        }

        settings.Layout = string.IsNullOrWhiteSpace(model.Layout) ? null : model.Layout;
        settings.Templates = templates;

        return Edit(site, settings, context);
    }
}

public class OrderEmailTemplateSettingsViewModel
{
    public string Layout { get; set; }

    public List<OrderEmailTemplateViewModel> Templates { get; set; } = [];
}

public class OrderEmailTemplateViewModel
{
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the kind's title, shown on the page and not posted back.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what the email's own values are, shown on the page and not posted back.
    /// </summary>
    public string Values { get; set; }

    public bool IsEnabled { get; set; }

    public string Subject { get; set; }

    public string Body { get; set; }
}
