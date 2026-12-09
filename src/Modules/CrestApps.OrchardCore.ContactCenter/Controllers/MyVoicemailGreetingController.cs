using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.ContactCenter.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.Controllers;

/// <summary>
/// Lets a signed-in agent manage their own voicemail greeting: record one with the microphone, upload an audio
/// file, set a spoken (text-to-speech) greeting, or clear it back to the queue/system default. An audio greeting
/// is kept as a master copy in the platform's media store and sent to the telephony provider (via
/// <see cref="IVoiceMediaProvisioningService"/>), so it is played to callers without the platform hosting a public
/// URL and keeps playing after the provider changes.
/// </summary>
[Admin]
[RequireFeatures(
    ContactCenterConstants.Feature.Agents,
    ContactCenterConstants.Feature.Voice)]
public sealed class MyVoicemailGreetingController : Controller
{
    // Reject oversized uploads early: Telnyx Media Storage caps media at 20 MB, and a greeting is a few seconds of
    // speech, so anything approaching this is not a greeting.
    private const long MaxGreetingBytes = AgentVoicemailGreetings.MaxGreetingBytes;

    private static readonly string[] _allowedContentTypes = AgentVoicemailGreetings.AllowedContentTypes;

    private readonly IAgentProfileManager _agentProfileManager;
    private readonly IVoiceMediaProvisioningService _voiceMediaProvisioning;
    private readonly IVoiceMediaCopyRecorder _copyRecorder;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;
    private readonly INotifier _notifier;
    private readonly IHtmlLocalizer H;
    private readonly IStringLocalizer S;

    public MyVoicemailGreetingController(
        IAgentProfileManager agentProfileManager,
        IVoiceMediaProvisioningService voiceMediaProvisioning,
        IVoiceMediaCopyRecorder copyRecorder,
        IAuthorizationService authorizationService,
        IClock clock,
        INotifier notifier,
        IHtmlLocalizer<MyVoicemailGreetingController> htmlLocalizer,
        IStringLocalizer<MyVoicemailGreetingController> stringLocalizer)
    {
        _agentProfileManager = agentProfileManager;
        _voiceMediaProvisioning = voiceMediaProvisioning;
        _copyRecorder = copyRecorder;
        _authorizationService = authorizationService;
        _clock = clock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("contact-center/my-voicemail-greeting", "ContactCenterMyVoicemailGreeting")]
    public async Task<IActionResult> Index()
    {
        var agent = await GetCurrentAgentAsync();

        if (agent is null)
        {
            return Forbid();
        }

        // A greeting stored while no master copy could be kept has provider copies only; it plays, but it is as
        // exposed as one recorded before master copies existed, and is flagged the same way.
        var hasMasterCopy = !string.IsNullOrEmpty(agent.VoicemailGreetingMedia?.MasterStorageReference);
        var hasProviderCopy = agent.VoicemailGreetingMedia?.ProviderReferences is { Count: > 0 } ||
            !string.IsNullOrWhiteSpace(agent.VoicemailGreetingMediaName);

        return View(new MyVoicemailGreetingViewModel
        {
            HasAudioGreeting = hasMasterCopy || hasProviderCopy || !string.IsNullOrWhiteSpace(agent.VoicemailGreetingMediaUrl),
            IsProviderCopyOnly = !hasMasterCopy && hasProviderCopy,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAudio(IFormFile audio)
    {
        var agent = await GetCurrentAgentAsync();

        if (agent is null)
        {
            return Forbid();
        }

        if (audio is null || audio.Length == 0)
        {
            return BadRequest(S["No audio was provided."].Value);
        }

        if (audio.Length > MaxGreetingBytes)
        {
            return BadRequest(S["The greeting is too large. It must be 20 MB or less."].Value);
        }

        if (!_allowedContentTypes.Contains(audio.ContentType, StringComparer.OrdinalIgnoreCase))
        {
            return BadRequest(S["Unsupported audio format."].Value);
        }

        if (!_voiceMediaProvisioning.CanUpload)
        {
            return BadRequest(S["Audio greetings are unavailable because no media storage and no telephony provider capable of hosting media is configured."].Value);
        }

        VoiceMediaStoreResult result;

        await using (var stream = audio.OpenReadStream())
        {
            result = await AgentVoicemailGreetings.SaveAsync(_agentProfileManager, _voiceMediaProvisioning, _copyRecorder, agent, stream, audio.ContentType, VoiceMediaUploadFormat.Resolve(audio), HttpContext.RequestAborted);
        }

        if (!result.Succeeded)
        {
            return StatusCode(StatusCodes.Status502BadGateway, S["The greeting could not be uploaded. Please try again."].Value);
        }

        if (result.ProviderUploadFailed)
        {
            await _notifier.WarningAsync(H["Your voicemail greeting was saved, but {0} did not accept a copy yet. It is sent to the provider when a caller next reaches your voicemail.", result.ProviderName]);
        }
        else
        {
            await _notifier.SuccessAsync(H["Your voicemail greeting was saved."]);
        }

        return Ok();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Clear()
    {
        var agent = await GetCurrentAgentAsync();

        if (agent is null)
        {
            return Forbid();
        }

        await AgentVoicemailGreetings.ClearAsync(_agentProfileManager, _voiceMediaProvisioning, _copyRecorder, agent, HttpContext?.RequestAborted ?? default);

        await _notifier.SuccessAsync(H["Your recorded greeting was removed. Callers will hear the default greeting."]);

        return RedirectToAction(nameof(Index));
    }

    // The signed-in user's own agent profile, or null when they may not work as an agent. Every action goes through
    // here, so the permission is checked before the profile is read. Having a profile was the only check once: a user
    // whose agent role was taken away, but whose profile remained, could still upload and set the greeting callers hear.
    // A user the role does allow, but who has no profile yet, gets one: the menu offers them this page, and refusing it
    // sent a new agent to the access-denied page before they had ever been onboarded or opened the messaging workspace.
    private async Task<AgentProfile> GetCurrentAgentAsync()
    {
        if (!await _authorizationService.AuthorizeAsync(User, ContactCenterPermissions.SignIntoQueues))
        {
            return null;
        }

        var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var agent = await _agentProfileManager.FindByUserIdAsync(userId, HttpContext.RequestAborted);

        if (agent is not null)
        {
            return agent;
        }

        var userName = User.Identity?.Name;

        agent = await _agentProfileManager.NewAsync();
        agent.UserId = userId;
        agent.UserName = userName;
        agent.DisplayName = userName;
        agent.Name = userId;
        agent.CreatedUtc = _clock.UtcNow;

        await _agentProfileManager.CreateAsync(agent);

        return agent;
    }
}
