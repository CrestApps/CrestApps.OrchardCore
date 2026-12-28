using System.Security.Claims;
using CrestApps.OrchardCore.AI.Chat.Interactions.Handlers;
using CrestApps.OrchardCore.AI.Documents.Handlers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;
using OrchardCore.Security.AuthorizationHandlers;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat.Interactions;

/// <summary>
/// People and the authorization of chat interactions as a site runs it, so a permission that implies another one and
/// the "own" permissions count.
/// </summary>
internal static class ChatInteractionTestAuthorization
{
    /// <summary>
    /// Creates a signed-in person who holds exactly the given permissions.
    /// </summary>
    /// <param name="userId">The person's user ID.</param>
    /// <param name="permissions">The permissions of the person's role.</param>
    public static ClaimsPrincipal CreateUser(string userId, params Permission[] permissions)
    {
        var claims = permissions
            .Select(permission => new Claim(Permission.ClaimType, permission.Name))
            .Append(new Claim(ClaimTypes.NameIdentifier, userId));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    /// <summary>
    /// Creates the authorization service with the handlers of Orchard Core, chat interactions and their documents.
    /// </summary>
    public static IAuthorizationService CreateService()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore();
        services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<IAuthorizationHandler, ChatInteractionAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, OrchardChatInteractionDocumentAuthorizationHandler>();

        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IAuthorizationService>();
    }
}
