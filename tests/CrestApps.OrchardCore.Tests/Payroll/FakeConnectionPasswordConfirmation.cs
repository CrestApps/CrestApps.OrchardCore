using System.Security.Claims;
using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// A password confirmation the test switches on and off.
/// </summary>
internal sealed class FakeConnectionPasswordConfirmation : IConnectionPasswordConfirmation
{
    /// <summary>
    /// The link a caller gets.
    /// </summary>
    public const string Url = "https://site.test/confirm-password?connection=abc";

    /// <summary>
    /// Gets or sets whether the person confirmed their password.
    /// </summary>
    public bool Confirmed { get; set; } = true;

    /// <inheritdoc/>
    public Task<bool> IsConfirmedAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(Confirmed);

    /// <inheritdoc/>
    public Task<string> GetConfirmationUrlAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(Url);

    /// <inheritdoc/>
    public Task<PasswordConfirmationRequest> ReadAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken = default)
        => Task.FromResult(new PasswordConfirmationRequest { IsBrowser = true });

    /// <inheritdoc/>
    public Task<bool> ConfirmAsync(ClaimsPrincipal user, string token, CancellationToken cancellationToken = default)
    {
        Confirmed = true;

        return Task.FromResult(true);
    }
}
