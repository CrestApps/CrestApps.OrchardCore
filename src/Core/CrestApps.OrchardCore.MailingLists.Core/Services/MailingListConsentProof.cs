using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Builds a member's proof of consent: the membership, the evidence of consent and the history, in one JSON document an
/// admin downloads for a mail provider or a regulator. The addresses appear the way they are kept: as they are when kept
/// as they are or encrypted, as a hash when hashed.
/// </summary>
public sealed class MailingListConsentProof
{
    private readonly MailingListConsentAddresses _addresses;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListConsentProof"/> class.
    /// </summary>
    /// <param name="addresses">The evidence addresses.</param>
    public MailingListConsentProof(MailingListConsentAddresses addresses)
    {
        _addresses = addresses;
    }

    /// <summary>
    /// Builds the proof.
    /// </summary>
    /// <param name="list">The member's list.</param>
    /// <param name="member">The member.</param>
    /// <param name="addedByName">The name of the admin who added the member, when one did.</param>
    /// <param name="history">The member's history, oldest first.</param>
    /// <param name="exportedUtc">When the proof is made (UTC).</param>
    /// <param name="exportedBy">Who makes it.</param>
    /// <returns>The proof.</returns>
    public async Task<JsonObject> BuildAsync(MailingList list, MailingListMember member, string addedByName, IEnumerable<MailingListConsentHistoryEntry> history, DateTime exportedUtc, string exportedBy)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(member);

        var evidence = member.Consent;
        var mode = await _addresses.GetModeAsync();

        return new JsonObject
        {
            ["exportedUtc"] = Format(exportedUtc),
            ["exportedBy"] = exportedBy,
            ["list"] = new JsonObject
            {
                ["id"] = list.ItemId,
                ["name"] = list.DisplayText ?? list.Name,
            },
            ["member"] = new JsonObject
            {
                ["id"] = member.ItemId,
                ["email"] = member.Contact?.Email ?? member.NormalizedEmail,
                ["name"] = member.Contact?.Name,
                ["status"] = member.Status.ToString(),
                ["statusChangedUtc"] = Format(member.StatusChangedUtc),
                ["signedUpUtc"] = Format(member.CreatedUtc),
                ["subscribedUtc"] = Format(member.SubscribedUtc),
                ["unsubscribedUtc"] = Format(member.UnsubscribedUtc),
                ["addressVerifiedUtc"] = Format(member.EmailVerifiedUtc),
                ["source"] = member.Source,
                ["sourceName"] = member.SourceName,
            },
            ["consent"] = evidence is null ? null : new JsonObject
            {
                ["text"] = evidence.Text,
                ["textVersion"] = evidence.TextVersion,
                ["where"] = evidence.Form,
                ["agreedUtc"] = Format(evidence.AgreedUtc),
                ["signUpAddress"] = Address(evidence.SignUpAddress ?? Legacy(evidence.ClientAddress)),
                ["signUpUserAgent"] = evidence.SignUpUserAgent,
                ["addedBy"] = string.IsNullOrEmpty(evidence.AddedByUserId) ? null : new JsonObject
                {
                    ["userId"] = evidence.AddedByUserId,
                    ["userName"] = addedByName,
                },
                ["confirmationSentUtc"] = Format(evidence.ConfirmationSentUtc),
                ["confirmedUtc"] = Format(evidence.ConfirmedUtc),
                ["confirmedAddress"] = Address(evidence.ConfirmedAddress),
                ["confirmedUserAgent"] = evidence.ConfirmedUserAgent,
            },
            ["addressStorage"] = mode.ToString(),
            ["history"] = new JsonArray([.. (history ?? []).Select(entry => (JsonNode)new JsonObject
            {
                ["utc"] = Format(entry.CreatedUtc),
                ["by"] = entry.Author,
                ["what"] = entry.Body,
            })]),
        };
    }

    private JsonObject Address(StoredRemoteAddress stored)
    {
        if (string.IsNullOrEmpty(stored?.Value))
        {
            return null;
        }

        return stored.Mode == RemoteAddressStorageMode.Hashed
            ? new JsonObject { ["kept"] = stored.Mode.ToString(), ["hash"] = stored.Value }
            : new JsonObject { ["kept"] = stored.Mode.ToString(), ["address"] = _addresses.Reveal(stored) };
    }

    private static StoredRemoteAddress Legacy(string address)
        => string.IsNullOrWhiteSpace(address) ? null : new StoredRemoteAddress { Mode = RemoteAddressStorageMode.PlainText, Value = address };

    private static string Format(DateTime? utc)
        => utc is { } value ? DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture) : null;
}

/// <summary>
/// One entry of a member's history in the proof of consent.
/// </summary>
/// <param name="CreatedUtc">When it happened (UTC).</param>
/// <param name="Author">Who did it: an admin's name, or the site.</param>
/// <param name="Body">What happened.</param>
public sealed record MailingListConsentHistoryEntry(DateTime CreatedUtc, string Author, string Body);
