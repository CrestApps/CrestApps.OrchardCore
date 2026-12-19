using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Environment.Shell.Descriptor.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Registers the ways in every site has: the Anonymous role, browser API keys and always-available agents.
/// </summary>
public static class AIProfileReachServiceCollectionExtensions
{
    /// <summary>
    /// Registers the built-in <see cref="IAIProfileReachProvider"/> services once.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAIProfileReachProviders(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIProfileReachProvider, AnonymousRoleAIProfileReachProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIProfileReachProvider, AuthenticatedRoleAIProfileReachProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIProfileReachProvider, BrowserApiKeyAIProfileReachProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIProfileReachProvider, AlwaysAvailableAgentReachProvider>());

        return services;
    }
}

/// <summary>
/// A profile the Anonymous role may query is open to anyone. The real role and dynamic-permission handlers decide, as
/// they do for a visitor's chat.
/// </summary>
internal sealed class AnonymousRoleAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly IAuthorizationService _authorizationService;

    public AnonymousRoleAIProfileReachProvider(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        var visitor = new ClaimsPrincipal(new ClaimsIdentity());

        return await _authorizationService.AuthorizeAsync(visitor, AIPermissions.QueryAnyAIProfile, profile)
            ? ["the Anonymous role may chat with it"]
            : [];
    }
}

/// <summary>
/// A browser API key ships in a web page, so whoever opens the page may use it.
/// </summary>
/// <summary>
/// Counts the Authenticated role when anyone can sign up on the site: a role every new account gets is then as open as
/// the Anonymous role. Without self-registration, an account is given by the site's administrators, so the people behind
/// it are known and the role is not counted.
/// </summary>
internal sealed class AuthenticatedRoleAIProfileReachProvider : IAIProfileReachProvider
{
    private const string RegistrationFeatureId = "OrchardCore.Users.Registration";

    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _services;

    public AuthenticatedRoleAIProfileReachProvider(IAuthorizationService authorizationService, IServiceProvider services)
    {
        _authorizationService = authorizationService;
        _services = services;
    }

    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        var descriptor = _services.GetService<ShellDescriptor>();

        if (descriptor?.Features?.Any(feature => string.Equals(feature.Id, RegistrationFeatureId, StringComparison.OrdinalIgnoreCase)) != true)
        {
            return [];
        }

        // A new account: signed in, with no role but Authenticated.
        var newAccount = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "new-account")], "Identity.Application"));

        return await _authorizationService.AuthorizeAsync(newAccount, AIPermissions.QueryAnyAIProfile, profile)
            ? ["the Authenticated role may chat with it, and anyone can sign up on this site"]
            : [];
    }
}

internal sealed class BrowserApiKeyAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly IServiceProvider _services;

    public BrowserApiKeyAIProfileReachProvider(IServiceProvider services)
    {
        _services = services;
    }

    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        var apiKeyStore = _services.GetService<IAIApiKeyStore>();

        if (apiKeyStore is null || string.IsNullOrEmpty(profile.ItemId))
        {
            return [];
        }

        var now = _services.GetService<IClock>()?.UtcNow ?? (_services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var keys = await apiKeyStore.GetAllAsync(cancellationToken);

        return keys.Any(key => key.Kind == AIApiKeyKind.Browser &&
            key.Enabled &&
            (key.ExpiresUtc is null || key.ExpiresUtc > now) &&
            key.AllowedProfileIds?.Contains(profile.ItemId, StringComparer.Ordinal) == true)
            ? ["a browser API key, which is public, may chat with it"]
            : keys.Any(key => key.Kind == AIApiKeyKind.Server &&
                key.Enabled &&
                (key.ExpiresUtc is null || key.ExpiresUtc > now) &&
                key.AllowedProfileIds?.Contains(profile.ItemId, StringComparer.Ordinal) == true)
                ? ["a server API key may chat with it, and the system that holds the key may pass on what its own users write"]
                : [];
    }
}

/// <summary>
/// Every profile on the site can call an always-available agent, public ones included.
/// </summary>
internal sealed class AlwaysAvailableAgentReachProvider : IAIProfileReachProvider
{
    public Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> reasons = profile.Type == AIProfileType.Agent &&
            profile.TryGet<AgentMetadata>(out var agent) &&
            agent.Availability == AgentAvailability.AlwaysAvailable
            ? ["it is an always-available agent, which every profile on the site can call, public ones included"]
            : [];

        return Task.FromResult(reasons);
    }
}
