namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// What became of an action a person took on a return.
/// </summary>
/// <param name="Succeeded">Whether it was done.</param>
/// <param name="Item">The return as it stands, or <see langword="null"/> when there is none.</param>
/// <param name="Message">Why it was not done, or <see langword="null"/>.</param>
public sealed record AchReturnActionResult(bool Succeeded, AchReturnItem Item, string Message = null);
