using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Secrets;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// The tenant services a class reads or saves a credential with: data protection and, when a secret manager is given, the
/// Secrets module as if its feature were enabled.
/// </summary>
internal static class SecretServices
{
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="secretManager">The secret manager, or <see langword="null"/> when the Secrets feature is off.</param>
    /// <param name="canViewSecrets">
    /// Whether the signed-in user has the View secrets permission; <see langword="null"/> when there is no request.
    /// </param>
    public static IServiceProvider Create(IDataProtectionProvider dataProtectionProvider, ISecretManager secretManager = null, bool? canViewSecrets = true)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .AddSingleton(dataProtectionProvider);

        if (secretManager is not null)
        {
            services.AddSingleton(secretManager);
        }

        var accessor = new HttpContextAccessor();
        services.AddSingleton<IHttpContextAccessor>(accessor);
        services.AddSingleton<IAuthorizationService>(new ViewSecretsAuthorizationService(canViewSecrets == true));

        var provider = services.BuildServiceProvider();

        accessor.HttpContext = canViewSecrets.HasValue
            ? new DefaultHttpContext { RequestServices = provider, User = new ClaimsPrincipal(new ClaimsIdentity("Test")) }
            : null;

        return provider;
    }

    // Grants or refuses View secrets and refuses everything else, so a check of another permission fails the test.
    private sealed class ViewSecretsAuthorizationService : IAuthorizationService
    {
        private readonly bool _canViewSecrets;

        public ViewSecretsAuthorizationService(bool canViewSecrets)
        {
            _canViewSecrets = canViewSecrets;
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(_canViewSecrets && requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == "ViewSecrets")
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => throw new NotSupportedException();
    }
}
