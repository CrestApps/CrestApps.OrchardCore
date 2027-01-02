namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// A record of the accounting package, as a choice.
/// </summary>
/// <param name="Id">The id the sync sends for the record.</param>
/// <param name="Name">The record's name in the package.</param>
public sealed record AccountingRecordOption(string Id, string Name);
