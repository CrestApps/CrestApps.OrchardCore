using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Accepts the differences a comparison found, and signs a comparison off.
/// </summary>
public interface IMoodleComparisonService
{
    /// <summary>
    /// Marks the differences of a batch that somebody accepted after an earlier comparison, as long as they are the same.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="kind">The kind of the batch.</param>
    /// <param name="plans">What was found.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AcceptKnownAsync(ImportRun run, string kind, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the last comparison with a Moodle site that was not canceled.
    /// </summary>
    /// <param name="sourceSystem">The site, as in <see cref="MoodleSource.GetSourceSystem"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The comparison, or <see langword="null"/>.</returns>
    Task<ImportRun> FindLastAsync(string sourceSystem, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds who accepted differences, and why.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="entries">The differences.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The acceptances, by the id of the entry.</returns>
    Task<IReadOnlyDictionary<string, MoodleAcceptance>> FindAcceptancesAsync(ImportRun run, IReadOnlyCollection<ImportLedgerEntry> entries, CancellationToken cancellationToken = default);

    /// <summary>
    /// Accepts differences.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="records">The records, or <see langword="null"/> for all the query has.</param>
    /// <param name="query">Which differences, when no record is named.</param>
    /// <param name="explanation">Why they are accepted.</param>
    /// <param name="userId">The id of the user who accepts them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were accepted, or <see langword="null"/> when the comparison can't change any more.</returns>
    Task<int?> AcceptAsync(ImportRun run, IReadOnlyCollection<ExternalRecordKey> records, ImportLedgerQuery query, string explanation, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the acceptance of differences back.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="records">The records.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many are open again, or <see langword="null"/> when the comparison can't change any more.</returns>
    Task<int?> WithdrawAsync(ImportRun run, IReadOnlyCollection<ExternalRecordKey> records, CancellationToken cancellationToken = default);

    /// <summary>
    /// Says why a comparison can't be signed off.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>One of <see cref="MoodleSignOffErrors"/>, or <see langword="null"/> when it can.</returns>
    Task<string> FindSignOffErrorAsync(ImportRun run, CancellationToken cancellationToken = default);

    /// <summary>
    /// Signs a comparison off. What it found can't change afterwards.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="name">The name of the person who signs.</param>
    /// <param name="note">What they want to add.</param>
    /// <param name="userId">The id of the user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>One of <see cref="MoodleSignOffErrors"/>, or <see langword="null"/> when it is signed.</returns>
    Task<string> SignOffAsync(ImportRun run, string name, string note, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes why differences of records were accepted, when the person the records are about asks to be forgotten.
    /// </summary>
    /// <param name="records">What the ledger says about the records.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were deleted.</returns>
    Task<int> ForgetAsync(IReadOnlyCollection<ImportLedgerEntry> records, CancellationToken cancellationToken = default);
}
