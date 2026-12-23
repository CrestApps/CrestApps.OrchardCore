using CrestApps.Core.Services;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Deployments;
using CrestApps.OrchardCore.Theming.Handlers;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Recipes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.Theming;

public sealed class ThemeSchemesRecipeTests
{
    [Fact]
    public async Task ExportedSchemes_UpdateTheSchemesOfAnotherSiteByName()
    {
        // Arrange
        var source = CreateManager(out var sourceCatalog);
        var brand = ThemeSchemeStylesheetTests.Scheme("one", "Brand");
        brand.Primary = "#12868b";
        brand.RadiusScale = 0;
        await sourceCatalog.CreateAsync(brand, TestContext.Current.CancellationToken);

        var target = CreateManager(out var targetCatalog);
        await targetCatalog.CreateAsync(ThemeSchemeStylesheetTests.Scheme("other", "Brand"), TestContext.Current.CancellationToken);

        // Act
        var step = await RecipeRoundTrip.ExportAsync(new ThemeSchemesDeploymentSource(source), new ThemeSchemesDeploymentStep());
        var errors = await RecipeRoundTrip.RunAsync(new ThemeSchemesStep(target), step);

        // Assert
        Assert.Empty(errors);
        var scheme = Assert.Single(await targetCatalog.GetAllAsync(TestContext.Current.CancellationToken));
        Assert.Equal(("other", "#12868b", 0d), (scheme.ItemId, scheme.Primary, scheme.RadiusScale));
        Assert.True(scheme.IsDefault);
    }

    private static NamedCatalogManager<ThemeScheme> CreateManager(out ThemeSchemeCatalog catalog)
    {
        catalog = new ThemeSchemeCatalog(new InMemoryDocumentManager<DictionaryDocument<ThemeScheme>>());

        var handler = new ThemeSchemeHandler(new HttpContextAccessor(), Mock.Of<IClock>(), catalog, RecipeRoundTrip.Localizer<ThemeSchemeHandler>());

        return new NamedCatalogManager<ThemeScheme>(catalog, [handler], NullLogger<NamedCatalogManager<ThemeScheme>>.Instance);
    }
}
