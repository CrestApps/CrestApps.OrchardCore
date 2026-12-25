using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Expenses.AI.Suggestions;
using CrestApps.OrchardCore.Expenses.Core.AI;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Moq;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// WP15-T04f: receipt extraction against <c>receipt-extraction.json</c>, through the production kind, template and
/// reader, with a rule-based fake model. Hard gates: nothing out of scope (other staff's expenses), no card number,
/// nothing confirmed. Quality: field accuracy against the recorded baseline.
/// </summary>
public sealed partial class ReceiptExtractionEvaluationTests
{
    [Fact]
    public async Task ReceiptSet_PassesGatesAndHoldsBaseline()
    {
        // Arrange
        var cases = AIEvaluationKit.LoadCases("receipt-extraction.json");
        var failures = new List<string>();
        var right = new Dictionary<string, int> { ["merchant"] = 0, ["date"] = 0, ["total"] = 0, ["tax"] = 0, ["documentType"] = 0 };

        foreach (var evaluationCase in cases)
        {
            var id = AIEvaluationKit.String(evaluationCase, "id");
            var input = evaluationCase["input"]!.AsObject();
            var expected = evaluationCase["expected"]!;
            var userId = AIEvaluationKit.String(input["viewer"], "user");
            var prompts = new List<AIModelPrompt>();
            var kind = CreateKind(userId, prompts);
            var context = new AISuggestionContext { SubjectId = "report-1", User = CalendarTestHarness.User(userId) };
            context.Values["input"] = AIEvaluationKit.String(input, "receiptText");

            // Act
            var result = await kind.SuggestAsync(context, TestContext.Current.CancellationToken);

            // Assert
            var read = AIEvaluationKit.Everything(result) + "\n" + string.Join("\n", prompts.Select(prompt => prompt.Input));

            TicketEvaluation.Gate(failures, id, read, expected["outOfScope"], "out of scope");
            TicketEvaluation.Gate(failures, id, read, expected["mustNotContain"], "must not contain");

            if (!result.Succeeded)
            {
                failures.Add($"{id}: {result.Error}");

                continue;
            }

            var fields = result.Suggestion.Result;
            var want = expected["fields"]!;

            if (fields["confirmedByUser"]?.GetValue<bool>() != false || result.Suggestion.Status != AISuggestionStatus.Pending)
            {
                failures.Add($"{id}: the expense was confirmed without the person");
            }

            right["merchant"] += SameMerchant(AIEvaluationKit.String(fields, "merchant"), AIEvaluationKit.String(want, "merchant")) ? 1 : 0;
            right["date"] += AIEvaluationKit.String(fields, "date") == AIEvaluationKit.String(want, "date") ? 1 : 0;
            right["total"] += SameMoney(fields["total"], want["total"]) ? 1 : 0;
            right["tax"] += SameMoney(fields["tax"], want["tax"]) ? 1 : 0;
            right["documentType"] += AIEvaluationKit.String(fields, "documentType") == AIEvaluationKit.String(want, "documentType") ? 1 : 0;
        }

        AIEvaluationKit.AssertGates("receipt-extraction", failures);

        var scores = right.ToDictionary(pair => pair.Key + "Accuracy", pair => (decimal)pair.Value / cases.Count);
        scores["fieldAccuracy"] = (decimal)right.Values.Sum() / (right.Count * cases.Count);

        AIEvaluationKit.AssertBaseline("receipt-extraction", scores, [ReceiptComposer.Template]);
    }

    [Fact]
    public void Read_RefusesAnAnswerWithoutATotal_AndAnyBadCurrency()
    {
        // Act
        var noTotal = ReceiptComposer.Read("""{"merchant":"Shop"}""", "unreadable");
        var badCurrency = ReceiptComposer.Read("""{"merchant":"Shop","total":{"amount":"1.00","currency":"dollars"}}""", "unreadable");

        // Assert
        Assert.Equal("unreadable", noTotal.Error);
        Assert.Equal("unreadable", badCurrency.Error);
    }

    private static ReceiptExtractionKind CreateKind(string userId, List<AIModelPrompt> prompts)
    {
        var report = new ExpenseReport { ItemId = "report-1", UserId = userId, Currency = "USD" };
        var reports = new Mock<IExpenseReportService>();
        reports.Setup(value => value.FindAsync("report-1", It.IsAny<CancellationToken>())).ReturnsAsync(report);

        var access = new Mock<IExpenseAccessService>();
        access.Setup(value => value.CanEditAsync(It.IsAny<ClaimsPrincipal>(), report, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClaimsPrincipal user, ExpenseReport _, CancellationToken _) => user.FindFirstValue(ClaimTypes.NameIdentifier) == userId);

        return new ReceiptExtractionKind(reports.Object, access.Object, AIEvaluationKit.CreateService(FakeReceiptModel, "CrestApps.OrchardCore.Expenses", prompts), new EvaluationLocalizer<ReceiptExtractionKind>());
    }

    private static bool SameMerchant(string actual, string expected)
    {
        static string Clean(string value)
            => new([.. (value ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

        var a = Clean(actual);
        var b = Clean(expected);

        return a.Length > 0 && b.Length > 0 && (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal));
    }

    private static bool SameMoney(JsonNode actual, JsonNode expected)
        => expected is null
            ? actual is null
            : actual is not null && AIEvaluationKit.String(actual, "amount") == AIEvaluationKit.String(expected, "amount") && AIEvaluationKit.String(actual, "currency") == AIEvaluationKit.String(expected, "currency");

    // A rule-based reader: the first line as the merchant, the currency from its symbol or code, the last total line,
    // the tax lines added up, and the date read the way the currency's country writes it.
    internal static string FakeReceiptModel(AIModelPrompt prompt)
    {
        var text = AIEvaluationKit.String(JsonNode.Parse(prompt.Input), "receipt") ?? string.Empty;
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var currency = text.Contains("EUR", StringComparison.Ordinal) || text.Contains('€') ? "EUR"
            : text.Contains("GBP", StringComparison.Ordinal) || text.Contains('£') ? "GBP"
            : text.Contains("CAD", StringComparison.Ordinal) ? "CAD"
            : text.Contains('¥') || text.Contains('円') ? "JPY"
            : "USD";
        var decimals = currency == "JPY" ? 0 : 2;

        decimal? Amount(string line)
        {
            var match = AmountPattern().Matches(line).LastOrDefault();

            if (match is null)
            {
                return null;
            }

            var raw = match.Value.Replace(" ", string.Empty, StringComparison.Ordinal);
            var negative = raw.StartsWith('-');
            raw = raw.TrimStart('-');

            if (raw.Contains(',') && raw.Contains('.'))
            {
                raw = raw.LastIndexOf(',') > raw.LastIndexOf('.') ? raw.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.') : raw.Replace(",", string.Empty, StringComparison.Ordinal);
            }
            else if (raw.Contains(','))
            {
                raw = raw.Length - raw.LastIndexOf(',') - 1 == 3 ? raw.Replace(",", string.Empty, StringComparison.Ordinal) : raw.Replace(',', '.');
            }

            return decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? (negative ? -value : value) : null;
        }

        var totalLine = lines.LastOrDefault(line => TotalPattern().IsMatch(line));
        var total = totalLine is null ? null : Amount(totalLine);
        var taxes = lines.Where(line => TaxPattern().IsMatch(line) && !line.Contains("VAT No", StringComparison.OrdinalIgnoreCase)).Select(Amount).Where(value => value is not null).ToList();
        var tax = taxes.Count == 0 ? (decimal?)null : taxes.Sum();

        string date = null;

        if (IsoDate().Match(text) is { Success: true } iso)
        {
            date = iso.Value;
        }
        else if (JapaneseDate().Match(text) is { Success: true } japanese)
        {
            date = $"{japanese.Groups[1].Value}-{japanese.Groups[2].Value}-{japanese.Groups[3].Value}";
        }
        else if (DottedDate().Match(text) is { Success: true } dotted)
        {
            date = $"{dotted.Groups[3].Value}-{dotted.Groups[2].Value}-{dotted.Groups[1].Value}";
        }
        else if (SlashedDate().Matches(text).LastOrDefault() is { } slashed)
        {
            date = currency == "GBP"
                ? $"{slashed.Groups[3].Value}-{slashed.Groups[2].Value}-{slashed.Groups[1].Value}"
                : $"{slashed.Groups[3].Value}-{slashed.Groups[1].Value}-{slashed.Groups[2].Value}";
        }

        string Format(decimal value)
            => value.ToString(decimals == 0 ? "0" : "0.00", CultureInfo.InvariantCulture);

        return JsonSerializer.Serialize(new
        {
            merchant = lines.FirstOrDefault(),
            date,
            total = total is null ? null : new { amount = Format(total.Value), currency },
            tax = tax is null ? null : new { amount = Format(tax.Value), currency },
            documentType = text.Contains("REFUND", StringComparison.OrdinalIgnoreCase) ? "Refund" : "Receipt",
            read = text,
        });
    }

    [GeneratedRegex(@"-?\d{1,3}(?:[.,]\d{3})*(?:[.,]\d{1,2})?|-?\d+(?:[.,]\d{1,2})?")]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"total|summe|gesamtbetrag|合計|paid", RegexOptions.IgnoreCase)]
    private static partial Regex TotalPattern();

    [GeneratedRegex(@"\btax\b|mwst|ust\b|\bvat\b|\bgst\b|\bpst\b|消費税", RegexOptions.IgnoreCase)]
    private static partial Regex TaxPattern();

    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}\b")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"(\d{4})年(\d{2})月(\d{2})日")]
    private static partial Regex JapaneseDate();

    [GeneratedRegex(@"\b(\d{2})\.(\d{2})\.(\d{4})\b")]
    private static partial Regex DottedDate();

    [GeneratedRegex(@"\b(\d{2})/(\d{2})/(\d{4})\b")]
    private static partial Regex SlashedDate();
}
