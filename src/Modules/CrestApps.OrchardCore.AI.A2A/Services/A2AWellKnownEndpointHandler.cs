using System.Security.Claims;
using A2A;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.A2A;
using CrestApps.OrchardCore.AI.A2A.Handlers;
using CrestApps.OrchardCore.AI.A2A.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.Core.AI.A2A.Services;

/// <summary>
/// Handles GET requests to <c>/.well-known/agent-card.json</c>.
/// Returns individual agent cards (multi-agent mode) or a single card with skills (skill mode).
/// Includes security scheme information so clients know how to authenticate.
/// </summary>
internal static class A2AWellKnownEndpointHandler
{
    // The schemes of the A2A host policy: the settings key, then OpenID access tokens.
    private static readonly string[] A2AHostSchemes = [A2AApiKeyAuthenticationDefaults.AuthenticationScheme, "Api"];

    /// <summary>
    /// Handles the async.
    /// </summary>
    /// <param name="context">The context.</param>
    public static async Task HandleAsync(HttpContext context)
    {
        var options = context.RequestServices.GetRequiredService<IOptions<A2AHostOptions>>().Value;

        // Only the agents the host exposes and the caller may chat with are listed. The caller is read with the A2A
        // host's own schemes, so a client that sends its key or token sees what it may use; without either, the card is
        // the anonymous view.
        var caller = await GetCallerAsync(context);
        var profiles = await A2AExposedAgents.GetAsync(context.RequestServices, caller, context.RequestAborted);

        var baseUrl = $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}";

        context.Response.ContentType = "application/json";

        if (options.ExposeAgentsAsSkill)
        {
            var card = OrchardCoreA2ARequestHandler.BuildSkillModeCard($"{baseUrl}/a2a", profiles);
            ApplySecuritySchemes(card, options, baseUrl);
            await context.Response.WriteAsJsonAsync(card, A2AJsonOptions.Default, context.RequestAborted);
        }
        else
        {
            var cards = BuildAgentCards(profiles, baseUrl, options);
            await context.Response.WriteAsJsonAsync(cards, A2AJsonOptions.Default, context.RequestAborted);
        }
    }

    internal static async Task<ClaimsPrincipal> GetCallerAsync(HttpContext context)
    {
        if (!string.IsNullOrEmpty(context.Request.Headers.Authorization))
        {
            foreach (var scheme in A2AHostSchemes)
            {
                var result = await context.AuthenticateAsync(scheme);

                if (result.Succeeded && result.Principal?.Identity?.IsAuthenticated == true)
                {
                    return result.Principal;
                }
            }
        }

        return context.User;
    }

    private static List<AgentCard> BuildAgentCards(IEnumerable<AIProfile> profiles, string baseUrl, A2AHostOptions options)
    {
        var cards = new List<AgentCard>();

        if (profiles is null)
        {
            return cards;
        }

        foreach (var profile in profiles)
        {
            var agentUrl = $"{baseUrl}/a2a?agent={Uri.EscapeDataString(profile.Name)}";
            var card = OrchardCoreA2ARequestHandler.BuildAgentCard(profile, agentUrl);
            ApplySecuritySchemes(card, options, baseUrl);
            cards.Add(card);
        }

        return cards;
    }

    /// <summary>
    /// Populates the <see cref="AgentCard.SecuritySchemes"/> and <see cref="AgentCard.SecurityRequirements"/>
    /// fields based on the configured authentication type so clients know how to authenticate.
    /// </summary>
    private static void ApplySecuritySchemes(AgentCard card, A2AHostOptions options, string baseUrl)
    {
        switch (options.AuthenticationType)
        {
            case A2AHostAuthenticationType.ApiKey:
                card.SecuritySchemes = new Dictionary<string, SecurityScheme>
                {
                    ["apiKey"] = new()
                    {
                        ApiKeySecurityScheme = new ApiKeySecurityScheme
                        {
                            Name = "Authorization",
                            Location = "header",
                            Description = "API key authentication. Send as 'Bearer {key}' or 'ApiKey {key}' in the Authorization header.",
                        },
                    },
                };

                card.SecurityRequirements =
                [
                    new SecurityRequirement
                    {
                        Schemes = new Dictionary<string, StringList>
                        {
                            ["apiKey"] = new()
                            {
                                List = [],
                            },
                        },
                    },
                ];
                break;

            case A2AHostAuthenticationType.OpenId:
                card.SecuritySchemes = new Dictionary<string, SecurityScheme>
                {
                    ["openId"] = new()
                    {
                        OpenIdConnectSecurityScheme = new OpenIdConnectSecurityScheme
                        {
                            OpenIdConnectUrl = $"{baseUrl}/.well-known/openid-configuration",
                            Description = "OpenID Connect authentication. Obtain an access token from the OpenID Connect provider and send it as a Bearer token.",
                        },
                    },
                };

                card.SecurityRequirements =
                [
                    new SecurityRequirement
                    {
                        Schemes = new Dictionary<string, StringList>
                        {
                            ["openId"] = new()
                            {
                                List = [],
                            },
                        },
                    },
                ];
                break;

                // AuthenticationType.None — no security schemes needed.
        }
    }
}
