using System.Text.Json;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// The register of the documents the shipped income tax rules name in <c>SourceId</c>. It ships with the rules, built from
/// the recorded facts by <c>utilities/payroll-tax/build_source_register.py</c>.
/// </summary>
public static class IncomeTaxSources
{
    private const string ResourceName = "CrestApps.OrchardCore.Taxation.Core.income-tax-sources.json";

    private static readonly Lazy<IReadOnlyDictionary<string, IncomeTaxSource>> _sources = new(Read);

    /// <summary>
    /// Finds a document.
    /// </summary>
    /// <param name="id">The id a rule names.</param>
    /// <returns>The document, or <see langword="null"/> when it isn't one of the register.</returns>
    public static IncomeTaxSource Find(string id)
        => string.IsNullOrEmpty(id) ? null : _sources.Value.GetValueOrDefault(id);

    private static Dictionary<string, IncomeTaxSource> Read()
    {
        using var stream = typeof(IncomeTaxSources).Assembly.GetManifestResourceStream(ResourceName);

        return JsonSerializer.Deserialize<List<IncomeTaxSource>>(stream, JsonSerializerOptions.Web).ToDictionary(source => source.Id, StringComparer.Ordinal);
    }
}
