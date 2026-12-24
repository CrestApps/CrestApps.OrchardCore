using CrestApps.OrchardCore.Consent.Unsubscribe;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// Handles the unsubscribe link the email channel adds to bulk and outreach email that carries no link of its own
/// (scope kind <see cref="EmailChannelConstants.UnsubscribeScopeKind"/>) on the site's e-mail preferences page. It stops
/// all email to the address: the address is opted out, and every contact that holds it is marked <c>Do not email</c>.
/// </summary>
public sealed class EmailUnsubscribeScopeHandler : IUnsubscribeScopeHandler
{
    /// <summary>
    /// The scope of the channel's unsubscribe link.
    /// </summary>
    public static readonly UnsubscribeScope Scope = new() { Kind = EmailChannelConstants.UnsubscribeScopeKind };

    private readonly IEmailOptOutService _optOutService;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailUnsubscribeScopeHandler"/> class.
    /// </summary>
    /// <param name="optOutService">The service that opts an address out of email.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailUnsubscribeScopeHandler(
        IEmailOptOutService optOutService,
        IStringLocalizer<EmailUnsubscribeScopeHandler> stringLocalizer)
    {
        _optOutService = optOutService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Kind
        => EmailChannelConstants.UnsubscribeScopeKind;

    /// <inheritdoc/>
    public bool StopsAllMarketing
        => true;

    /// <inheritdoc/>
    public Task<string> GetTitleAsync(UnsubscribeScope scope, CancellationToken cancellationToken = default)
        => Task.FromResult(S["our e-mail"].Value);

    /// <inheritdoc/>
    public async Task UnsubscribeAsync(UnsubscribeTicket ticket, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        if (string.IsNullOrWhiteSpace(ticket.Address))
        {
            return;
        }

        await _optOutService.OptOutAsync(ticket.Address, cancellationToken);
    }
}
