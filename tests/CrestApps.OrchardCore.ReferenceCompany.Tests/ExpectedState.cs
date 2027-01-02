using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// The hash every set-up of a layer has, on every machine, kept in <c>tests/fixtures/reference-company/state-hashes.json</c>.
/// </summary>
internal static class ExpectedState
{
    /// <summary>
    /// Checks the state of a layer, and the layers it needs, against the kept hash.
    /// </summary>
    /// <param name="site">The site.</param>
    /// <param name="layer">The layer.</param>
    /// <returns>A task.</returns>
    public static async Task AssertAsync(ReferenceCompanySite site, string layer)
    {
        var state = await ReferenceCompany.ReadStateAsync(site.Host, ReferenceCompanySite.Tenant, layer);
        var hashes = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(ReferenceTables.PacksFolder, "state-hashes.json")));
        var expected = hashes[layer]?.GetValue<string>();
        var actual = state.ComputeHash();

        if (expected == actual)
        {
            return;
        }

        // The whole state, to compare with one from before the change.
        var path = Path.Combine(Path.GetTempPath(), $"reference-company-{layer}.json");
        await File.WriteAllTextAsync(path, state.ToJson());

        Assert.Fail($"The state of the layer '{layer}' has the hash {actual}, not {expected ?? "any that is kept"}. It is in {path}. When the change is meant, write the new hash to tests/fixtures/reference-company/state-hashes.json.");
    }
}
