using System.Security.Claims;
using CrestApps.OrchardCore.Users.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Applies the session policy to the sign-in cookie: it stamps when the person signed in, records the session's last
/// activity, and rejects a session that sat idle or lasted longer than the policy allows, so the person signs in again.
/// The cookie's own events, such as the security stamp check, run first. A request to an endpoint marked
/// <see cref="NotUserActivityAttribute"/> is still checked but is not recorded as activity. The live connections of a
/// session that ends, or that the person signs out of, are closed with it (<see cref="SessionConnections"/>). A session
/// whose person is active without any request, such as on a call, isn't idle (<see cref="ISessionActivitySource"/>).
/// </summary>
internal sealed class SessionPolicyCookieOptions : IPostConfigureOptions<CookieAuthenticationOptions>
{
    public void PostConfigure(string name, CookieAuthenticationOptions options)
    {
        if (!string.Equals(name, IdentityConstants.ApplicationScheme, StringComparison.Ordinal))
        {
            return;
        }

        options.Events ??= new CookieAuthenticationEvents();

        var signingIn = options.Events.OnSigningIn;
        var signingOut = options.Events.OnSigningOut;
        var validatePrincipal = options.Events.OnValidatePrincipal;

        options.Events.OnSigningIn = async context =>
        {
            if (signingIn is not null)
            {
                await signingIn(context);
            }

            var now = new DateTimeOffset(context.HttpContext.RequestServices.GetRequiredService<IClock>().UtcNow, TimeSpan.Zero);

            // A renewal of the cookie keeps the time the person signed in; a new sign-in starts a new session.
            if (SessionPolicy.Read(context.Properties, SessionPolicy.SignedInKey) is null)
            {
                SessionPolicy.Write(context.Properties, SessionPolicy.SignedInKey, now);
            }

            SessionPolicy.Write(context.Properties, SessionPolicy.LastSeenKey, now);
        };

        options.Events.OnSigningOut = async context =>
        {
            if (signingOut is not null)
            {
                await signingOut(context);
            }

            if (context.HttpContext.Items[typeof(SignedInSession)] is SignedInSession session)
            {
                context.HttpContext.RequestServices.GetRequiredService<SessionConnections>().End(session);
            }
        };

        options.Events.OnValidatePrincipal = async context =>
        {
            if (context.Principal is null)
            {
                return;
            }

            var services = context.HttpContext.RequestServices;
            var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<SessionPolicySettings>();
            var now = new DateTimeOffset(services.GetRequiredService<IClock>().UtcNow, TimeSpan.Zero);

            // A cookie issued before the policy was on counts from when it was issued.
            var signedIn = SessionPolicy.Read(context.Properties, SessionPolicy.SignedInKey) ?? context.Properties.IssuedUtc ?? now;
            var lastSeen = SessionPolicy.Read(context.Properties, SessionPolicy.LastSeenKey) ?? context.Properties.IssuedUtc ?? now;

            var session = new SignedInSession(context.Principal.FindFirstValue(ClaimTypes.NameIdentifier), signedIn, lastSeen, settings);

            // A live connection this request opens, and a sign-out it asks for, read the session from here. It is known
            // before the cookie's own events run, since they may reject it: the security stamp check does after a
            // password change or a sign-out everywhere.
            context.HttpContext.Items[typeof(SignedInSession)] = session;

            if (validatePrincipal is not null)
            {
                await validatePrincipal(context);
            }

            if (context.Principal is null)
            {
                services.GetRequiredService<SessionConnections>().End(session);
                context.HttpContext.Items.Remove(typeof(SignedInSession));

                return;
            }

            if (settings.IdleMinutes <= 0 && settings.AbsoluteHours <= 0)
            {
                return;
            }

            var decision = SessionPolicy.Evaluate(settings, now, signedIn, lastSeen);

            if (decision == SessionPolicyDecision.Idle &&
                await SessionActivity.FindLastAsync(services, session, context.HttpContext.RequestAborted) is { } lastActivity)
            {
                lastSeen = lastActivity;
                decision = SessionPolicy.Evaluate(settings, now, signedIn, lastSeen);

                // Written to the cookie whatever the request is, so the next ones needn't ask again.
                if (decision is SessionPolicyDecision.Continue or SessionPolicyDecision.Touch)
                {
                    RecordActivity(lastSeen);
                }
            }

            switch (decision)
            {
                case SessionPolicyDecision.Idle:
                case SessionPolicyDecision.Expired:
                    var logger = services.GetRequiredService<ILogger<SessionPolicyCookieOptions>>();

                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation("A session was ended by the session policy after {Minutes} minutes since sign-in.", (int)(now - signedIn).TotalMinutes);
                    }

                    // Nobody chose to sign out: whoever hands work to the person keeps their place for when they are back.
                    context.HttpContext.SetLapsedSession(new LapsedSession(
                        session.UserId,
                        services.GetRequiredService<SessionConnections>().End(session)));
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    context.HttpContext.Items.Remove(typeof(SignedInSession));
                    break;

                // A request the page made on its own, such as a presence check-in, is not the person's activity: it
                // must not keep an idle session open, so it leaves the last activity as it is. Nor is the second run of
                // a request as the site's error page, which would count a check-in that found nothing as the person.
                case SessionPolicyDecision.Touch when IsNotUserActivity(context.HttpContext):
                    break;

                case SessionPolicyDecision.Touch:
                    RecordActivity(now);
                    break;
            }

            void RecordActivity(DateTimeOffset time)
            {
                SessionPolicy.Write(context.Properties, SessionPolicy.SignedInKey, signedIn);
                SessionPolicy.Write(context.Properties, SessionPolicy.LastSeenKey, time);
                context.ShouldRenew = true;
                session = session with { LastSeen = time };
                context.HttpContext.Items[typeof(SignedInSession)] = session;
                services.GetRequiredService<SessionConnections>().Touch(session);
            }
        };
    }

    private static bool IsNotUserActivity(HttpContext httpContext)
        => httpContext.GetEndpoint()?.Metadata.GetMetadata<NotUserActivityAttribute>() is not null ||
            httpContext.Features.Get<IStatusCodeReExecuteFeature>() is not null ||
            httpContext.Features.Get<IExceptionHandlerFeature>() is not null;
}
