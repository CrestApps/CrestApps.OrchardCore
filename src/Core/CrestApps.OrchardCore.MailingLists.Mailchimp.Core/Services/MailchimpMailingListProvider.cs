using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.Localization;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.Services;

/// <summary>
/// Keeps a mailing list in a Mailchimp audience. Every push is safe to send twice: an upsert is a <c>PUT</c> on the
/// member's subscriber hash, an unsubscribe changes only an existing member, and an erase that finds no member has
/// nothing left to do. The member's id at Mailchimp is its subscriber hash.
/// </summary>
public sealed class MailchimpMailingListProvider : IMailingListProvider, IMailingListBatchProvider, IMailingListProfileFieldMapping
{
    /// <summary>
    /// How many changed members the reconciliation reads per page.
    /// </summary>
    public const int ChangesPageSize = 500;

    private readonly IMailchimpCredentialsProvider _credentialsProvider;
    private readonly MailchimpClient _client;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailchimpMailingListProvider"/> class.
    /// </summary>
    /// <param name="credentialsProvider">The tenant's Mailchimp credentials.</param>
    /// <param name="client">The Mailchimp client.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MailchimpMailingListProvider(
        IMailchimpCredentialsProvider credentialsProvider,
        MailchimpClient client,
        IStringLocalizer<MailchimpMailingListProvider> stringLocalizer)
    {
        _credentialsProvider = credentialsProvider;
        _client = client;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Name
        => MailchimpConstants.ProviderName;

    /// <inheritdoc/>
    public LocalizedString DisplayName
        => S["Mailchimp"];

    /// <inheritdoc/>
    public MailingListProviderCapabilities Capabilities
        => MailingListProviderCapabilities.ConfirmsAddresses
            | MailingListProviderCapabilities.MapsProfileFields
            | MailingListProviderCapabilities.ReportsChanges;

    /// <inheritdoc/>
    public async Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default)
        => await _credentialsProvider.GetAsync(cancellationToken) is not null;

    /// <summary>
    /// Returns the list's Mailchimp audience, or <see langword="null"/> while none is chosen: changes wait for one, and a
    /// list moved to another audience sends its members there.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>The audience's id, or <see langword="null"/>.</returns>
    public string GetDestination(MailingList list)
        => list?.GetMailchimpSettings()?.AudienceId is { } audienceId && !string.IsNullOrWhiteSpace(audienceId)
            ? audienceId.Trim()
            : null;

    /// <inheritdoc/>
    public async Task<MailingListPushResult> PushAsync(MailingList list, MailingListMember member, MailingListPushKind kind, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(member);

        var plan = MailchimpPushPlanner.Plan(list, member, kind);

        if (plan.Action == MailchimpPushAction.Skip)
        {
            return MailingListPushResult.Success(member.ProviderMemberId);
        }

        var settings = list.GetMailchimpSettings();

        if (string.IsNullOrWhiteSpace(settings.AudienceId))
        {
            return MailingListPushResult.Failure(S["The list has no Mailchimp audience. Choose one on the list's Mailchimp card."], canRetry: false);
        }

        var email = string.IsNullOrWhiteSpace(member.Contact?.Email) ? member.NormalizedEmail : member.Contact.Email.Trim();
        var subscriberHash = ResolveSubscriberHash(member, email);

        if (subscriberHash is null)
        {
            return MailingListPushResult.Failure(S["The member has no e-mail address to send to Mailchimp."], canRetry: false);
        }

        var credentials = await _credentialsProvider.GetAsync(cancellationToken);

        if (credentials is null)
        {
            return MailingListPushResult.Failure(S["Mailchimp is not set up: choose the secret that holds the API key on the mailing lists settings page."], canRetry: false);
        }

        try
        {
            switch (plan.Action)
            {
                case MailchimpPushAction.Erase:
                    await _client.DeleteMemberPermanentlyAsync(credentials, settings.AudienceId, subscriberHash, cancellationToken);
                    break;

                case MailchimpPushAction.Unsubscribe:
                    await _client.UpdateMemberStatusAsync(credentials, settings.AudienceId, subscriberHash, MailchimpMemberStatuses.Unsubscribed, cancellationToken);
                    break;

                default:
                    if (string.IsNullOrEmpty(email))
                    {
                        return MailingListPushResult.Failure(S["The member has no e-mail address to send to Mailchimp."], canRetry: false);
                    }

                    await UpsertAsync(credentials, list, member, settings, plan, email, subscriberHash, cancellationToken);
                    break;
            }
        }
        catch (MailchimpApiException exception) when (plan.Action == MailchimpPushAction.Unsubscribe
            && member.Status == MailingListMemberStatus.Cleaned
            && exception.StatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            // A member the site cleaned is unsubscribed so Mailchimp stops mailing the address. Mailchimp refuses to change
            // an address it cleaned itself, which it doesn't mail either. (An address not in the audience answers 404,
            // which the client already takes as done.) Any other refusal, such as a revoked key, fails as usual.
            return MailingListPushResult.Success(member.ProviderMemberId);
        }
        catch (MailchimpApiException exception)
        {
            return MailingListPushResult.Failure(Describe(exception), exception.IsRetryable);
        }
        catch (TimeoutRejectedException)
        {
            return MailingListPushResult.Failure(S["Mailchimp did not answer in time."], canRetry: true);
        }
        catch (BrokenCircuitException)
        {
            return MailingListPushResult.Failure(S["Calls to Mailchimp are paused for a moment after repeated failures."], canRetry: true);
        }
        catch (HttpRequestException)
        {
            return MailingListPushResult.Failure(S["Mailchimp could not be reached."], canRetry: true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return MailingListPushResult.Failure(S["Mailchimp did not answer in time."], canRetry: true);
        }

        return MailingListPushResult.Success(subscriberHash);
    }

    /// <inheritdoc/>
    public async Task<MailingListProviderChangePage> GetChangesAsync(MailingList list, DateTime sinceUtc, string cursor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);

        var settings = list.GetMailchimpSettings();

        if (string.IsNullOrWhiteSpace(settings.AudienceId))
        {
            return MailingListProviderChangePage.Empty;
        }

        // Failing here keeps the reconciliation's last run time, so no change is skipped while Mailchimp is not set up.
        var credentials = await _credentialsProvider.GetAsync(cancellationToken)
            ?? throw new InvalidOperationException("Mailchimp is not set up, so the changes of the list's audience can't be read.");

        var offset = int.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        var page = await _client.GetMembersChangedSinceAsync(credentials, settings.AudienceId, sinceUtc, offset, ChangesPageSize, cancellationToken);
        var changes = new List<MailingListProviderChange>();

        foreach (var member in page.Members)
        {
            var change = MailchimpChangeMapper.FromMember(list, member, sinceUtc);

            if (change is not null)
            {
                changes.Add(change);
            }
        }

        var next = offset + page.Members.Count;

        return new MailingListProviderChangePage
        {
            Changes = changes,
            NextCursor = page.Members.Count > 0 && next < page.TotalItems ? next.ToString(CultureInfo.InvariantCulture) : null,
        };
    }

    /// <inheritdoc/>
    public int MaxBatchSize
        => 500;

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, MailingListPushResult>> UpsertBatchAsync(MailingList list, IReadOnlyList<MailingListMember> members, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(members);

        var results = new Dictionary<string, MailingListPushResult>(StringComparer.Ordinal);
        var settings = list.GetMailchimpSettings();

        // Tags are added one member at a time, so a list with tags sends its members one by one.
        if (string.IsNullOrWhiteSpace(settings.AudienceId) || settings.Tags is { Length: > 0 }
            || await _credentialsProvider.GetAsync(cancellationToken) is not { } credentials)
        {
            return results;
        }

        var batch = new JsonArray();
        var byEmail = new Dictionary<string, MailingListMember>(StringComparer.OrdinalIgnoreCase);

        foreach (var member in members)
        {
            var plan = MailchimpPushPlanner.Plan(list, member, MailingListPushKind.Upsert);
            var email = string.IsNullOrWhiteSpace(member.Contact?.Email) ? member.NormalizedEmail : member.Contact.Email.Trim();

            // Only a member Mailchimp is asked to add with a status, and without tags of its own, goes in the batch.
            if (plan.Action != MailchimpPushAction.Upsert || string.IsNullOrEmpty(plan.StatusIfNew) || member.Tags is { Count: > 0 }
                || string.IsNullOrEmpty(email) || !byEmail.TryAdd(email, member))
            {
                continue;
            }

            var entry = new JsonObject
            {
                ["email_address"] = email,
                ["status"] = plan.StatusIfNew,
            };

            var mergeFields = BuildMergeFields(member, settings);

            if (mergeFields.Count > 0)
            {
                entry["merge_fields"] = mergeFields;
            }

            batch.Add(entry);
        }

        if (batch.Count == 0)
        {
            return results;
        }

        try
        {
            var added = await _client.AddNewMembersAsync(credentials, settings.AudienceId, batch, cancellationToken);

            foreach (var (email, _) in added)
            {
                if (byEmail.TryGetValue(email, out var member))
                {
                    results[member.ItemId] = MailingListPushResult.Success(ResolveSubscriberHash(member, email));
                }
            }
        }
        catch (Exception exception) when (exception is MailchimpApiException or HttpRequestException or TimeoutRejectedException or BrokenCircuitException)
        {
            // The members go one by one, which retries them as usual.
            results.Clear();
        }

        return results;
    }

    private async Task UpsertAsync(
        MailchimpCredentials credentials,
        MailingList list,
        MailingListMember member,
        MailchimpListSettings settings,
        MailchimpPushPlan plan,
        string email,
        string subscriberHash,
        CancellationToken cancellationToken)
    {
        // The status is set only for a new address; an address Mailchimp has keeps its status, so a retried push changes
        // nothing and never makes Mailchimp send a second confirmation e-mail.
        var body = new JsonObject
        {
            ["email_address"] = email,
            ["status_if_new"] = plan.StatusIfNew,
        };

        var mergeFields = BuildMergeFields(member, settings);

        if (mergeFields.Count > 0)
        {
            body["merge_fields"] = mergeFields;
        }

        var result = await _client.UpsertMemberAsync(credentials, settings.AudienceId, subscriberHash, body, cancellationToken);
        var followUp = MailchimpPushPlanner.FollowUpStatus(plan, result.Status);

        if (followUp is not null)
        {
            // The address was at Mailchimp already and does not receive mail there: an unsubscribed or cleaned address
            // is asked to confirm again (pending), so Mailchimp mails it only after the person says yes there too.
            await _client.UpsertMemberAsync(
                credentials,
                settings.AudienceId,
                subscriberHash,
                new JsonObject
                {
                    ["email_address"] = email,
                    ["status_if_new"] = plan.StatusIfNew,
                    ["status"] = followUp,
                },
                cancellationToken);
        }

        // The list's tags and the member's own.
        var tags = (settings.Tags ?? []).Concat(member.Tags ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        if (tags.Length > 0)
        {
            await _client.AddTagsAsync(credentials, settings.AudienceId, subscriberHash, tags, cancellationToken);
        }
    }

    private static JsonObject BuildMergeFields(
        MailingListMember member,
        MailchimpListSettings settings)
    {
        var mergeFields = new JsonObject();

        if (settings.SendNameMergeFields)
        {
            var (firstName, lastName) = MailchimpNames.Split(member.Contact?.Name);

            if (firstName is not null)
            {
                mergeFields[MailchimpNames.FirstNameTag] = firstName;
            }

            if (lastName is not null)
            {
                mergeFields[MailchimpNames.LastNameTag] = lastName;
            }
        }

        // The profile fields other features fill on the member, to the merge fields the list's settings map them to.
        foreach (var (field, tag) in settings.MergeFields ?? new Dictionary<string, string>())
        {
            if (MailchimpListSettingsExtensions.IsValidMergeTag(tag)
                && member.Fields is not null
                && member.Fields.TryGetValue(field, out var value)
                && !string.IsNullOrWhiteSpace(value))
            {
                mergeFields[tag] = value.Trim();
            }
        }

        return mergeFields;
    }

    private static string ResolveSubscriberHash(MailingListMember member, string email)
    {
        if (!string.IsNullOrWhiteSpace(email))
        {
            return MailchimpSubscriberHash.Compute(email);
        }

        // An erased member may have no address left; the hash the last push returned still names it at Mailchimp.
        return MailchimpSubscriberHash.IsHash(member.ProviderMemberId) ? member.ProviderMemberId : null;
    }

    private string Describe(MailchimpApiException exception)
        => string.IsNullOrEmpty(exception.Detail)
            ? S["Mailchimp refused the change: {0} {1}.", (int)exception.StatusCode, exception.Title ?? exception.StatusCode.ToString()]
            : S["Mailchimp refused the change: {0} {1}. {2}", (int)exception.StatusCode, exception.Title ?? exception.StatusCode.ToString(), exception.Detail];

    /// <summary>
    /// Returns whether the list's Mailchimp card maps a profile field to a merge field, so the field is sent to Mailchimp.
    /// A list with no audience sends nothing, so a value that needs to reach the person, such as a welcome code, goes by
    /// the site's e-mail instead.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="fieldName">The field's name.</param>
    /// <returns><see langword="true"/> when the list has an audience and the field has a valid merge tag.</returns>
    public bool Maps(MailingList list, string fieldName)
        => GetDestination(list) is not null
            && list.GetMailchimpSettings()?.MergeFields is { } fields
            && fieldName is not null
            && fields.TryGetValue(fieldName, out var tag)
            && MailchimpListSettingsExtensions.IsValidMergeTag(tag);
}
