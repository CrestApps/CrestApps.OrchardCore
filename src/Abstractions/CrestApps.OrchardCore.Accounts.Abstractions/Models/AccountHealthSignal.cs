namespace CrestApps.OrchardCore.Accounts.Models;

/// <summary>
/// One measure of how an account is doing, from 0 (bad) to 100 (good), with why, such as "3 tickets open".
/// </summary>
/// <param name="Key">The signal's key, unique among the signals, such as <c>tickets.open</c>; its weight is kept by it.</param>
/// <param name="Name">The signal's name, as shown on the health card.</param>
/// <param name="Score">The score, from 0 to 100.</param>
/// <param name="Reason">Why the score is what it is.</param>
public sealed record AccountHealthSignal(string Key, string Name, int Score, string Reason);
