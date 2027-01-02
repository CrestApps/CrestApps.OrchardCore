using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.ViewModels;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Liquid;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Workflows;

/// <summary>
/// Edits the Send Text Message workflow task.
/// </summary>
public sealed class SendTextMessageTaskDisplayDriver : ActivityDisplayDriver<SendTextMessageTask, SendTextMessageTaskViewModel>
{
    private readonly ILiquidTemplateManager _liquidTemplateManager;
    private readonly OutboundPurposeClaims _purposeClaims;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SendTextMessageTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="liquidTemplateManager">The Liquid template manager, to validate the expressions.</param>
    /// <param name="purposeClaims">What a person may say a text is for.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SendTextMessageTaskDisplayDriver(
        ILiquidTemplateManager liquidTemplateManager,
        OutboundPurposeClaims purposeClaims,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<SendTextMessageTaskDisplayDriver> stringLocalizer)
    {
        _liquidTemplateManager = liquidTemplateManager;
        _purposeClaims = purposeClaims;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(SendTextMessageTask activity, BuildEditorContext context)
        => Combine(
            Initialize<SendTextMessageTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
                .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.Settings, "10")),
            Initialize<OutboundPurposeViewModel>("OutboundPurpose_Edit", async model =>
                await _purposeClaims.PopulateAsync(model, _httpContextAccessor.HttpContext?.User, activity.ContactPurpose, S["As the campaign says, or marketing without one"]))
                .Location(l => l.Zone("Content", "2").Card(CommonLocalizationSources.Settings, "10")));

    /// <inheritdoc/>
    protected override void EditActivity(SendTextMessageTask activity, SendTextMessageTaskViewModel model)
    {
        model.From = activity.From;
        model.To = activity.To;
        model.Body = activity.Body;
        model.UserName = activity.UserName;
        model.Campaign = activity.Campaign;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(SendTextMessageTask activity, UpdateEditorContext context)
    {
        var model = new SendTextMessageTaskViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        Require(model.From, nameof(model.From), S["The 'From' number is required."], context);
        Require(model.To, nameof(model.To), S["The 'To' number is required."], context);
        Require(model.Body, nameof(model.Body), S["The message is required."], context);

        if (!string.IsNullOrWhiteSpace(model.UserName) && !_liquidTemplateManager.Validate(model.UserName, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.UserName), S["The 'Agent' expression is invalid."]);
        }

        if (!string.IsNullOrWhiteSpace(model.Campaign) && !_liquidTemplateManager.Validate(model.Campaign, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Campaign), S["The campaign expression is invalid."]);
        }

        activity.From = model.From?.Trim();
        activity.To = model.To?.Trim();
        activity.Body = model.Body;
        activity.UserName = model.UserName?.Trim();
        activity.Campaign = string.IsNullOrWhiteSpace(model.Campaign) ? null : model.Campaign.Trim();

        await UpdatePurposeAsync(activity, context);

        return Edit(activity, context);
    }

    private async Task UpdatePurposeAsync(SendTextMessageTask activity, UpdateEditorContext context)
    {
        var model = new OutboundPurposeViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix, field => field.ContactPurpose);

        var claim = await _purposeClaims.ClaimAsync(
            _httpContextAccessor.HttpContext?.User,
            model.ContactPurpose,
            new OutboundPurposeClaim(activity.ContactPurpose, activity.ContactPurposeSetBy, activity.ContactPurposeSetUtc));

        if (claim is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ContactPurpose), S["You can't choose this purpose. Only people who can manage the outbound rules can choose something else than marketing."]);

            return;
        }

        // Marketing is kept as a choice of its own here: it is stricter than what the campaign may say.
        activity.ContactPurpose = string.Equals(model.ContactPurpose, ConsentPurposes.Marketing, StringComparison.OrdinalIgnoreCase)
            ? ConsentPurposes.Marketing
            : claim.Purpose;
        activity.ContactPurposeSetBy = claim.SetBy;
        activity.ContactPurposeSetUtc = claim.SetUtc;
    }

    private void Require(string value, string member, LocalizedString message, UpdateEditorContext context)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            context.Updater.ModelState.AddModelError(Prefix, member, message);
        }
        else if (!_liquidTemplateManager.Validate(value, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, member, S["The expression is invalid."]);
        }
    }
}
