using CrestApps.Core.Security;
using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Keeps the addresses of every member's consent evidence the way the Mailing Lists settings say: an address an earlier
/// version kept as it is, and every address when the setting changes. A hashed address stays hashed (a hash can't give
/// the address back) unless the setting keeps none. Each member is changed under its lock, read again under it, so a
/// sign-up or a confirmation in between is never saved over.
/// </summary>
public sealed class MailingListConsentAddressesStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "MailingLists.ConsentAddresses";

    private const int PageSize = 100;

    private readonly ISession _session;
    private readonly IMailingListMemberStore _members;
    private readonly MailingListConsentAddresses _addresses;
    private readonly IDistributedLock _locks;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListConsentAddressesStep"/> class.
    /// </summary>
    /// <param name="session">The session the members are paged and saved through.</param>
    /// <param name="members">The member store, to read a member again under its lock.</param>
    /// <param name="addresses">The evidence addresses, the way the settings say.</param>
    /// <param name="locks">The distributed lock of the members.</param>
    public MailingListConsentAddressesStep(
        ISession session,
        IMailingListMemberStore members,
        MailingListConsentAddresses addresses,
        IDistributedLock locks)
    {
        _session = session;
        _members = members;
        _addresses = addresses;
        _locks = locks;
    }

    /// <inheritdoc/>
    public string Name
        => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var mode = await _addresses.GetModeAsync();

        // The cursor is the mode and the last member done. When the setting changed while the step ran, the members it
        // already went through are kept the old way, so it starts again.
        var (cursorMode, after) = ReadCursor(context.Cursor);

        if (!string.Equals(cursorMode, mode.ToString(), StringComparison.Ordinal))
        {
            after = 0;
        }

        var page = await _session
            .Query<MailingListMember, MailingListMemberIndex>(index => index.DocumentId > after, collection: MailingListsConstants.CollectionName)
            .OrderBy(index => index.DocumentId)
            .Take(PageSize)
            .ListAsync(cancellationToken);

        var members = page.ToList();

        foreach (var loaded in members)
        {
            if (loaded.Consent is not null)
            {
                await KeepAsync(loaded, mode, cancellationToken);
            }

            after = loaded.Id;
        }

        context.Cursor = mode + ":" + after.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return members.Count < PageSize;
    }

    private static (string Mode, long After) ReadCursor(string cursor)
    {
        var colon = cursor?.IndexOf(':') ?? -1;

        return colon > 0 && long.TryParse(cursor[(colon + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var after)
            ? (cursor[..colon], after)
            : (null, 0);
    }

    private async Task KeepAsync(MailingListMember loaded, RemoteAddressStorageMode mode, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _locks.TryAcquireLockAsync(MailingListMemberChanges.LockKey(loaded.ListId, loaded.NormalizedEmail), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));

        if (!locked)
        {
            throw new TimeoutException("A member is being changed; the step runs again.");
        }

        await using (locker)
        {
            var member = await _members.FindCommittedAsync(loaded, cancellationToken);
            var evidence = member?.Consent;

            if (evidence is null)
            {
                return;
            }

            var changed = false;

            if (!string.IsNullOrWhiteSpace(evidence.ClientAddress))
            {
                evidence.SignUpAddress ??= await _addresses.StoreAsync(evidence.ClientAddress, cancellationToken);
                evidence.ClientAddress = null;
                changed = true;
            }

            var signUp = _addresses.Convert(evidence.SignUpAddress, mode);
            var confirmed = _addresses.Convert(evidence.ConfirmedAddress, mode);

            changed |= !ReferenceEquals(signUp, evidence.SignUpAddress) || !ReferenceEquals(confirmed, evidence.ConfirmedAddress);

            if (!changed)
            {
                return;
            }

            evidence.SignUpAddress = signUp;
            evidence.ConfirmedAddress = confirmed;

            await _session.SaveAsync(member, checkConcurrency: false, collection: MailingListsConstants.CollectionName, cancellationToken: cancellationToken);

            // Committed before the lock is let go, as the member service does: a confirmation waiting for the lock then
            // reads the member kept the new way, and can't save the old way back over it.
            await _session.SaveChangesAsync(cancellationToken);
        }
    }
}
