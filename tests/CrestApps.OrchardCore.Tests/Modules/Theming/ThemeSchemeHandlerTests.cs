using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Handlers;
using CrestApps.OrchardCore.Theming.Models;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.Theming;

public sealed class ThemeSchemeHandlerTests
{
    private readonly ThemeSchemeCatalog _catalog = new(new InMemoryDocumentManager<DictionaryDocument<ThemeScheme>>());

    [Fact]
    public async Task ValidScheme_Succeeds_AndColorsAreWrittenOneWay()
    {
        var scheme = ThemeSchemeStylesheetTests.Scheme("one", "Brand");
        scheme.Primary = "#0D6EFD";

        Assert.Empty(await ValidateAsync(scheme));
        Assert.Equal("#0d6efd", scheme.Primary);
    }

    [Fact]
    public async Task NameOfAnotherScheme_Fails()
    {
        await _catalog.CreateAsync(ThemeSchemeStylesheetTests.Scheme("one", "Brand"), TestContext.Current.CancellationToken);

        Assert.Equal([nameof(ThemeScheme.Name)], await ValidateAsync(ThemeSchemeStylesheetTests.Scheme("two", "brand")));
        Assert.Empty(await ValidateAsync(ThemeSchemeStylesheetTests.Scheme("one", "Brand")));
    }

    public static TheoryData<string, Action<ThemeScheme>> Invalid => new()
    {
        { nameof(ThemeScheme.Name), scheme => scheme.Name = "  " },
        { nameof(ThemeScheme.Primary), scheme => scheme.Primary = "blue" },
        { nameof(ThemeScheme.Deep), scheme => scheme.Deep = null },
        { nameof(ThemeScheme.OnPrimary), scheme => scheme.OnPrimary = "#12345g" },
        { nameof(ThemeScheme.Page), scheme => scheme.Page = "#333333" },
        { nameof(ThemeScheme.Hue), scheme => scheme.Hue = 361 },
        { nameof(ThemeScheme.Saturation), scheme => scheme.Saturation = double.NaN },
        { nameof(ThemeScheme.FontScale), scheme => scheme.FontScale = 3 },
        { nameof(ThemeScheme.RadiusScale), scheme => scheme.RadiusScale = -1 },
        { nameof(ThemeScheme.Density), scheme => scheme.Density = 0 },
        { nameof(ThemeScheme.ContentWidth), scheme => scheme.ContentWidth = 100 },
        { nameof(ThemeScheme.FontFamily), scheme => scheme.FontFamily = "Arial; }" },
    };

    [Theory]
    [MemberData(nameof(Invalid), DisableDiscoveryEnumeration = true)]
    public async Task InvalidField_FailsOnThatField(string field, Action<ThemeScheme> change)
    {
        var scheme = ThemeSchemeStylesheetTests.Scheme("one");
        change(scheme);

        Assert.Equal([field], await ValidateAsync(scheme));
    }

    private async Task<string[]> ValidateAsync(ThemeScheme scheme)
    {
        var handler = new ThemeSchemeHandler(
            new HttpContextAccessor(),
            Mock.Of<IClock>(),
            _catalog,
            RecipeRoundTrip.Localizer<ThemeSchemeHandler>());
        var context = new ValidatingContext<ThemeScheme>(scheme);

        await handler.ValidatingAsync(context, TestContext.Current.CancellationToken);

        return [.. context.Result.Errors.SelectMany(error => error.MemberNames)];
    }
}
