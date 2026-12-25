using System.Net;
using CrestApps.OrchardCore.AI.Suggestions;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// AI Suggestions (WP15-T04) on a real tenant: its list renders without any AI deployment configured.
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
        // Arrange: a bare tenant (no session policy, so a cookie signs in) with only AI Suggestions asked for.
        var tenant = await _host.CreateTenantFromRecipeAsync(PsaTestHost.BlankRecipeName, AISuggestionsConstants.Feature.Area);

        // Act
        var status = await PsaAdminPages.GetAsync(_host, tenant, "Admin/ai/suggestions");

        // Assert
        Assert.Equal(HttpStatusCode.OK, status);
    }
}
