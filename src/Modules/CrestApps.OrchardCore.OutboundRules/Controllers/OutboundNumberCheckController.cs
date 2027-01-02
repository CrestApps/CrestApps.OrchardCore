using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.OutboundRules.Controllers;

/// <summary>
/// Answers whether a number could be contacted now, and when it could be. Nobody is contacted, and nothing is kept.
/// </summary>
[Admin]
public sealed class OutboundNumberCheckController : Controller
{
    private readonly OutboundRuleNames _names;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundNumberCheckController"/> class.
    /// </summary>
    /// <param name="names">The names of the parts of a decision.</param>
    /// <param name="phoneNumbers">The phone number service.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundNumberCheckController(
        OutboundRuleNames names,
        IPhoneNumberService phoneNumbers,
        IAuthorizationService authorizationService,
        IStringLocalizer<OutboundNumberCheckController> stringLocalizer)
    {
        _names = names;
        _phoneNumbers = phoneNumbers;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the form.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    [Admin("outbound-rules/check", "OutboundNumberCheck")]
    public async Task<IActionResult> Index(
        [FromServices] IDisplayManager<OutboundNumberCheckViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        var model = new OutboundNumberCheckViewModel
        {
            Purpose = ConsentPurposes.Marketing,
        };
        Populate(model);
        model.Editor = await displayManager.BuildEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Checks a number. It is posted, so the number is in no address and no log.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="check">The check.</param>
    /// <param name="describer">Says in words why a contact would be refused.</param>
    /// <param name="factTexts">Says in words what was known.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [Admin("outbound-rules/check", "OutboundNumberCheck")]
    public async Task<IActionResult> IndexPost(
        [FromServices] IDisplayManager<OutboundNumberCheckViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] OutboundNumberCheck check,
        [FromServices] IOutboundDecisionDescriber describer,
        [FromServices] OutboundFactTexts factTexts)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        var model = new OutboundNumberCheckViewModel();
        Populate(model);
        model.Editor = await displayManager.UpdateEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        var number = Read(model.Number);
        var callerId = Read(model.CallerId);

        if (!number.HasValue)
        {
            ModelState.AddModelError(nameof(model.Number), S["Enter a phone number. Start it with + and the country code when it isn't from the United States or Canada."]);
        }

        if (!callerId.HasValue && !string.IsNullOrWhiteSpace(model.CallerId))
        {
            ModelState.AddModelError(nameof(model.CallerId), S["This isn't a phone number. Leave it empty when you don't know it."]);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var isText = model.Way is OutboundContactWay.TextByPerson or OutboundContactWay.AutomatedText;
        var result = await check.CheckAsync(new OutboundNumberCheckRequest
        {
            Number = number,
            CallerId = callerId,
            Channel = isText ? ConsentChannels.Sms : ConsentChannels.Phone,
            Purpose = model.Purpose,
            Technology = model.Way switch
            {
                OutboundContactWay.CallByDialer => OutboundTechnology.AutomatedDialing,
                OutboundContactWay.CallByAI => OutboundTechnology.AutomatedDialing | OutboundTechnology.ArtificialVoice | OutboundTechnology.AIConversation,
                OutboundContactWay.AutomatedText => OutboundTechnology.AutomatedDialing,
                _ => OutboundTechnology.HumanDialed,
            },
        }, HttpContext.RequestAborted);

        model.Answer = new OutboundNumberAnswerViewModel
        {
            Number = _names.DescribeNumber(number),
            Reason = result.Decision.IsAllowed ? null : describer.DescribeReason(result.Decision.ReasonCode),
            FirstAllowedUtc = result.FirstAllowedUtc,
            TimeZoneIds = OutboundContactTimes.GetTimeZoneIds(result.Decision.Facts),
            Results = new OutboundDecisionResultsViewModel
            {
                Decision = result.Decision,
                Facts = await factTexts.DescribeAsync(result.Decision.Facts),
            },
        };

        return View(model);
    }

    private PhoneNumber Read(string text)
        => PhoneNumber.TryFromE164(PhoneNumberNormalization.ToE164OrTrimmed(text, _phoneNumbers, OutboundRulesConstants.DefaultCountry), out var number)
            ? number
            : default;

    private void Populate(OutboundNumberCheckViewModel model)
    {
        model.Ways =
        [
            new SelectListItem(S["A person calls"], nameof(OutboundContactWay.CallByPerson)),
            new SelectListItem(S["The dialer calls for an agent"], nameof(OutboundContactWay.CallByDialer)),
            new SelectListItem(S["The AI agent calls"], nameof(OutboundContactWay.CallByAI)),
            new SelectListItem(S["A person writes a text"], nameof(OutboundContactWay.TextByPerson)),
            new SelectListItem(S["A text is sent automatically"], nameof(OutboundContactWay.AutomatedText)),
        ];
        model.Purposes = [.. OutboundPurposes.Choosable.Select(purpose => new SelectListItem(_names.DescribePurpose(purpose), purpose))];
    }
}
