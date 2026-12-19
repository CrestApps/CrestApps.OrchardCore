using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;

namespace CrestApps.OrchardCore.AgenticCommerce.Services;

/// <summary>
/// Which agent platform a request comes from, or why it isn't allowed.
/// </summary>
public sealed class AgentAuthentication
{
    /// <summary>
    /// Gets the platform, when it is allowed.
    /// </summary>
    public AgentPlatform Platform { get; init; }

    /// <summary>
    /// Gets the linked buyer the request acts for, or <see langword="null"/>.
    /// </summary>
    public string UserId { get; init; }

    /// <summary>
    /// Gets the OAuth scopes the bearer token grants, when the platform signed in with one.
    /// </summary>
    public IReadOnlyCollection<string> Scopes { get; init; } = [];

    /// <summary>
    /// Gets the linked buyer a checkout may be made for: <see cref="UserId"/> when the token grants the
    /// <c>dev.ucp.shopping.checkout:manage</c> scope the buyer consented to, else <see langword="null"/>. Every protocol
    /// checks out as the buyer only with this scope.
    /// </summary>
    public string CheckoutUserId
        => UserId is not null && Scopes?.Contains(UcpIdentityScopes.CheckoutManage, StringComparer.Ordinal) == true
            ? UserId
            : null;

    /// <summary>
    /// Gets the HTTP status of a refusal.
    /// </summary>
    public int StatusCode { get; init; }

    /// <summary>
    /// Gets why the request is refused, or <see langword="null"/> when there were no credentials at all.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets a value indicating whether the request is allowed.
    /// </summary>
    public bool Succeeded
        => Platform is not null;

    /// <summary>
    /// Returns a refusal.
    /// </summary>
    /// <param name="statusCode">The HTTP status.</param>
    /// <param name="error">Why.</param>
    public static AgentAuthentication Fail(int statusCode, string error)
        => new()
        {
            StatusCode = statusCode,
            Error = error,
        };
}
