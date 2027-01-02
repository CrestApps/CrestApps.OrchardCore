using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Users.Core.AI;

/// <summary>
/// The access rule of an AI tool that shows what a page guarded with <see cref="ConfirmPasswordAttribute"/> shows, such as
/// pay: what <typeparamref name="TPolicy"/> checks, and then that the person confirmed their password within the last
/// minutes (<see cref="IConnectionPasswordConfirmation"/>). Someone who did not gets a link to confirm it on the site.
/// Declare it where the tool is registered: <c>.RequirePolicy&lt;ConfirmPasswordPolicy&lt;ViewPayRunPolicy&gt;&gt;()</c>.
/// </summary>
/// <remarks>
/// Only a person has a password, so a key, an application without a user and unattended work are never offered the tool. A
/// site without the password confirmation refuses every call, as the page would.
/// </remarks>
/// <typeparam name="TPolicy">The policy that says who may call the tool.</typeparam>
public sealed class ConfirmPasswordPolicy<TPolicy> : AIToolPermissionPolicy
    where TPolicy : AIToolPermissionPolicy
{
    private readonly TPolicy _policy;
    private readonly IConnectionPasswordConfirmation _confirmation;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfirmPasswordPolicy{TPolicy}"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="services">The services the policy is created with.</param>
    /// <param name="confirmation">The password confirmation.</param>
    public ConfirmPasswordPolicy(
        IAuthorizationService authorizationService,
        IServiceProvider services,
        IConnectionPasswordConfirmation confirmation)
        : base(authorizationService)
    {
        _policy = ActivatorUtilities.GetServiceOrCreateInstance<TPolicy>(services);
        _confirmation = confirmation;
    }

    /// <inheritdoc/>
    public override Permission Permission => _policy.Permission;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AIToolCallerPrincipal.GetCaller(user).Trust == AIToolCallerTrust.User && await _policy.CanOfferAsync(user);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.IsSignedInUser)
        {
            return AIToolAccessDecision.Refuse("It shows private information, which only a signed-in person who confirms their password can see.");
        }

        var decision = await _policy.AuthorizeAsync(context, cancellationToken);

        if (!decision.IsAllowed || await _confirmation.IsConfirmedAsync(context.User, cancellationToken))
        {
            return decision;
        }

        return AIToolAccessDecision.Refuse(await _confirmation.GetConfirmationUrlAsync(context.User, cancellationToken) is { } url
            ? $"It shows private information, such as pay, so the user has to confirm their password first. Give the user this link exactly as it is, say that they type the password on that page and never in this chat, and call the tool again when they say they did: {url}"
            : "It shows private information, such as pay, and this conversation has no way to ask the user for their password. Tell the user to open the page in the admin instead.");
    }
}
