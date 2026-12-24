using System.Security.Claims;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Lets a bulk send go to a mailing list, such as a broadcast of the Email Messaging Channel or a Marketing campaign: the
/// run reads the list's subscribed members, asks before each e-mail whether the person still accepts marketing and is
/// still on the list, and gives each e-mail the list's own unsubscribe link.
/// </summary>
public sealed class MailingListOutreachAudienceProvider : IOutreachAudienceProvider
{
    private readonly IMailingListManager _lists;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListOutreachAudienceProvider"/> class.
    /// </summary>
    /// <param name="lists">The lists.</param>
    /// <param name="authorizationService">The authorization service, to tell who may send to a list.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MailingListOutreachAudienceProvider(
        IMailingListManager lists,
        IAuthorizationService authorizationService,
        IStringLocalizer<MailingListOutreachAudienceProvider> stringLocalizer)
    {
        _lists = lists;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Name
        => MailingListsConstants.OutreachAudienceSource;

    /// <inheritdoc/>
    public string DisplayName
        => S["A mailing list"];

    /// <inheritdoc/>
    public bool Supports(string channel)
        => string.Equals(channel, ConsentChannels.Email, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<OutreachAudienceOption>> ListAsync(CancellationToken cancellationToken = default)
        => [.. (await _lists.GetAllAsync(cancellationToken))
            .Where(list => list.IsEnabled)
            .OrderBy(list => list.DisplayText, StringComparer.CurrentCultureIgnoreCase)
            .Select(list => new OutreachAudienceOption(list.ItemId, list.DisplayText ?? list.Name, IsAvailable: true))];

    /// <inheritdoc/>
    /// <remarks>
    /// Sending to everyone on a list is for the people who manage the lists, not for everyone who may send group messages
    /// or campaigns.
    /// </remarks>
    public async Task<bool> CanSendAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => user is not null && await _authorizationService.AuthorizeAsync(user, MailingListsPermissions.ManageMailingLists);

    /// <inheritdoc/>
    public async Task<OutreachAudienceOption> FindAsync(string id, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(id) || await _lists.FindByIdAsync(id, cancellationToken) is not { } list
            ? null
            : new OutreachAudienceOption(list.ItemId, list.DisplayText ?? list.Name, list.IsEnabled);

    /// <inheritdoc/>
    public async Task<bool> ConfigureAsync(OutreachRun run, string id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (string.IsNullOrEmpty(id) || await _lists.FindByIdAsync(id, cancellationToken) is not { IsEnabled: true } list)
        {
            return false;
        }

        run.AudienceSource = MailingListsConstants.OutreachAudienceSource;
        run.Properties[MailingListsConstants.OutreachListIdProperty] = list.ItemId;

        // A newsletter is marketing: the person's "stop all marketing" and the suppression list skip them, by address.
        run.ConsentChannel = ConsentChannels.Email;
        run.ConsentContactKind = null;
        run.ConsentPurpose = ConsentPurposes.Marketing;

        // Each e-mail's unsubscribe link leaves this list only, as the list's own e-mails' do.
        run.Properties[OutreachConstants.UnsubscribeScopeKindProperty] = MailingListsConstants.UnsubscribeScopeKind;
        run.Properties[OutreachConstants.UnsubscribeScopeIdProperty] = list.ItemId;

        return true;
    }
}
