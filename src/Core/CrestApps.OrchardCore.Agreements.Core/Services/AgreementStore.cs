using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Stores agreements.
/// </summary>
public sealed class AgreementStore : DocumentCatalog<Agreement, AgreementIndex>
{
    private readonly Dictionary<string, (Agreement Agreement, string Json)> _stored = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _expected = new(StringComparer.Ordinal);
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public AgreementStore(ISession session)
        : this(session, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="services">The services; the ones that keep an agreement's changes use this store, so they are
    /// resolved when one is saved.</param>
    public AgreementStore(ISession session, IServiceProvider services)
        : base(session)
    {
        CollectionName = AgreementsConstants.CollectionName;
        _services = services;
    }

    /// <summary>
    /// Gets a value indicating whether a save fails when the agreement changed since it was read: two people, or a person
    /// and the hourly task, never overwrite each other's change.
    /// </summary>
    protected override bool CheckConcurrency => true;

    /// <inheritdoc/>
    protected override IReadOnlyList<string> SearchedColumns
        => [nameof(AgreementIndex.Name), nameof(AgreementIndex.Number)];

    /// <summary>
    /// Saves an agreement whose terms were only written in another shape, by a step that brings earlier records up to
    /// date: they mean what they did, so nothing is kept of the change, neither an amendment nor closed periods.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task UpdateShapeAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        _stored.Remove(agreement.ItemId);
        await UpdateAsync(agreement, cancellationToken);
    }

    /// <summary>
    /// Gives an agreement as it was read, before the changes made to it since.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <returns>A copy, or <see langword="null"/> when this store hasn't read it.</returns>
    internal Agreement StoredOf(string agreementId)
        => !string.IsNullOrEmpty(agreementId) && _stored.TryGetValue(agreementId, out var stored)
            ? JsonSerializer.Deserialize<Agreement>(stored.Json)
            : null;

    /// <summary>
    /// Says which version of an agreement a change is made to, such as the one a form was opened with. The agreement's
    /// rules refuse the change when it is another by now.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="version">The version (<see cref="AgreementChanges.VersionOf"/>); an unknown one is refused.</param>
    internal void ExpectVersion(string agreementId, string version)
        => _expected[agreementId] = version ?? string.Empty;

    /// <summary>
    /// Tells whether an agreement is still the version a change is made to.
    /// </summary>
    /// <param name="agreement">The agreement as it is stored.</param>
    /// <returns>Whether it is, or no version was named.</returns>
    internal bool IsExpectedVersion(Agreement agreement)
        => !_expected.TryGetValue(agreement.ItemId, out var version) || string.Equals(version, AgreementChanges.VersionOf(agreement), StringComparison.Ordinal);

    /// <summary>
    /// Tells whether an agreement is the one this store read, and not a copy of it.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsRead(Agreement agreement)
        => !string.IsNullOrEmpty(agreement?.ItemId) && _stored.TryGetValue(agreement.ItemId, out var stored) && ReferenceEquals(stored.Agreement, agreement);

    /// <summary>
    /// Forgets what this session read of an agreement, so it is read next from the database. Changes saved in the session
    /// but not committed yet are written first, and refused when someone else changed the agreement since.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    /// <exception cref="ConcurrencyException">Someone else changed the agreement since this session read it.</exception>
    internal async Task ForgetAsync(string agreementId, CancellationToken cancellationToken = default)
    {
        await Session.FlushAsync(cancellationToken);

        if (!string.IsNullOrEmpty(agreementId) && await Session.Query<Agreement, AgreementIndex>(index => index.ItemId == agreementId, collection: CollectionName).FirstOrDefaultAsync(cancellationToken) is { } read)
        {
            Session.Detach(read, CollectionName);
        }

        _stored.Remove(agreementId ?? string.Empty);
    }

    /// <summary>
    /// Gives the amendments of an agreement that are saved.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The amendments, in no order.</returns>
    internal async Task<IReadOnlyList<AgreementAmendment>> ListAmendmentsAsync(string agreementId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(agreementId)
            ? []
            : [.. await Session.Query<AgreementAmendment, AgreementAmendmentIndex>(index => index.AgreementId == agreementId, collection: CollectionName).ListAsync(cancellationToken)];

    /// <summary>
    /// Gives the other versions of an agreement: the ones it renewed, the nearest first, and the ones that renewed it. Only
    /// the ones near enough to share late work with it are read, unless all are asked for.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="all">Whether to give every version.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The versions.</returns>
    internal async Task<AgreementVersions> ListVersionsAsync(Agreement agreement, bool all = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        // An imported chain can be a loop.
        var seen = new HashSet<string>(StringComparer.Ordinal) { agreement.ItemId ?? string.Empty };
        var earlier = new List<Agreement>();
        var later = new List<Agreement>();

        for (var id = agreement.ParentAgreementId; !string.IsNullOrEmpty(id) && seen.Add(id) && await FindByIdAsync(id, cancellationToken) is { } version; id = version.ParentAgreementId)
        {
            if (!all && AgreementPeriods.LastDayOf(version)?.AddDays(AgreementBalanceService.LateUsageDays) < agreement.StartDate)
            {
                break;
            }

            earlier.Add(version);
        }

        for (var id = agreement.RenewedById; !string.IsNullOrEmpty(id) && seen.Add(id) && await FindByIdAsync(id, cancellationToken) is { } version; id = version.RenewedById)
        {
            if (!all && AgreementPeriods.LastDayOf(agreement)?.AddDays(AgreementBalanceService.LateUsageDays) < version.StartDate)
            {
                break;
            }

            later.Add(version);
        }

        return new AgreementVersions(earlier, later);
    }

    /// <inheritdoc/>
    protected override ValueTask LoadingAsync(Agreement record)
    {
        // The session gives the same instance again when it is read twice: only the first reading is what is stored.
        if (!_stored.TryGetValue(record.ItemId, out var stored) || !ReferenceEquals(stored.Agreement, record))
        {
            _stored[record.ItemId] = (record, JsonSerializer.Serialize(record));
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    protected override async ValueTask SavingAsync(Agreement record)
    {
        if (_stored.TryGetValue(record.ItemId, out var stored) && ReferenceEquals(stored.Agreement, record) && _services?.GetService<AgreementChanges>() is { } changes)
        {
            await changes.KeepAsync(JsonSerializer.Deserialize<Agreement>(stored.Json), record);
        }

        _stored[record.ItemId] = (record, JsonSerializer.Serialize(record));
    }

    /// <summary>
    /// Finds an agreement by its number, the one rule every caller uses: the number as written (SA-00042, in any case),
    /// or just its digits (42).
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreement, or <see langword="null"/>.</returns>
    public async ValueTask<Agreement> FindByNumberAsync(string number, CancellationToken cancellationToken = default)
    {
        if (NormalizeNumber(number) is not { } normalized)
        {
            return null;
        }

        var agreement = await Session.Query<Agreement, AgreementIndex>(index => index.Number == normalized, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return agreement is null ? null : await LoadedAsync(agreement);
    }

    /// <inheritdoc/>
    protected override ValueTask PagingAsync<TQuery>(IQuery<Agreement> query, TQuery context)
    {
        // A list limited to some accounts (plan 16.2) reads only their agreements.
        if (context is AgreementListQueryContext { AccountIds: { } accountIds })
        {
            var ids = accountIds.ToArray();

            query.With<AgreementIndex>(index => index.AccountId.IsIn(ids));
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Finds an account's agreement by its name, as an import names it. The latest version wins when renewals share the
    /// name.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="name">The agreement's name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreement, or <see langword="null"/>.</returns>
    public async ValueTask<Agreement> FindByAccountAndNameAsync(string accountId, string name, CancellationToken cancellationToken = default)
    {
        var text = name?.Trim();

        if (string.IsNullOrEmpty(accountId) || string.IsNullOrEmpty(text))
        {
            return null;
        }

        var agreement = await Session.Query<Agreement, AgreementIndex>(index => index.AccountId == accountId && index.Name == text, collection: CollectionName)
            .OrderByDescending(index => index.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);

        return agreement is null ? null : await LoadedAsync(agreement);
    }

    /// <summary>
    /// Writes a number as agreements are numbered: digits alone get the prefix and five digits (42 is SA-00042), and any
    /// other text is upper-cased.
    /// </summary>
    /// <param name="number">The number as given.</param>
    /// <returns>The number as stored, or <see langword="null"/> for an empty text.</returns>
    public static string NormalizeNumber(string number)
    {
        var text = number?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.All(char.IsAsciiDigit) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? AgreementsConstants.NumberPrefix + value.ToString("D5", CultureInfo.InvariantCulture)
            : text.ToUpperInvariant();
    }
}

/// <summary>
/// The other versions of an agreement.
/// </summary>
/// <param name="Earlier">The ones it renewed, the nearest first.</param>
/// <param name="Later">The ones that renewed it, the nearest first.</param>
internal sealed record AgreementVersions(IReadOnlyList<Agreement> Earlier, IReadOnlyList<Agreement> Later)
{
    /// <summary>
    /// An agreement that was never renewed.
    /// </summary>
    public static readonly AgreementVersions None = new([], []);

    /// <summary>
    /// Tells whether a renewal goes on with an entitlement, and so counts the usage logged late for it. One canceled before
    /// it started goes on with nothing, and one that removed the entitlement counts no more of it.
    /// </summary>
    /// <param name="entitlement">The entitlement.</param>
    /// <returns>Whether one does.</returns>
    public bool GoesOn(AgreementEntitlement entitlement)
        => Later.Any(version => !(AgreementPeriods.LastDayOf(version) < version.StartDate)
            && AgreementBalanceService.EntitlementsOf(version).Any(candidate => candidate.Kind == entitlement.Kind && string.Equals(candidate.Id, entitlement.Id, StringComparison.Ordinal)));
}

/// <summary>
/// The query of a list of agreements limited to some accounts: the accounts a user looks after (plan 16.2).
/// </summary>
public sealed class AgreementListQueryContext : QueryContext
{
    /// <summary>
    /// Gets or sets the accounts whose agreements are listed, or <see langword="null"/> for every account.
    /// </summary>
    public IReadOnlyCollection<string> AccountIds { get; set; }
}
