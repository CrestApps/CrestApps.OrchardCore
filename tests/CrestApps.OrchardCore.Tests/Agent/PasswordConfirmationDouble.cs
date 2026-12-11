using System.Security.Claims;
using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// A password confirmation whose answer the test sets, for the AI tools that show pay only after the person confirmed
/// their password. Its confirmation page is <c>/confirm?returnUrl=...</c>.
/// </summary>
public sealed class PasswordConfirmationDouble : IPasswordConfirmation
{
    /// <summary>
    /// Gets or sets a value indicating whether the person confirmed their password within the window.
    /// </summary>
    public bool Confirmed { get; set; }

    /// <inheritdoc />
    public TimeSpan Window
        => TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public Task<bool> IsConfirmedAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(Confirmed);

    /// <inheritdoc />
    public Task<bool> IsJustConfirmedAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(Confirmed);

    /// <inheritdoc />
    public Task ConfirmAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        Confirmed = true;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public string GetConfirmationUrl(string returnUrl)
        => "/confirm?returnUrl=" + returnUrl;
}
