using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Reads the agreements golden fixtures in <c>tests/fixtures/psa/agreements/</c> (WP06-T00), which were written and
/// computed independently of this code, and turns the migration fixture's records into agreements and usage.
/// </summary>
internal static class AgreementFixtures
{
    /// <summary>
    /// The options the fixtures' records are read with: the names and enum values as the recipe step writes them.
    /// </summary>
    public static readonly JsonSerializerOptions RecordOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Loads the cases of a fixture file.
    /// </summary>
    /// <param name="relativePath">The file under <c>tests/fixtures/psa/agreements/</c>, such as <c>coverage.json</c>.</param>
    /// <returns>The cases.</returns>
    public static IReadOnlyList<JsonObject> LoadCases(string relativePath)
        => JsonNode.Parse(File.ReadAllText(PathOf(relativePath)))["cases"].AsArray().Select(item => item.AsObject()).ToList();

    /// <summary>
    /// Finds a fixture file above the test output folder.
    /// </summary>
    /// <param name="relativePath">The file under <c>tests/fixtures/psa/agreements/</c>.</param>
    /// <returns>The full path.</returns>
    public static string PathOf(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "agreements", relativePath);

            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException($"tests/fixtures/psa/agreements/{relativePath} was not found above the test output folder.");
    }

    /// <summary>
    /// Gets the migration fixture's input.
    /// </summary>
    public static JsonObject MigrationInput
        => LoadCases(Path.Combine("migration", "input.json")).Single()["input"].AsObject();

    /// <summary>
    /// Gets the migration fixture's expected report.
    /// </summary>
    public static JsonObject MigrationReport
        => LoadCases(Path.Combine("migration", "expected-report.json")).Single()["expected"].AsObject();

    /// <summary>
    /// Gets the migration fixture's expected records.
    /// </summary>
    public static JsonObject MigrationRecords
        => LoadCases(Path.Combine("migration", "expected-records.json")).Single()["expected"].AsObject();

    /// <summary>
    /// Reads the migration fixture's agreements.
    /// </summary>
    /// <returns>The agreements, as the recipe step would import them.</returns>
    public static List<Agreement> MigrationAgreements()
        => MigrationInput["agreements"].AsArray().Select(item => item.Deserialize<Agreement>(RecordOptions)).ToList();

    /// <summary>
    /// Gets the migration fixture's clock.
    /// </summary>
    public static DateTime MigrationNow
        => DateTime.Parse(MigrationInput["nowUtc"].GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    /// <summary>
    /// Builds the usage provider the migration fixture describes: each agreement's entries, in the range asked for.
    /// </summary>
    /// <returns>The provider.</returns>
    public static IAgreementUsageProvider MigrationUsageProvider()
    {
        var usage = MigrationInput["usage"].AsObject().ToDictionary(
            pair => pair.Key,
            pair => pair.Value.AsArray().Select(entry => entry.Deserialize<AgreementUsage>(RecordOptions)).ToList(),
            StringComparer.Ordinal);
        var provider = new Mock<IAgreementUsageProvider>();
        provider.SetupGet(value => value.Name).Returns("Fixture");
        provider.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Agreement agreement, DateTime from, DateTime to, CancellationToken _) => usage.TryGetValue(agreement.ItemId, out var entries)
                ? entries.Where(entry => entry.StartUtc >= from && entry.StartUtc < to).Select(Copy).ToList()
                : []);

        return provider.Object;
    }

    /// <summary>
    /// Reads a pure date.
    /// </summary>
    /// <param name="node">The date.</param>
    /// <returns>The date, or <see langword="null"/>.</returns>
    public static DateOnly? Date(JsonNode node)
        => node is null ? null : DateOnly.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads an instant.
    /// </summary>
    /// <param name="node">The instant.</param>
    /// <returns>The instant in UTC, or <see langword="null"/>.</returns>
    public static DateTime? Instant(JsonNode node)
        => node is null ? null : DateTime.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    /// <summary>
    /// Reads a decimal written as a number or a string.
    /// </summary>
    /// <param name="node">The value.</param>
    /// <returns>The value.</returns>
    public static decimal Decimal(JsonNode node)
        => node.GetValueKind() == JsonValueKind.String
            ? decimal.Parse(node.GetValue<string>(), NumberStyles.Number, CultureInfo.InvariantCulture)
            : node.GetValue<decimal>();

    private static AgreementUsage Copy(AgreementUsage usage)
        => new()
        {
            Source = usage.Source,
            SourceRef = usage.SourceRef,
            Description = usage.Description,
            UserId = usage.UserId,
            UserName = usage.UserName,
            StartUtc = DateTime.SpecifyKind(usage.StartUtc.ToUniversalTime(), DateTimeKind.Utc),
            Minutes = usage.Minutes,
        };
}
