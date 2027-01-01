using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Says in the reader's words what an importer writes in the ledger as codes.
/// </summary>
public interface IImportLedgerText
{
    /// <summary>
    /// Gets the importer whose codes it knows, as in <see cref="ImportRun.Importer"/>.
    /// </summary>
    string Importer { get; }

    /// <summary>
    /// Names a kind of record, such as "People" for <c>user</c>.
    /// </summary>
    /// <param name="sourceKind">The kind.</param>
    /// <returns>The name, or <see langword="null"/> when the kind is unknown.</returns>
    LocalizedString DescribeKind(string sourceKind);

    /// <summary>
    /// Writes a reason as a sentence.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The sentence, or <see langword="null"/> when the code is unknown.</returns>
    LocalizedString DescribeReason(ImportReason reason);
}
