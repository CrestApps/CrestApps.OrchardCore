using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.ContactCenter.Endpoints;

internal static class AgentSoftPhoneEndpoints
{
    public const string SyncQueuedVoiceWorkRouteName = "ContactCenterAgentSoftPhoneSyncQueuedVoiceWork";
    public const string CurrentIncomingOfferRouteName = "ContactCenterAgentSoftPhoneCurrentIncomingOffer";
    public const string SoftPhoneRegistrationConfigRouteName = "ContactCenterAgentSoftPhoneRegistrationConfig";
    public const string SoftPhoneSignOutRouteName = "ContactCenterAgentSoftPhoneSignOut";

    // The soft-phone clients (browser extension and Windows app) bind the call's State/Direction as
    // strings -- the same shape the Telephony hub sends. Serialize enums as their names here so the
    // current-offer recovery poll can parse the payload; the default HTTP options would emit numbers and
    // the client's string binding would fail (`$.call.state could not be converted to System.String`).
    private static readonly JsonSerializerOptions _incomingOfferJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static IEndpointRouteBuilder AddAgentSoftPhoneEndpoints(
        this IEndpointRouteBuilder builder,
        string adminUrlPrefix)
    {
        var routePrefix = string.IsNullOrWhiteSpace(adminUrlPrefix)
            ? "Admin"
            : adminUrlPrefix.Trim('/');

        builder.MapPost($"{routePrefix}/contact-center/agent/sync-queued-voice-work", HandleSyncQueuedVoiceWorkAsync)
            .WithName(SyncQueuedVoiceWorkRouteName);

        builder.MapGet($"{routePrefix}/contact-center/agent/current-incoming-offer", HandleCurrentIncomingOfferAsync)
            .WithName(CurrentIncomingOfferRouteName);

        builder.MapGet($"{routePrefix}/contact-center/agent/soft-phone/registration-config", HandleRegistrationConfigAsync)
            .WithName(SoftPhoneRegistrationConfigRouteName);

        builder.MapPost($"{routePrefix}/contact-center/agent/soft-phone/sign-out", HandleSignOutAsync)
            .WithName(SoftPhoneSignOutRouteName);

        return builder;
    }

    internal static async Task<IResult> HandleSyncQueuedVoiceWorkAsync(
        IAuthorizationService authorizationService,
        IAntiforgery antiforgery,
        IQueuedVoiceWorkOfferService queuedVoiceWorkOfferService,
        HttpContext httpContext)
    {
        if (!await authorizationService.AuthorizeAsync(httpContext.User, ContactCenterPermissions.SignIntoQueues))
        {
            return ContactCenterApiResults.Forbidden();
        }

        if (!await ContactCenterEndpointAntiforgery.ValidateRequestAsync(antiforgery, httpContext))
        {
            return TypedResults.BadRequest();
        }

        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return ContactCenterApiResults.Forbidden();
        }

        await queuedVoiceWorkOfferService.OfferForUserAsync(userId, httpContext.RequestAborted);

        return TypedResults.Ok();
    }

    internal static async Task<IResult> HandleCurrentIncomingOfferAsync(
        IAuthorizationService authorizationService,
        IEnumerable<IPendingIncomingCallOfferService> pendingIncomingCallOfferServices,
        HttpContext httpContext)
    {
        if (!await authorizationService.AuthorizeAsync(httpContext.User, ContactCenterPermissions.SignIntoQueues))
        {
            return ContactCenterApiResults.Forbidden();
        }

        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return ContactCenterApiResults.Forbidden();
        }

        var pendingIncomingCallOfferService = pendingIncomingCallOfferServices.FirstOrDefault();

        if (pendingIncomingCallOfferService is null)
        {
            return TypedResults.NotFound();
        }

        var offer = await pendingIncomingCallOfferService.GetForUserAsync(userId, httpContext.RequestAborted);

        return offer is null
            ? TypedResults.NotFound()
            : TypedResults.Json(offer, _incomingOfferJsonOptions, statusCode: StatusCodes.Status200OK);
    }

    // The phone asks for this on its own: when it connects, when its credential is about to expire, and again while it is
    // not registered. So it is not the agent's activity. Every refusal is logged with its reason, since the phone's own
    // "configuration is unavailable" diagnostic can't say why. A request that isn't signed in comes from a page whose
    // session ended: with the session policy on, its live connections close with the session, so the agent is no longer
    // offered calls, and the page tells them to sign in.
    [NotUserActivity]
    internal static async Task<IResult> HandleRegistrationConfigAsync(
        IAuthorizationService authorizationService,
        ITelephonyProviderResolver telephonyProviderResolver,
        IEnumerable<ISoftPhoneRegistrationConfigContributor> registrationConfigContributors,
        HttpContext httpContext,
        ILoggerFactory loggerFactory = null)
    {
        var logger = loggerFactory?.CreateLogger(typeof(AgentSoftPhoneEndpoints)) ?? NullLogger.Instance;

        if (!await authorizationService.AuthorizeAsync(httpContext.User, ContactCenterPermissions.SignIntoQueues))
        {
            if (httpContext.User.Identity?.IsAuthenticated != true)
            {
                logger.LogWarning(
                    "Refused a soft-phone registration request that is not signed in. Its session ended: the page tells the agent to sign in again and closes its live connection, so they are not offered calls until then.");
            }
            else
            {
                logger.LogWarning(
                    "Refused the soft-phone registration of user '{UserId}' because they lack the permission to sign in to queues.",
                    httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier).SanitizeLogValue());
            }

            return ContactCenterApiResults.Forbidden();
        }

        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            logger.LogWarning("Refused a soft-phone registration request whose user has no identifier.");

            return ContactCenterApiResults.Forbidden();
        }

        var provider = await telephonyProviderResolver.GetAsync();

        if (provider is not ITelephonySoftPhoneCredentialsProvider credentialsProvider)
        {
            logger.LogWarning(
                "No soft-phone registration for user '{UserId}': the telephony provider '{ProviderDisplayName}' does not issue soft-phone credentials.",
                userId.SanitizeLogValue(),
                provider?.Name.Value.SanitizeLogValue() ?? "(none)");

            return TypedResults.NotFound();
        }

        var credentials = await credentialsProvider.GetClientCredentialsAsync(httpContext.RequestAborted);

        if (credentials?.AudioMode != TelephonyAudioMode.Browser || string.IsNullOrWhiteSpace(credentials.BrowserMediaAdapterName))
        {
            logger.LogWarning(
                "No soft-phone registration for user '{UserId}': the telephony provider does not deliver audio to the browser (audio mode {AudioMode}).",
                userId.SanitizeLogValue(),
                credentials?.AudioMode.ToString() ?? "(not configured)");

            return TypedResults.NotFound();
        }

        var contributor = registrationConfigContributors.FirstOrDefault(candidate =>
            string.Equals(candidate.ProviderName, credentials.ProviderName, StringComparison.Ordinal)) ??
            registrationConfigContributors.FirstOrDefault();

        if (contributor is null)
        {
            logger.LogWarning(
                "No soft-phone registration for user '{UserId}': nothing builds a registration for provider '{ProviderName}'.",
                userId.SanitizeLogValue(),
                credentials.ProviderName.SanitizeLogValue());

            return TypedResults.NotFound();
        }

        var displayName = string.IsNullOrWhiteSpace(httpContext.User.Identity?.Name)
            ? userId
            : httpContext.User.Identity.Name;

        // The interaction id is caller-controlled and is therefore treated as non-authoritative metadata
        // only. It never authorizes issuance and never becomes the media session identity; the provider
        // derives ownership from the authenticated user and generates a server-owned session id.
        var interactionId = httpContext.Request.Query.TryGetValue("interactionId", out var interactionValues)
            ? interactionValues.FirstOrDefault()
            : null;
        var config = await contributor.BuildAsync(new SoftPhoneRegistrationConfigContext
        {
            ProviderName = credentials.ProviderName,
            UserId = userId,
            DisplayName = displayName,
            InteractionId = string.IsNullOrWhiteSpace(interactionId)
                ? null
                : interactionId,
        }, httpContext.RequestAborted);

        if (config is null)
        {
            logger.LogWarning(
                "No soft-phone registration for user '{UserId}': provider '{ProviderName}' could not build one; its own log says why (for example a credential it could not issue).",
                userId.SanitizeLogValue(),
                credentials.ProviderName.SanitizeLogValue());

            return TypedResults.NotFound();
        }

        return TypedResults.Ok(config);
    }

    internal static async Task<IResult> HandleSignOutAsync(
        IAuthorizationService authorizationService,
        IAntiforgery antiforgery,
        IEnumerable<ISoftPhoneCredentialRevoker> credentialRevokers,
        HttpContext httpContext)
    {
        if (!await authorizationService.AuthorizeAsync(httpContext.User, ContactCenterPermissions.SignIntoQueues))
        {
            return ContactCenterApiResults.Forbidden();
        }

        if (!await ContactCenterEndpointAntiforgery.ValidateRequestAsync(antiforgery, httpContext))
        {
            return TypedResults.BadRequest();
        }

        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return ContactCenterApiResults.Forbidden();
        }

        foreach (var revoker in credentialRevokers)
        {
            await revoker.RevokeForUserAsync(userId, "signed_out", httpContext.RequestAborted);
        }

        return TypedResults.Ok();
    }
}
