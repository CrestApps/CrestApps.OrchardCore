using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// The one-value form of a card's scope, kept in the index.
/// </summary>
public static class RateCardScopes
{
    /// <summary>
    /// Gets the key of a scope: its kind and record, such as <c>Party:Account:4k...</c>, or <c>Default:</c>.
    /// </summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <param name="scope">The record of the scope.</param>
    /// <returns>The key.</returns>
    public static string Key(string scopeKind, RecordRef scope)
    {
        var kind = string.IsNullOrEmpty(scopeKind) ? RatesConstants.ScopeKinds.Default : scopeKind;

        if (string.Equals(kind, RatesConstants.ScopeKinds.Default, StringComparison.OrdinalIgnoreCase))
        {
            return RatesConstants.ScopeKinds.Default + ":";
        }

        return scope.IsEmpty ? kind + ":" : $"{kind}:{scope.Kind}:{scope.Id}";
    }
}
