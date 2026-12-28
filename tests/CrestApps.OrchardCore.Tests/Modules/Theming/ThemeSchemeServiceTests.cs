using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.Modules.Theming;

public sealed class ThemeSchemeServiceTests
{
    private readonly InMemoryDocumentManager<DictionaryDocument<ThemeScheme>> _documents = new();
    private readonly HttpContextAccessor _httpContextAccessor = new() { HttpContext = new DefaultHttpContext() };

    [Fact]
    public async Task FirstScheme_BecomesTheDefault()
    {
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("one"));

        Assert.Equal("one", (await CreateService().GetDefaultAsync()).ItemId);
    }

    [Fact]
    public async Task SavingAnotherDefault_TakesOverFromTheOneBefore()
    {
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("one"));
        var two = ThemeSchemeStylesheetTests.Scheme("two");
        two.IsDefault = true;
        await SaveAsync(two);

        var schemes = await CreateService().ListAsync();

        Assert.Equal("two", Assert.Single(schemes, scheme => scheme.IsDefault).ItemId);
    }

    [Fact]
    public async Task DeletingTheDefault_HandsItToTheFirstSchemeLeft()
    {
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("one"));
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("two", position: 2));
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("three", position: 1));

        var catalog = new ThemeSchemeCatalog(_documents);
        await catalog.DeleteAsync(await catalog.FindByIdAsync("one", TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        Assert.Equal("three", (await CreateService().GetDefaultAsync()).ItemId);
    }

    [Fact]
    public async Task Current_IsTheVisitorsPick()
    {
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("one"));
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("two"));
        Pick("two");

        Assert.Equal("two", (await CreateService().GetCurrentAsync()).ItemId);
    }

    [Fact]
    public async Task Current_WhenThePickIsGone_IsTheDefault()
    {
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("one"));
        await SaveAsync(ThemeSchemeStylesheetTests.Scheme("two"));
        Pick("deleted");

        Assert.Equal("one", (await CreateService().GetCurrentAsync()).ItemId);
    }

    [Fact]
    public async Task Current_WithoutASchemeInTheSite_HasColors()
    {
        var service = CreateService();

        Assert.NotNull(await service.GetCurrentAsync());
        Assert.NotEmpty((await service.GetStylesheetAsync()).Css);
    }

    [Fact]
    public async Task StylesheetUrl_ChangesWhenASchemeChanges()
    {
        var scheme = ThemeSchemeStylesheetTests.Scheme("one");
        await SaveAsync(scheme);
        var before = await CreateService().GetStylesheetUrlAsync();

        scheme.Primary = "#12868b";
        await SaveAsync(scheme);
        var after = await CreateService().GetStylesheetUrlAsync();

        Assert.StartsWith("~/theming/schemes.css?v=", before, StringComparison.Ordinal);
        Assert.NotEqual(before, after);
    }

    private async Task SaveAsync(ThemeScheme scheme)
    {
        var catalog = new ThemeSchemeCatalog(_documents);

        if (await catalog.FindByIdAsync(scheme.ItemId, TestContext.Current.CancellationToken) is null)
        {
            await catalog.CreateAsync(scheme, TestContext.Current.CancellationToken);
        }
        else
        {
            await catalog.UpdateAsync(scheme, TestContext.Current.CancellationToken);
        }
    }

    private void Pick(string schemeId)
        => _httpContextAccessor.HttpContext.Request.Headers.Cookie = $"{CreateService().CookieName}={schemeId}";

    private ThemeSchemeService CreateService()
        => new(_documents, _httpContextAccessor, new MemoryCache(new MemoryCacheOptions()), new ShellSettings { Name = "Default" });
}
