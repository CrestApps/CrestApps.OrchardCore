using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// AI Suggestions on a real tenant: its list renders without any AI deployment configured.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class AISuggestionsIntegrationTests
{
    private readonly ProfessionalServicesTestHost _host;

    public AISuggestionsIntegrationTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task SuggestionsList_Renders()
    {
        // Arrange: a bare tenant with only AI Suggestions asked for.
        var tenant = await _host.CreateTenantFromRecipeAsync(OrchardTestHost.BlankRecipe, AISuggestionsConstants.Feature.Area);

        // Act
        var failures = await ProfessionalServicesAdminPages.FindFailuresAsync(_host, tenant, "Admin/ai/suggestions");

        // Assert
        Assert.Empty(failures);
    }
}
