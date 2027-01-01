namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// What one person earns in a pay period.
/// </summary>
/// <param name="Staff">The key of the person.</param>
/// <param name="Lines">What their hours, salary and amounts come to, whether or not the hours can be paid already.</param>
/// <param name="PayableLines">The part of it a pay run would pay as things stand: nothing from a time sheet that isn't locked.</param>
/// <param name="Deductions">What is taken from it by pay code: fixed amounts and percents of the gross pay, not taxes.</param>
/// <param name="Blocks">Why they can't be paid yet. Empty for a person who can.</param>
public sealed record PayAnswer(
    string Staff,
    IReadOnlyList<PayLineAnswer> Lines,
    IReadOnlyList<PayLineAnswer> PayableLines,
    IReadOnlyDictionary<string, decimal> Deductions,
    IReadOnlyList<PayBlock> Blocks)
{
    /// <summary>
    /// Gets the gross pay a pay run would come to as things stand.
    /// </summary>
    public decimal Gross => PayableLines.Sum(line => line.Amount);
}
