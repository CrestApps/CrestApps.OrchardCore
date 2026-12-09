using CrestApps.OrchardCore.Consent.Unsubscribe;

namespace CrestApps.OrchardCore.Consent.Core;

/// <summary>
/// Reads and changes an address's e-mail preferences through every <see cref="IEmailPreferenceSource"/>: the choices the
/// e-mail preferences page shows, the switches a person changed, and "stop all marketing e-mail". The page and the
/// self-service AI tools both go through it, so they read and change the same choices the same way.
/// </summary>
public static class EmailPreferences
{
    /// <summary>
    /// Returns the key of a choice, such as <c>MailingList:4kd…</c>, as the page's form and the AI tools name it.
    /// </summary>
    /// <param name="scope">The choice's scope.</param>
    /// <returns>The key.</returns>
    public static string Key(UnsubscribeScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        return scope.Kind + ":" + scope.Id;
    }

    /// <summary>
    /// Returns the choices of an address, source by source, in the order the page shows them.
    /// </summary>
    /// <param name="sources">The sources of the choices.</param>
    /// <param name="address">The normalized address.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The choices.</returns>
    public static async Task<IReadOnlyList<EmailPreferenceChoice>> ListAsync(IEnumerable<IEmailPreferenceSource> sources, string address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var choices = new List<EmailPreferenceChoice>();

        foreach (var source in sources)
        {
            choices.AddRange(await source.ListAsync(address, cancellationToken));
        }

        return choices;
    }

    /// <summary>
    /// Switches the address's choices the person changed: a choice switched off stops, and a choice switched on starts
    /// through its source's own rules, which may ask the person to confirm by e-mail. A choice already as wanted, or one
    /// <paramref name="wanted"/> leaves out, is not touched.
    /// </summary>
    /// <param name="sources">The sources of the choices.</param>
    /// <param name="address">The normalized address.</param>
    /// <param name="wanted">Returns whether a choice should be on, or <see langword="null"/> to leave it.</param>
    /// <param name="context">Where and by whom the change was made.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>What happened to each choice <paramref name="wanted"/> named, in the page's order.</returns>
    public static async Task<IReadOnlyList<EmailPreferenceResult>> ApplyAsync(
        IEnumerable<IEmailPreferenceSource> sources,
        string address,
        Func<EmailPreferenceChoice, bool?> wanted,
        EmailPreferenceContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(wanted);
        ArgumentNullException.ThrowIfNull(context);

        var results = new List<EmailPreferenceResult>();

        foreach (var source in sources)
        {
            foreach (var choice in await source.ListAsync(address, cancellationToken))
            {
                if (wanted(choice) is not { } wantsOn)
                {
                    continue;
                }

                var change = wantsOn == choice.IsOn
                    ? EmailPreferenceChange.Unchanged
                    : await source.SetAsync(address, choice.Scope, wantsOn, context, cancellationToken);

                results.Add(new EmailPreferenceResult(choice, wantsOn, change));
            }
        }

        return results;
    }

    /// <summary>
    /// Records that the address stops all marketing e-mail, with every consent source that keeps opt-outs.
    /// </summary>
    /// <param name="consentService">The consent service.</param>
    /// <param name="address">The normalized address.</param>
    /// <param name="source">Where the change comes from, kept with it, such as <c>unsubscribe-link</c>.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    public static Task StopAllMarketingAsync(IConsentService consentService, string address, string source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consentService);

        return consentService.RecordAsync(ConsentChannels.Email, address, new ConsentChange
        {
            OptedOut = true,
            Purpose = ConsentPurposes.Marketing,
            Source = source,
        }, cancellationToken);
    }
}

/// <summary>
/// What switching one choice did.
/// </summary>
/// <param name="Choice">The choice, as it was before the change.</param>
/// <param name="WantedOn">Whether the person wanted it on.</param>
/// <param name="Change">What happened; <see cref="EmailPreferenceChange.Unchanged"/> when it already was as wanted.</param>
public sealed record EmailPreferenceResult(EmailPreferenceChoice Choice, bool WantedOn, EmailPreferenceChange Change);
