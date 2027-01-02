using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Invitations;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// Invites the people a move brought to sign in here.
/// </summary>
[Admin]
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoodleInvitationsController : Controller
{
    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleRunService _runs;
    private readonly MoodleInvitationService _invitations;
    private readonly IDisplayManager<MoodleInvitation> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    private readonly IHtmlLocalizer H;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationsController"/> class.
    /// </summary>
    /// <param name="sources">The moves.</param>
    /// <param name="runs">The runs of a move.</param>
    /// <param name="invitations">Sends the invitations.</param>
    /// <param name="displayManager">Edits a wave.</param>
    /// <param name="updateModelAccessor">Reads the form.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoodleInvitationsController(
        IMoodleSourceStore sources,
        IMoodleRunService runs,
        MoodleInvitationService invitations,
        IDisplayManager<MoodleInvitation> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<MoodleInvitationsController> htmlLocalizer,
        IStringLocalizer<MoodleInvitationsController> stringLocalizer)
    {
        _sources = sources;
        _runs = runs;
        _invitations = invitations;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the form of a new wave.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="siteService">Knows the name of the site.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/{id}/invitations/new", "LearningMoodleInvitationsCreate")]
    public Task<IActionResult> Create(string id, [FromServices] ISiteService siteService)
        => WithSourceAsync(id, async source =>
        {
            var site = await siteService.GetSiteSettingsAsync();
            var invitation = new MoodleInvitation
            {
                Subject = S["Your account at {0}", site.SiteName],
                Message = S["Our courses have moved from Moodle to a new site. Your courses, results and certificates are there already."],
            };

            return View(await BuildAsync(source, await _displayManager.BuildEditorAsync(invitation, _updateModelAccessor.ModelUpdater, isNew: true)));
        });

    /// <summary>
    /// Starts a wave, or sends it to the person who writes it.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="isTest">Whether only the person who writes it gets the email.</param>
    /// <returns>The page of the move, or the form again.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Create))]
    [Admin("learning/moodle/{id}/invitations/new", "LearningMoodleInvitationsCreate")]
    public Task<IActionResult> CreatePost(string id, [FromForm] bool isTest)
        => WithSourceAsync(id, async source =>
        {
            var invitation = new MoodleInvitation();
            var editor = await _displayManager.UpdateEditorAsync(invitation, _updateModelAccessor.ModelUpdater, isNew: true);

            if (!ModelState.IsValid)
            {
                return View(nameof(Create), await BuildAsync(source, editor));
            }

            if (isTest)
            {
                if (await _invitations.SendTestAsync(invitation, UserId, HttpContext.RequestAborted) is { } address)
                {
                    await _notifier.SuccessAsync(H["A test was sent to {0}. Nobody else got it.", address]);
                }
                else
                {
                    await _notifier.ErrorAsync(H["The test could not be sent. Check the email settings of the site, and the email address of your account."]);
                }

                return View(nameof(Create), await BuildAsync(source, editor));
            }

            var model = await BuildAsync(source, editor);

            if (!model.State.IsReady)
            {
                return View(nameof(Create), model);
            }

            if (!await _invitations.StartAsync(source, invitation, UserId, HttpContext.RequestAborted))
            {
                await _notifier.ErrorAsync(H["Other invitations of this move have not all been sent. Wait for them, or stop them first."]);

                return View(nameof(Create), model);
            }

            await _notifier.SuccessAsync(invitation.StartUtc is null ? H["The invitations are being sent."] : H["The invitations are planned."]);

            return ToMove(id);
        });

    /// <summary>
    /// Stops a wave.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="waveId">The wave.</param>
    /// <returns>The page of the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/invitations/{waveId}/stop", "LearningMoodleInvitationsStop")]
    public Task<IActionResult> Stop(string id, string waveId)
        => WithSourceAsync(id, async source =>
        {
            if (await _invitations.StopAsync(source, waveId, HttpContext.RequestAborted))
            {
                await _notifier.SuccessAsync(H["The invitations were stopped. Who got one already keeps it."]);
            }
            else
            {
                await _notifier.WarningAsync(H["These invitations have ended already."]);
            }

            return ToMove(id);
        });

    private string UserId
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<MoodleInvitationViewModel> BuildAsync(MoodleSource source, IShape editor)
        => new() { Source = source, Editor = editor, State = await _invitations.GetStateAsync(HttpContext.RequestAborted) };

    private RedirectToActionResult ToMove(string id)
        => RedirectToAction("Details", "MoodleMoves", new { id });

    // There is nobody to invite before a run has brought people.
    private async Task<IActionResult> WithSourceAsync(string id, Func<MoodleSource, Task<IActionResult>> show)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MoodlePermissions.MoveFromMoodle))
        {
            return Forbid();
        }

        return await _sources.FindByIdAsync(id, HttpContext.RequestAborted) is { SiteKey: not null } source &&
            await _runs.FindLastMoveAsync(source.GetSourceSystem(), HttpContext.RequestAborted) is not null
                ? await show(source)
                : NotFound();
    }
}
