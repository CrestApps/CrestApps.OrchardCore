using System.Globalization;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Records;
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
    private readonly IMoneyFormatter _money;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationDescriptions"/> class.
    /// </summary>
    /// <param name="rails">The rails.</param>
    /// <param name="money">Writes amounts as the site shows them.</param>
    /// <param name="localizerFactory">Translates the names of the rails.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public PaymentAuthorizationDescriptions(
        IOptions<PaymentAuthorizationRailOptions> rails,
        IMoneyFormatter money,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<PaymentAuthorizationDescriptions> stringLocalizer)
    {
        _rails = rails.Value;
        _money = money;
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
    /// Says how often a charge is allowed, in words that fit inside a sentence.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The words.</returns>
    public string GetFrequency(PaymentAuthorizationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var count = PaymentAuthorizationMatcher.GetMaxCharges(scope);
        var firstWeek = GetDay(PaymentAuthorizationMatcher.MondayOf(scope.StartDate));

        return (scope.Frequency switch
        {
            PaymentAuthorizationFrequency.Weekly => count == 1 ? S["at most once in each week, from Monday to Sunday"] : S["at most {0} times in each week, from Monday to Sunday", count],
            PaymentAuthorizationFrequency.EveryTwoWeeks => count == 1
                ? S["at most once in each two-week period, counted from the week that starts on {0}", firstWeek]
                : S["at most {0} times in each two-week period, counted from the week that starts on {1}", count, firstWeek],
            PaymentAuthorizationFrequency.Monthly => count == 1 ? S["at most once in each calendar month"] : S["at most {0} times in each calendar month", count],
            PaymentAuthorizationFrequency.Quarterly => count == 1 ? S["at most once in each calendar quarter"] : S["at most {0} times in each calendar quarter", count],
            PaymentAuthorizationFrequency.Yearly => count == 1 ? S["at most once in each calendar year"] : S["at most {0} times in each calendar year", count],
            PaymentAuthorizationFrequency.AsNeeded => S["as payments fall due, without a limit on their number"],
            _ => S["one time only"],
        }).Value;
    }

    /// <summary>
    /// Writes the most one charge may take, with the code of the currency: several currencies share a symbol.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The amount, such as <c>$1,250.00 (USD)</c>.</returns>
    public string GetMaxAmount(PaymentAuthorizationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var amount = GetAmount(scope.MaxAmount, scope.Currency);

        return string.IsNullOrEmpty(scope.Currency) || amount.Contains(scope.Currency, StringComparison.OrdinalIgnoreCase)
            ? amount
            : S["{0} ({1})", amount, scope.Currency].Value;
    }

    /// <summary>
    /// Writes an amount the way the site shows money.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The code of the currency.</param>
    /// <returns>The amount, such as <c>$1,250.00</c>.</returns>
    public string GetAmount(decimal amount, string currency)
        => _money.Format(amount, currency, CultureInfo.CurrentUICulture);

    /// <summary>
    /// Starts words with a capital, for a value that stands alone after its label.
    /// </summary>
    /// <param name="words">The words, such as those of <see cref="GetFrequency"/>.</param>
    /// <returns>The words with a capital.</returns>
    public static string Capitalize(string words)
        => string.IsNullOrEmpty(words)
            ? words
            : string.Concat(char.ToUpper(words[0], CultureInfo.CurrentUICulture).ToString(), words.AsSpan(1));

    /// <summary>
    /// Writes a day. It has no time, so no time zone changes it.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The words.</returns>
    public static string GetDay(DateOnly day)
    {
        // The month and weekday are words, so they are in the language of the page's other words.
        var language = CultureInfo.CurrentUICulture;

        return day.ToString("D", language);
    }

    /// <summary>
    /// Gets the name of a kind of record, or its key when the module that adds it is off.
    /// </summary>
    /// <param name="source">The source of the kind, or <see langword="null"/>.</param>
    /// <param name="kind">The key of the kind.</param>
    /// <returns>The name.</returns>
    public string GetKind(IRecordSource source, string kind)
        => source is null ? kind : _localizerFactory.Localize(source.DisplayName).Value;

    /// <summary>
    /// Says what the authorization covers: the rule charges are matched with, never the description someone typed.
    /// The words fit inside a sentence.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The words.</returns>
    public string GetCoverage(PaymentAuthorizationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        return scope.SourceScope switch
        {
            PaymentAuthorizationSourceScope.Any => S["any amount owed"].Value,
            PaymentAuthorizationSourceScope.Kind => S["any record of this kind: {0}", scope.SourceName ?? scope.SourceKind].Value,
            _ => S["only this record: {0}", scope.SourceName ?? scope.Source.ToString()].Value,
        };
    }
}
