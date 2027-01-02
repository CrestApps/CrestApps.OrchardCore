using CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;
using System.Diagnostics;
using System.Globalization;

namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices;

/// <summary>
/// Streams a whole generated data set once and prints the count and generation time of each record kind
/// (<c>dotnet run -c Release --project tests/CrestApps.OrchardCore.Benchmarks -- professional-services-data 0.01</c>).
/// </summary>
internal static class ProfessionalServicesReferenceDataSummary
{
    public static void Write(ProfessionalServicesReferenceDataGenerator generator, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(output);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Professional services reference data set, seed {generator.Seed}, anchored at {ProfessionalServicesReferenceDataGenerator.AnchorUtc:O}"));

        var total = Stopwatch.StartNew();
        WriteKind(output, "Staff", generator.Staff());
        WriteKind(output, "Accounts", generator.Accounts());
        WriteKind(output, "Tickets", generator.Tickets());
        WriteKind(output, "Time entries", generator.TimeEntries());
        WriteKind(output, "Projects", generator.Projects());
        WriteKind(output, "Project tasks", generator.Tasks());

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Total {total.Elapsed.TotalSeconds:N1} s"));
    }

    private static void WriteKind<T>(TextWriter output, string name, IEnumerable<T> records)
    {
        var stopwatch = Stopwatch.StartNew();
        var count = 0;

        foreach (var _ in records)
        {
            count++;
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name,-14} {count,10:N0} in {stopwatch.Elapsed.TotalMilliseconds,10:N0} ms"));
    }
}
