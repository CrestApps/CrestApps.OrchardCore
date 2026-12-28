using System.Text.Json;
using System.Text.Json.Nodes;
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
using OrchardCore.Documents;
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

    [Fact]
    public async Task NewDefault_StaysTheDefault_WhenTheOldOneIsUpdatedAfterIt()
    {
        // Arrange
        var documents = new CommittedReadsDocumentManager();
        var manager = CreateManager(documents, out var catalog);
        await catalog.CreateAsync(ThemeSchemeStylesheetTests.Scheme("old", "Old"), TestContext.Current.CancellationToken);
        documents.Commit();

        var step = JsonNode.Parse("""
            {
              "name": "ThemeSchemes",
              "Schemes": [
                { "Name": "New", "IsDefault": true, "Primary": "#7b2d8b", "Deep": "#3b1444", "Ink": "#1d0a22", "Accent": "#c77dff" },
                { "Name": "Old", "Primary": "#12868b", "Deep": "#0d4a52", "Ink": "#062227", "Accent": "#4fd1c5" }
              ]
            }
            """).AsObject();

        // Act
        var errors = await RecipeRoundTrip.RunAsync(new ThemeSchemesStep(manager), step);
        documents.Commit();

        // Assert
        Assert.Empty(errors);
        var schemes = await catalog.GetAllAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, schemes.Count);
        Assert.Equal("New", Assert.Single(schemes, scheme => scheme.IsDefault).Name);
        Assert.Equal("#12868b", Assert.Single(schemes, scheme => scheme.Name == "Old").Primary);
    }

    private static NamedCatalogManager<ThemeScheme> CreateManager(out ThemeSchemeCatalog catalog)
        => CreateManager(new InMemoryDocumentManager<DictionaryDocument<ThemeScheme>>(), out catalog);

    private static NamedCatalogManager<ThemeScheme> CreateManager(IDocumentManager<DictionaryDocument<ThemeScheme>> documents, out ThemeSchemeCatalog catalog)
    {
        catalog = new ThemeSchemeCatalog(documents);

        var handler = new ThemeSchemeHandler(new HttpContextAccessor(), Mock.Of<IClock>(), catalog, RecipeRoundTrip.Localizer<ThemeSchemeHandler>());

        return new NamedCatalogManager<ThemeScheme>(catalog, [handler], NullLogger<NamedCatalogManager<ThemeScheme>>.Instance);
    }

    /// <summary>
    /// Reads like Orchard Core's document manager within a request: the mutable document shows what the request saved,
    /// and the immutable one is the cached copy, which only follows once the session is committed.
    /// </summary>
    private sealed class CommittedReadsDocumentManager : IDocumentManager<DictionaryDocument<ThemeScheme>>
    {
        private string _committed = JsonSerializer.Serialize(new DictionaryDocument<ThemeScheme>());
        private DictionaryDocument<ThemeScheme> _mutable;

        public void Commit()
        {
            if (_mutable is not null)
            {
                _committed = JsonSerializer.Serialize(_mutable);
                _mutable = null;
            }
        }

        public Task<DictionaryDocument<ThemeScheme>> GetOrCreateMutableAsync(Func<Task<DictionaryDocument<ThemeScheme>>> factoryAsync = null)
            => Task.FromResult(_mutable ??= Read());

        public Task<DictionaryDocument<ThemeScheme>> GetOrCreateImmutableAsync(Func<Task<DictionaryDocument<ThemeScheme>>> factoryAsync = null)
            => Task.FromResult(Read());

        public Task UpdateAsync(DictionaryDocument<ThemeScheme> document, Func<DictionaryDocument<ThemeScheme>, Task> afterUpdateAsync = null)
            => afterUpdateAsync is null ? Task.CompletedTask : afterUpdateAsync(document);

        private DictionaryDocument<ThemeScheme> Read()
            => JsonSerializer.Deserialize<DictionaryDocument<ThemeScheme>>(_committed);
    }
}
