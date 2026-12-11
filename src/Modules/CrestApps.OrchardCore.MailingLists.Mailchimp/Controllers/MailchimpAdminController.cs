using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.Controllers;

/// <summary>
/// The Mailchimp actions of the settings page and of a list's Mailchimp card: test the connection, create the welcome
/// offer merge field, and register the list's webhook. Each runs on the saved settings through
/// <see cref="MailchimpAdminService"/> and comes back to its page.
/// </summary>
[Admin]
public sealed class MailchimpAdminController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly MailchimpAdminService _mailchimp;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailchimpAdminController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="mailchimp">The Mailchimp admin actions.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public MailchimpAdminController(
        IAuthorizationService authorizationService,
        MailchimpAdminService mailchimp,
        INotifier notifier,
        IHtmlLocalizer<MailchimpAdminController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _mailchimp = mailchimp;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Asks Mailchimp to answer with the saved settings (<c>GET /ping</c>) and says whether it did.
    /// </summary>
    [HttpPost]
    [Admin("mailing-lists/mailchimp/test", "MailchimpTestConnection")]
    public async Task<IActionResult> TestConnection()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingListSettings))
        {
            return Forbid();
        }

        var result = await _mailchimp.TestConnectionAsync(HttpContext.RequestAborted);

        switch (result.Outcome)
        {
            case MailchimpAdminOutcome.Succeeded:
                await _notifier.SuccessAsync(H["Mailchimp answered at {0}: the settings work.", result.Host]);
                break;

            case MailchimpAdminOutcome.Refused:
                await _notifier.ErrorAsync(H["Mailchimp refused the API key ({0} {1}). Check the secret and the server prefix.", (int)result.StatusCode, result.Title]);
                break;

            case MailchimpAdminOutcome.Unreachable:
                await _notifier.ErrorAsync(H["Mailchimp could not be reached from this server at {0}.", result.Host]);
                break;

            default:
                await _notifier.ErrorAsync(H["Mailchimp is not set up: choose a secret that exists and holds the Mailchimp API key."]);
                break;
        }

        return RedirectToAction("Index", "Admin", new { area = "OrchardCore.Settings", groupId = MailingListsConstants.SettingsGroupId });
    }

    /// <summary>
    /// Adds the merge field (a text field) a member profile field is sent to, to the list's audience, unless the audience
    /// has it already.
    /// </summary>
    /// <param name="listId">The list's id.</param>
    /// <param name="field">The profile field's name.</param>
    /// <param name="returnUrl">The page to come back to.</param>
    [HttpPost]
    [Admin("mailing-lists/mailchimp/{listId}/merge-field", "MailchimpCreateMergeField")]
    public async Task<IActionResult> CreateMergeField(string listId, string field, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingLists))
        {
            return Forbid();
        }

        var result = await _mailchimp.CreateMergeFieldAsync(listId, field, HttpContext.RequestAborted);

        switch (result.Outcome)
        {
            case MailchimpAdminOutcome.Succeeded:
                await _notifier.SuccessAsync(H["The {0} merge field was added to the audience.", result.MergeTag]);
                break;

            case MailchimpAdminOutcome.AlreadyDone:
                await _notifier.InformationAsync(H["The audience already has the {0} merge field.", result.MergeTag]);
                break;

            case MailchimpAdminOutcome.InvalidMergeTag:
                await _notifier.ErrorAsync(H["Enter a valid merge field for this field and save the list first."]);
                break;

            case MailchimpAdminOutcome.Refused:
                await _notifier.ErrorAsync(H["Mailchimp refused to add the merge field ({0} {1}). {2}", (int)result.StatusCode, result.Title, result.Detail ?? string.Empty]);
                break;

            case MailchimpAdminOutcome.Unreachable:
                await _notifier.ErrorAsync(H["Mailchimp could not be reached from this server."]);
                break;

            default:
                await NotifyListProblemAsync(result);
                break;
        }

        return RedirectBack(listId, returnUrl);
    }

    /// <summary>
    /// Registers the list's webhook on its audience, at <c>mailing-lists/mailchimp/webhooks/{listId}/{secret}</c> with a
    /// new random secret, after deleting the webhook registered before. Keeps the webhook's id and its secrets,
    /// protected with the tenant's data protection keys.
    /// </summary>
    /// <param name="listId">The list's id.</param>
    /// <param name="returnUrl">The page to come back to.</param>
    [HttpPost]
    [Admin("mailing-lists/mailchimp/{listId}/webhook", "MailchimpRegisterWebhook")]
    public async Task<IActionResult> RegisterWebhook(string listId, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MailingListsPermissions.ManageMailingLists))
        {
            return Forbid();
        }

        var result = await _mailchimp.RegisterWebhookAsync(listId, HttpContext.RequestAborted);

        switch (result.Outcome)
        {
            case MailchimpAdminOutcome.Succeeded when result.WebhookSigned:
                await _notifier.SuccessAsync(H["The webhook is registered, and the site checks the signature of each of its requests."]);
                break;

            case MailchimpAdminOutcome.Succeeded:
                await _notifier.SuccessAsync(H["The webhook is registered. Mailchimp returned no signing secret, so requests are checked by the secret in the webhook's address."]);
                break;

            case MailchimpAdminOutcome.NoSiteUrl:
                await _notifier.ErrorAsync(H["The webhook address could not be built. Set the site's base URL under Settings > General."]);
                break;

            case MailchimpAdminOutcome.Refused:
                await _notifier.ErrorAsync(H["Mailchimp refused the webhook ({0} {1}). {2} Mailchimp must reach {3} from the internet.", (int)result.StatusCode, result.Title, result.Detail ?? string.Empty, result.Host]);
                break;

            case MailchimpAdminOutcome.Unreachable:
                await _notifier.ErrorAsync(H["Mailchimp could not be reached from this server."]);
                break;

            default:
                await NotifyListProblemAsync(result);
                break;
        }

        return RedirectBack(listId, returnUrl);
    }

    private ValueTask NotifyListProblemAsync(MailchimpAdminResult result)
        => result.Outcome switch
        {
            MailchimpAdminOutcome.NoAudience => _notifier.ErrorAsync(H["Choose the list's Mailchimp audience and save the list first."]),
            MailchimpAdminOutcome.NotConfigured => _notifier.ErrorAsync(H["Mailchimp is not set up: choose the secret that holds the API key under Settings > Mailing Lists."]),
            _ => _notifier.ErrorAsync(H["Save the list with Mailchimp as its provider first."]),
        };

    private IActionResult RedirectBack(string listId, string returnUrl)
    {
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction("Edit", "MailingLists", new { area = MailingListsConstants.Features.MailingLists, id = listId });
    }
}
