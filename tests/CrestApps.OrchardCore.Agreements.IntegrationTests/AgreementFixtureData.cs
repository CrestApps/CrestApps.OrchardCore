using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// Reads the agreements golden fixtures in <c>tests/fixtures/psa/agreements/</c> (WP06-T00) for the tests that run on a
/// real tenant.
/// </summary>
internal static class AgreementFixtureData
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static JsonObject Case(string relativePath)
        => JsonNode.Parse(File.ReadAllText(PathOf(relativePath)))["cases"].AsArray().Single().AsObject();

    public static JsonObject MigrationInput
        => Case(Path.Combine("migration", "input.json"))["input"].AsObject();

    public static JsonObject MigrationReport
        => Case(Path.Combine("migration", "expected-report.json"))["expected"].AsObject();

    public static JsonObject MigrationRecords
        => Case(Path.Combine("migration", "expected-records.json"))["expected"].AsObject();

    public static DateTime MigrationNow
        => DateTime.Parse(MigrationInput["nowUtc"].GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    public static List<Agreement> MigrationAgreements()
        => [.. MigrationInput["agreements"].AsArray().Select(item => item.Deserialize<Agreement>(_options))];

    public static IAgreementUsageProvider MigrationUsageProvider()
        => new FixtureUsageProvider(MigrationInput["usage"].AsObject().ToDictionary(
            pair => pair.Key,
            pair => pair.Value.AsArray().Select(entry => entry.Deserialize<AgreementUsage>(_options)).ToList(),
            StringComparer.Ordinal));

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

    private sealed class FixtureUsageProvider : IAgreementUsageProvider
    {
        private readonly Dictionary<string, List<AgreementUsage>> _usage;

        public FixtureUsageProvider(Dictionary<string, List<AgreementUsage>> usage)
        {
            _usage = usage;
        }

        public string Name => "Fixture";

        public Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AgreementUsage>>(_usage.TryGetValue(agreement.ItemId, out var entries)
                ? [.. entries.Where(entry => entry.StartUtc >= fromUtc && entry.StartUtc < toUtc).Select(entry => new AgreementUsage
                {
                    Source = entry.Source,
                    SourceRef = entry.SourceRef,
                    StartUtc = entry.StartUtc,
                    Minutes = entry.Minutes,
                })]
                : []);
    }
}
