namespace CrestApps.OrchardCore.Accounts.Models;

/// <summary>
/// A signal a provider can give, for the weights under Settings > Accounts.
/// </summary>
/// <param name="Key">The signal's key.</param>
/// <param name="Name">The signal's name.</param>
public sealed record AccountHealthSignalDescriptor(string Key, string Name);
