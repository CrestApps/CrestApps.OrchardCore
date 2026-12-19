using CrestApps.OrchardCore.Users.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
/// <see cref="NotUserActivityAttribute"/> is still checked but is not recorded as activity.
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

        options.Events.OnValidatePrincipal = async context =>
        {
            if (validatePrincipal is not null)
            {
                await validatePrincipal(context);
            }

            if (context.Principal is null)
            {
                return;
            }

            var services = context.HttpContext.RequestServices;
            var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<SessionPolicySettings>();

            if (settings.IdleMinutes <= 0 && settings.AbsoluteHours <= 0)
            {
                return;
            }

            var now = new DateTimeOffset(services.GetRequiredService<IClock>().UtcNow, TimeSpan.Zero);

            // A cookie issued before the policy was on counts from when it was issued.
            var signedIn = SessionPolicy.Read(context.Properties, SessionPolicy.SignedInKey) ?? context.Properties.IssuedUtc ?? now;
            var lastSeen = SessionPolicy.Read(context.Properties, SessionPolicy.LastSeenKey) ?? context.Properties.IssuedUtc ?? now;

            switch (SessionPolicy.Evaluate(settings, now, signedIn, lastSeen))
            {
                case SessionPolicyDecision.Idle:
                case SessionPolicyDecision.Expired:
                    var logger = services.GetRequiredService<ILogger<SessionPolicyCookieOptions>>();

                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation("A session was ended by the session policy after {Minutes} minutes since sign-in.", (int)(now - signedIn).TotalMinutes);
                    }

                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    break;

                // A request the page made on its own, such as a presence check-in, is not the person's activity: it
                // must not keep an idle session open, so it leaves the last activity as it is.
                case SessionPolicyDecision.Touch when context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<NotUserActivityAttribute>() is not null:
                    break;

                case SessionPolicyDecision.Touch:
                    SessionPolicy.Write(context.Properties, SessionPolicy.SignedInKey, signedIn);
                    SessionPolicy.Write(context.Properties, SessionPolicy.LastSeenKey, now);
                    context.ShouldRenew = true;
                    break;
            }
        };
    }
}
