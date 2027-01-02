using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Reads, checks and describes the records child tenants belong to. The record can be of any kind another module
/// registers with the record directory; this module knows none of them.
/// </summary>
public sealed class ChildTenantOwnerService
{
    /// <summary>
    /// The choice of the edit screen that takes the owner away.
    /// </summary>
    public const string NoOwner = "-none";

    /// <summary>
    /// The choice of the edit screen that keeps an owner the user may not see.
    /// </summary>
    public const string CurrentOwner = "-current";

    private readonly IRecordDirectory _directory;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantOwnerService"/> class.
    /// </summary>
    /// <param name="directory">The record directory.</param>
    /// <param name="localizerFactory">The localizer factory, to name the kinds of record.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChildTenantOwnerService(
        IRecordDirectory directory,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<ChildTenantOwnerService> stringLocalizer)
    {
        _directory = directory;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes a reference the way it is stored: with the kind spelled as its module spells it, so the same record is
    /// always the same owner.
    /// </summary>
    /// <param name="owner">The reference.</param>
    public RecordRef Normalize(RecordRef owner)
    {
        if (owner.IsEmpty)
        {
            return default;
        }

        var kind = owner.Kind.Trim();

        return new RecordRef(_directory.GetSource(kind)?.Kind ?? kind, owner.Id.Trim());
    }

    /// <summary>
    /// Reads a reference written as <c>Kind:Id</c>.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="owner">The reference.</param>
    /// <returns><see langword="true"/> when the text names a record.</returns>
    public bool TryRead(string value, out RecordRef owner)
    {
        owner = RecordRef.TryParse(value?.Trim(), out var record)
            ? Normalize(record)
            : default;

        return !owner.IsEmpty;
    }

    /// <summary>
    /// Checks that a child tenant can belong to a record.
    /// </summary>
    /// <param name="owner">The reference. An empty one is valid: the child tenant belongs to no record.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>Why it cannot, or <see langword="null"/>.</returns>
    public async Task<string> ValidateAsync(RecordRef owner, CancellationToken cancellationToken = default)
    {
        if (owner.IsEmpty)
        {
            return null;
        }

        if (owner.Kind.Length > ChildTenantOwnerLimits.KindLength || owner.Id.Length > ChildTenantOwnerLimits.IdLength)
        {
            return S["The owner is not valid: its kind can have at most {0} characters and its ID at most {1}.", ChildTenantOwnerLimits.KindLength, ChildTenantOwnerLimits.IdLength];
        }

        // A kind no enabled module registers cannot be looked up, and its module may be turned on later.
        return _directory.GetSource(owner.Kind) is not null && await _directory.GetSummaryAsync(owner, cancellationToken) is null
            ? S["The owner '{0}' was not found.", owner]
            : null;
    }

    /// <summary>
    /// Gets whether a user may see a record, and so link a child tenant to it.
    /// </summary>
    /// <param name="owner">The reference.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the check.</param>
    public async Task<bool> CanViewAsync(RecordRef owner, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => !owner.IsEmpty &&
            user is not null &&
            _directory.GetSource(owner.Kind) is { } source &&
            await source.CanSearchAsync(user, cancellationToken) &&
            await source.CanViewAsync(user, owner.Id, cancellationToken);

    /// <summary>
    /// Describes the records child tenants belong to, naming only those the user may see.
    /// </summary>
    /// <param name="owners">The references. Empty ones are left out.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    public async Task<IReadOnlyDictionary<RecordRef, ChildTenantOwner>> DescribeAsync(
        IEnumerable<RecordRef> owners,
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owners);

        var records = owners.Where(owner => !owner.IsEmpty).Distinct().ToList();
        var visible = new List<RecordRef>();

        foreach (var record in records)
        {
            if (await CanViewAsync(record, user, cancellationToken))
            {
                visible.Add(record);
            }
        }

        var summaries = visible.Count == 0
            ? new Dictionary<RecordRef, RecordSummary>()
            : await _directory.GetSummariesAsync(visible, cancellationToken);

        return records.ToDictionary(record => record, record => summaries.TryGetValue(record, out var summary)
            ? new ChildTenantOwner
            {
                Record = record,
                IsVisible = true,
                KindName = _localizerFactory.Localize(_directory.GetSource(record.Kind).DisplayName),
                Title = summary.Title,
                Url = summary.AdminUrl,
            }
            : new ChildTenantOwner { Record = record });
    }

    /// <summary>
    /// Describes the record a child tenant belongs to, naming it only when the user may see it.
    /// </summary>
    /// <param name="owner">The reference.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The description, or <see langword="null"/> when the reference is empty.</returns>
    public async Task<ChildTenantOwner> DescribeAsync(RecordRef owner, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => owner.IsEmpty ? null : (await DescribeAsync([owner], user, cancellationToken))[owner];

    /// <summary>
    /// Reads the owner a user chose on the edit screen. A user can link a child tenant only to a record they may see.
    /// </summary>
    /// <param name="choice">
    /// The kind of record that was picked, or <see cref="NoOwner"/> or <see cref="CurrentOwner"/>. Without a choice the
    /// owner stays as it is.
    /// </param>
    /// <param name="values">The picked record of each kind, by kind, written as <c>Kind:Id</c>.</param>
    /// <param name="current">The owner now.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The owner, or why the choice is refused.</returns>
    public async Task<(RecordRef Owner, string Error)> ReadChoiceAsync(
        string choice,
        IReadOnlyDictionary<string, string> values,
        RecordRef current,
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(choice) || choice == CurrentOwner)
        {
            return (current, null);
        }

        if (choice == NoOwner)
        {
            return (default, null);
        }

        if (values?.GetValueOrDefault(choice) is not { } value ||
            !TryRead(value, out var owner) ||
            !string.Equals(owner.Kind, choice, StringComparison.OrdinalIgnoreCase))
        {
            return (current, S["Choose the record this belongs to, or choose no owner."]);
        }

        if (owner == Normalize(current))
        {
            return (current, null);
        }

        return await CanViewAsync(owner, user, cancellationToken)
            ? (owner, await ValidateAsync(owner, cancellationToken))
            : (current, S["The chosen owner is not available."]);
    }

    /// <summary>
    /// Returns the kinds of record the user may pick an owner from.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the checks.</param>
    /// <returns>The kinds with their names, ordered by name.</returns>
    public async Task<IReadOnlyList<(string Kind, string Name)>> GetPickableKindsAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => (await _directory.GetSearchableSourcesAsync(user, cancellationToken))
            .Select(source => (source.Kind, Name: _localizerFactory.Localize(source.DisplayName).Value))
            .OrderBy(kind => kind.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
