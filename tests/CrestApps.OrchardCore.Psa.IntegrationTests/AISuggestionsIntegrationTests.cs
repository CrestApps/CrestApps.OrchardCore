using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// AI Suggestions on a real tenant: its list renders without any AI deployment configured.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class AISuggestionsIntegrationTests
{
    private readonly PsaTestHost _host;

    public AISuggestionsIntegrationTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task SuggestionsList_Renders()
    {
        // Arrange: a bare tenant with only AI Suggestions asked for.
        var tenant = await _host.CreateTenantFromRecipeAsync(OrchardTestHost.BlankRecipe, AISuggestionsConstants.Feature.Area);

        // Act
        var failures = await PsaAdminPages.FindFailuresAsync(_host, tenant, "Admin/ai/suggestions");

        // Assert
        Assert.Empty(failures);
    }
}
