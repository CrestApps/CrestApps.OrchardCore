using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// The changes the member service makes to a member, kept apart so each rule reads on its own.
/// </summary>
internal static class MailingListMemberChanges
{
    internal static string LockKey(string listId, string normalizedEmail)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail ?? string.Empty));

        return $"MailingLists:Member:{listId}:{Convert.ToHexString(hash, 0, 12)}";
    }

    internal static string NewNonce()
        => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    // Trimmed and cut to the index column, so the members list filter and the reports group on the whole name.
    internal static string CleanSourceName(string sourceName)
        => string.IsNullOrWhiteSpace(sourceName) ? null : MailingListsIndexSchema.Cut(sourceName.Trim(), MailingListsIndexSchema.SourceLength);

    internal static void ApplySignUp(MailingListMember member, MailingList list, MailingListSubscribeRequest request, DateTime now, StoredRemoteAddress signUpAddress)
    {
        var contact = member.Contact ?? new ContactInfo();

        member.Contact = contact with
        {
            Email = request.Email.Trim(),
            Name = string.IsNullOrWhiteSpace(request.Name) ? contact.Name : request.Name.Trim(),
        };

        member.Source = string.IsNullOrWhiteSpace(request.Source) ? member.Source : request.Source;
        member.SourceId = string.IsNullOrWhiteSpace(request.SourceId) ? member.SourceId : request.SourceId;

        // Where the person first signed up stays, so sign-ups can be compared by where they came from.
        member.SourceName ??= CleanSourceName(request.SourceName);
        member.UserId = string.IsNullOrEmpty(request.UserId) ? member.UserId : request.UserId;
        member.Consent = new MailingListConsentEvidence
        {
            Text = list.ConsentText,
            // A text kept before versions were counted is the list's first.
            TextVersion = list.ConsentText is null ? 0 : Math.Max(list.ConsentTextVersion, 1),
            Form = string.IsNullOrWhiteSpace(request.ConsentForm) ? request.SourceId : request.ConsentForm,
            AgreedUtc = now,
            SignUpAddress = signUpAddress,
            SignUpUserAgent = MailingListConsentAddresses.CleanUserAgent(request.UserAgent),
            AddedByUserId = string.IsNullOrEmpty(request.AddedByUserId) ? null : request.AddedByUserId,
        };
    }

    internal static bool ApplyProfile(MailingListMember member, MailingListProviderChange change)
    {
        var changed = false;

        member.Contact ??= new ContactInfo();

        if (!string.IsNullOrWhiteSpace(change.Name) && !string.Equals(member.Contact.Name, change.Name.Trim(), StringComparison.Ordinal))
        {
            member.Contact = member.Contact with { Name = change.Name.Trim() };
            changed = true;
        }

        if (!string.IsNullOrEmpty(change.ProviderMemberId) && !string.Equals(member.ProviderMemberId, change.ProviderMemberId, StringComparison.Ordinal))
        {
            member.ProviderMemberId = change.ProviderMemberId;
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(change.Reason) && change.Status is MailingListMemberStatus.Unsubscribed or MailingListMemberStatus.Cleaned)
        {
            member.UnsubscribeReason = change.Reason.Trim();
        }

        return changed;
    }

    internal static void Move(MailingListMember member, MailingListMemberStatus status, DateTime whenUtc)
    {
        member.Status = status;
        member.StatusChangedUtc = whenUtc;

        switch (status)
        {
            case MailingListMemberStatus.Subscribed:
                member.SubscribedUtc = whenUtc;
                member.UnsubscribeReason = null;
                break;

            case MailingListMemberStatus.Unsubscribed:
            case MailingListMemberStatus.Cleaned:
                member.UnsubscribedUtc = whenUtc;

                // Links sent before the member left never bring them back.
                member.VerificationNonce = null;
                break;
        }
    }

    internal static MailingListMemberContext Context(MailingListMember member, MailingList list, MailingListMemberStatus? previous, string source, bool silent, string actorUserId = null)
        => new()
        {
            Member = member,
            List = list,
            PreviousStatus = previous,
            Source = source,
            Silent = silent,
            ActorUserId = string.IsNullOrEmpty(actorUserId) ? null : actorUserId,
        };

    // The request the person confirmed from: a click on Confirm, or the sign-up their own confirmed account proved.
    internal static void RecordConfirmation(MailingListMember member, DateTime now, StoredRemoteAddress address, string userAgent)
    {
        member.Consent ??= new MailingListConsentEvidence { AgreedUtc = now };
        member.Consent.ConfirmedUtc = now;
        member.Consent.ConfirmedAddress = address;
        member.Consent.ConfirmedUserAgent = MailingListConsentAddresses.CleanUserAgent(userAgent);
    }

    internal static bool IsActive(MailingListMember member)
        => member?.Status is MailingListMemberStatus.Pending or MailingListMemberStatus.Subscribed;

    // A member who unsubscribed, or one who left and whose new sign-up still waits for its confirmation (Move keeps when
    // they left). A cleaned member has its own rule.
    internal static bool LeftTheList(MailingListMember member)
        => member?.Status == MailingListMemberStatus.Unsubscribed
            || (member?.Status == MailingListMemberStatus.Pending && member.UnsubscribedUtc is not null);

    internal static string SourceTag(string source)
        => source switch
        {
            MailingListMemberSources.Widget or MailingListMemberSources.Admin or MailingListMemberSources.Import or MailingListMemberSources.Api
                or MailingListMemberSources.Workflow or MailingListMemberSources.Provider or MailingListMemberSources.UnsubscribeLink
                or MailingListMemberSources.Consent or MailingListMemberSources.Retention => source,
            _ => CrestAppsOrchardCoreTelemetry.Other,
        };
}
