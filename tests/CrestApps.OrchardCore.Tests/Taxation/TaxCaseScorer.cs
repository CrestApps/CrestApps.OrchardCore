using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// A tax case: what a pay is, and the taxes an official calculator or document gives for it. Cases kept out of the
/// repository are files of a list of these (docs/engineering/payroll/tax-cases.md).
/// </summary>
internal sealed class TaxCase
{
    /// <summary>Gets or sets the jurisdiction the case is a check of, such as US-PA.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the pay, as Payroll asks a tax provider about it.</summary>
    public IncomeTaxRequest Request { get; set; }

    /// <summary>Gets or sets the amount of each tax code; a code that must give nothing is 0.</summary>
    public Dictionary<string, decimal> Expected { get; set; } = [];

    /// <summary>Gets or sets how far an amount may be off, such as 0.50 where the source rounds to a dollar.</summary>
    public decimal Tolerance { get; set; }
}

/// <summary>
/// Runs tax cases through a provider and says only how many passed, by jurisdiction, so whoever builds the rules can't
/// read a held-back case from the result.
/// </summary>
internal static class TaxCaseScorer
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>The environment variable with the folder of the held-back cases.</summary>
    public const string FolderVariable = "PAYROLL_TAX_CASES";

    public static List<TaxCase> Read(string json)
        => JsonSerializer.Deserialize<List<TaxCase>>(json, _options) ?? [];

    public static async Task<IReadOnlyDictionary<string, (int Passed, int Total)>> ScoreAsync(IIncomeTaxProvider provider, IEnumerable<TaxCase> cases, CancellationToken cancellationToken)
    {
        var scores = new SortedDictionary<string, (int Passed, int Total)>(StringComparer.Ordinal);

        foreach (var item in cases)
        {
            var score = scores.GetValueOrDefault(item.Jurisdiction);

            scores[item.Jurisdiction] = (score.Passed + (await PassesAsync(provider, item, cancellationToken) ? 1 : 0), score.Total + 1);
        }

        return scores;
    }

    public static string Report(IReadOnlyDictionary<string, (int Passed, int Total)> scores)
        => string.Join('\n', scores.Select(score => string.Create(CultureInfo.InvariantCulture, $"{score.Key}: {score.Value.Passed} of {score.Value.Total}")));

    private static async Task<bool> PassesAsync(IIncomeTaxProvider provider, TaxCase item, CancellationToken cancellationToken)
    {
        IncomeTaxResult result;

        try
        {
            result = await provider.CalculateAsync(item.Request, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The message could hold the case's figures: a case that can't be worked out only fails.
            return false;
        }

        // A tax the provider couldn't work out is not one that comes to nothing.
        return !result.Problems.Any(problem => item.Expected.ContainsKey(problem.TaxCode ?? string.Empty))
            && item.Expected.All(tax => Math.Abs(result.Lines.Where(line => line.TaxCode == tax.Key).Sum(line => Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero)) - tax.Value) <= item.Tolerance);
    }
}
