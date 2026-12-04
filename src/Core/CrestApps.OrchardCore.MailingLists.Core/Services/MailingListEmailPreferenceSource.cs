using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Puts the mailing lists on the e-mail preferences page: every list the address is on, each with a switch, and the lists
/// offered there to everyone (<see cref="MailingList.ShowOnPreferencesPage"/>). Turning a list on signs the address up
/// through the list's rules, so a person who left it, or a list that confirms sign-ups, asks for a confirmation by e-mail.
/// </summary>
public sealed class MailingListEmailPreferenceSource : IEmailPreferenceSource
{
    private readonly IMailingListManager _lists;
    private readonly IMailingListMemberStore _members;

    // Resolved when needed: the member service reads the consent sources, which reach this source's own services.
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListEmailPreferenceSource"/> class.
    /// </summary>
    /// <param name="lists">The lists.</param>
    /// <param name="members">The members.</param>
    /// <param name="services">The services, for the member service.</param>
    public MailingListEmailPreferenceSource(IMailingListManager lists, IMailingListMemberStore members, IServiceProvider services)
    {
        _lists = lists;
        _members = members;
        _services = services;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<EmailPreferenceChoice>> ListAsync(string address, CancellationToken cancellationToken = default)
    {
        var normalized = EmailAddresses.Normalize(address);

        if (normalized is null)
        {
            return [];
        }

        var memberships = (await _members.ListByEmailAsync(normalized, cancellationToken))
            .GroupBy(member => member.ListId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var choices = new List<EmailPreferenceChoice>();

        foreach (var list in (await _lists.GetAllAsync(cancellationToken)).OrderBy(list => list.DisplayText, StringComparer.CurrentCultureIgnoreCase))
        {
            memberships.TryGetValue(list.ItemId, out var member);

            var isOn = member?.Status is MailingListMemberStatus.Subscribed or MailingListMemberStatus.Pending;

            // A list the address gets is always shown, to leave it, even when the list is off. A list it doesn't get is
            // shown only to join, so only when the list is offered.
            if (!isOn && !(list.IsEnabled && (member is not null || list.ShowOnPreferencesPage)))
            {
                continue;
            }

            choices.Add(new EmailPreferenceChoice
            {
                Scope = new UnsubscribeScope { Kind = MailingListsConstants.UnsubscribeScopeKind, Id = list.ItemId },
                Title = list.DisplayText,
                Description = list.Description,
                IsOn = isOn,
                AwaitsConfirmation = member?.Status == MailingListMemberStatus.Pending,
            });
        }

        return choices;
    }

    /// <inheritdoc/>
    public async Task<EmailPreferenceChange> SetAsync(string address, UnsubscribeScope scope, bool on, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(scope?.Kind, MailingListsConstants.UnsubscribeScopeKind, StringComparison.Ordinal) || string.IsNullOrEmpty(scope.Id))
        {
            return EmailPreferenceChange.Unchanged;
        }

        var memberService = _services.GetRequiredService<IMailingListMemberService>();

        if (!on)
        {
            return await memberService.UnsubscribeAsync(scope.Id, address, MailingListMemberSources.UnsubscribeLink, cancellationToken: cancellationToken) > 0
                ? EmailPreferenceChange.Changed
                : EmailPreferenceChange.Unchanged;
        }

        // The same evidence as a sign-up through the widget: the visitor's address (behind a reverse proxy too) and browser.
        var clientAddress = _services.GetService<IClientIPAddressAccessor>() is { } addresses
            ? (await addresses.GetIPAddressAsync())?.ToString()
            : null;
        var userAgent = _services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Headers.UserAgent.ToString();

        var result = await memberService.SubscribeAsync(new MailingListSubscribeRequest
        {
            ListId = scope.Id,
            Email = address,
            Source = MailingListMemberSources.PreferencesPage,
            ConsentForm = "/" + ConsentConstants.PreferencesPath,
            ClientAddress = clientAddress,
            UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent,
        }, cancellationToken);

        return result.Outcome switch
        {
            MailingListSubscribeOutcome.Subscribed => EmailPreferenceChange.Changed,
            MailingListSubscribeOutcome.ConfirmationSent => EmailPreferenceChange.ConfirmationSent,
            MailingListSubscribeOutcome.AlreadySubscribed => EmailPreferenceChange.Unchanged,
            _ => EmailPreferenceChange.Refused,
        };
    }
}
