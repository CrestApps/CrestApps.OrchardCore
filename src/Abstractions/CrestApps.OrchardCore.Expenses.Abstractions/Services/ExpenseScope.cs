namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// The expense reports a person may see.
/// </summary>
/// <param name="All">Whether they see every report.</param>
/// <param name="UserId">The only person whose reports they see, when not all.</param>
public sealed record ExpenseScope(bool All, string UserId);
