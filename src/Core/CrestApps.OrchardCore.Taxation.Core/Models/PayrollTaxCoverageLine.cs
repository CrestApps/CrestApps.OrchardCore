using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// A tax of a jurisdiction in a year.
/// </summary>
/// <param name="TaxCode">The tax's code.</param>
/// <param name="Name">Its rule's name, or <see langword="null"/> without one.</param>
/// <param name="IsOptional">Whether only some payers or people owe it, so a missing rule never stops a pay run.</param>
/// <param name="MissingFrom">The first day of the year no rule covers, or <see langword="null"/> when all of it is covered.</param>
/// <param name="Evidence">How far the figures of its least checked rule were compared with official documents.</param>
/// <param name="IsVerified">Whether someone at the site checked every rule of the year.</param>
/// <param name="SourceIds">The documents the figures were read from.</param>
public sealed record PayrollTaxCoverageLine(string TaxCode, string Name, bool IsOptional, DateOnly? MissingFrom, IncomeTaxEvidence Evidence, bool IsVerified, IReadOnlyList<string> SourceIds);
