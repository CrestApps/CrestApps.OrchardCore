using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Core;

public sealed class CatalogSelectListExtensionsTests
{
    private static readonly Choice[] _choices =
    [
        new() { ItemId = "c", Name = "Charlie", Position = 1 },
        new() { ItemId = "b", Name = "bravo", Position = 2 },
        new() { ItemId = "a", Name = "Alpha", Position = 2, IsOff = true },
    ];

    [Fact]
    public void ToSelectList_OrdersByText_IgnoringCase()
    {
        // Act
        var items = _choices.ToSelectList(choice => choice.Name);

        // Assert
        Assert.Equal(["a", "b", "c"], items.Select(item => item.Value));
        Assert.DoesNotContain(items, item => item.Selected);
    }

    [Fact]
    public void ToSelectList_WithAnOrder_OrdersByItThenByText()
    {
        // Act
        var items = _choices.ToSelectList(choice => choice.Name, order: choice => choice.Position);

        // Assert
        Assert.Equal(["c", "a", "b"], items.Select(item => item.Value));
    }

    [Theory]
    [InlineData(null, new[] { "b", "c" })]
    [InlineData("a", new[] { "a", "b", "c" })]
    public void ToSelectList_LeavesOutWhatIsNotOffered_UnlessItIsChosen(string selected, string[] expected)
    {
        // Act
        var items = _choices.ToSelectList(choice => choice.Name, selected, choice => !choice.IsOff);

        // Assert
        Assert.Equal(expected, items.Select(item => item.Value));
        Assert.Equal(selected, items.SingleOrDefault(item => item.Selected)?.Value);
    }

    [Fact]
    public async Task GetSelectListAsync_UsesTheValueAsked()
    {
        // Arrange
        var catalog = new Mock<ICatalog<Choice>>();
        catalog.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_choices);

        // Act
        var items = await catalog.Object.GetSelectListAsync(choice => choice.Name, "BRAVO", value: choice => choice.Name, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Alpha", "bravo", "Charlie"], items.Select(item => item.Value));
        Assert.Equal("bravo", Assert.Single(items, item => item.Selected).Value);
    }

    public sealed class Choice : CatalogItem
    {
        public string Name { get; set; }

        public int Position { get; set; }

        public bool IsOff { get; set; }
    }
}
