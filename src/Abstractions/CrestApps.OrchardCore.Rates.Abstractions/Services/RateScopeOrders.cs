namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// The walk orders of the scopes Rates and the modules that own agreements and projects register; a module's own scope
/// picks a number between them.
/// </summary>
public static class RateScopeOrders
{
    /// <summary>A project: the most specific.</summary>
    public const int Project = 100;

    /// <summary>An agreement.</summary>
    public const int Agreement = 200;

    /// <summary>A party, such as an account.</summary>
    public const int Party = 300;

    /// <summary>A scope registered without an order: after the party, before the default card.</summary>
    public const int Default = 500;
}
