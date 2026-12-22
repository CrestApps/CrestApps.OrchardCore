using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Puts the rail and the scope of an authorization into words, the same ones in the text payers sign and on every page.
/// </summary>
public sealed class PaymentAuthorizationDescriptions
{
    private readonly PaymentAuthorizationRailOptions _rails;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationDescriptions"/> class.
    /// </summary>
    /// <param name="rails">The rails.</param>
    /// <param name="localizerFactory">Translates the names of the rails.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public PaymentAuthorizationDescriptions(
        IOptions<PaymentAuthorizationRailOptions> rails,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<PaymentAuthorizationDescriptions> stringLocalizer)
    {
        _rails = rails.Value;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the keys and names of the rails payers can use, in the order of their names.
    /// </summary>
    /// <returns>The rails.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> GetRails()
        => [.. _rails.Rails.Keys.Select(key => KeyValuePair.Create(key, GetRail(key))).OrderBy(rail => rail.Value, StringComparer.CurrentCulture)];

    /// <summary>
    /// Gets the name of a rail, or its key when the module that adds it is off.
    /// </summary>
    /// <param name="rail">The key of the rail.</param>
    /// <returns>The name.</returns>
    public string GetRail(string rail)
        => !string.IsNullOrEmpty(rail) && _rails.Rails.TryGetValue(rail, out var found)
            ? _localizerFactory.Localize(found.DisplayName).Value
            : rail;

    /// <summary>
    /// Says how often a charge is allowed.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The words.</returns>
    public string GetFrequency(PaymentAuthorizationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var count = PaymentAuthorizationMatcher.GetMaxCharges(scope);

        return (scope.Frequency switch
        {
            PaymentAuthorizationFrequency.Weekly => count == 1 ? S["at most once in each week, from Monday to Sunday"] : S["at most {0} times in each week, from Monday to Sunday", count],
            PaymentAuthorizationFrequency.EveryTwoWeeks => count == 1 ? S["at most once in every two weeks"] : S["at most {0} times in every two weeks", count],
            PaymentAuthorizationFrequency.Monthly => count == 1 ? S["at most once in each calendar month"] : S["at most {0} times in each calendar month", count],
            PaymentAuthorizationFrequency.Quarterly => count == 1 ? S["at most once in each calendar quarter"] : S["at most {0} times in each calendar quarter", count],
            PaymentAuthorizationFrequency.Yearly => count == 1 ? S["at most once in each calendar year"] : S["at most {0} times in each calendar year", count],
            PaymentAuthorizationFrequency.AsNeeded => S["as payments fall due, without a limit on their number"],
            _ => S["one time only"],
        }).Value;
    }

    /// <summary>
    /// Says what the authorization covers.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The words.</returns>
    public string GetCoverage(PaymentAuthorizationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (!string.IsNullOrWhiteSpace(scope.SourceDescription))
        {
            return scope.SourceDescription;
        }

        return scope.SourceScope switch
        {
            PaymentAuthorizationSourceScope.Any => S["any amount owed"].Value,
            PaymentAuthorizationSourceScope.Kind => S["any record of the kind {0}", scope.SourceKind].Value,
            _ => scope.Source.ToString(),
        };
    }
}
