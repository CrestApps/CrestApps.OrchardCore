using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents.Services;
using OrchardCore.Contents.ViewModels;
using OrchardCore.DisplayManagement.ModelBinding;
using YesSql;
using YesSql.Filters.Query;
using YesSql.Filters.Query.Services;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The search tool gives the text to the filter parser of the admin Content Items page, which is what filters the list,
/// and tells of each item it finds whether it is published.
/// </summary>
public sealed class SearchForContentsToolTests
{
    private readonly List<ContentOptionsViewModel> _queried = [];

    [Theory]
    [InlineData("spring sale", "spring sale")]
    [InlineData("\"spring sale\" OR summer", "\"spring sale\" OR summer")]
    [InlineData("status:draft", "\"status:draft\"")]
    [InlineData("type:Page spring", "\"type:Page spring\"")]
    [InlineData("say \"hi", "\"say hi\"")]
    public async Task InvokeAsync_FiltersTheListByTheTerm(string term, string expectedFilter)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        await AgentToolTestContext.InvokeAsync(new SearchForContentsTool(), services, new()
        {
            ["term"] = term,
        });

        // Assert
        var options = Assert.Single(_queried);

        Assert.All(options.FilterResult, node => Assert.Equal("text", node.TermName));
        Assert.Equal(expectedFilter, options.FilterResult.ToString());
        Assert.Equal(ContentsStatus.Latest, options.ContentsStatus);
        Assert.Null(options.SelectedContentType);
    }

    [Fact]
    public async Task InvokeAsync_SaysWhetherEachItemIsPublished()
    {
        // Arrange
        using var services = CreateServices(
            new ContentItem { ContentItemId = "item-1", ContentType = "Page", DisplayText = "Spring sale", Latest = true, Published = true },
            new ContentItem { ContentItemId = "item-2", ContentType = "Page", DisplayText = "Spring plan", Latest = true });

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForContentsTool(), services, new()
        {
            ["term"] = "spring",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal(
            [("item-1", true), ("item-2", false)],
            json.GetProperty("contentItems").EnumerateArray().Select(item => (item.GetProperty("ContentItemId").GetString(), item.GetProperty("Published").GetBoolean())));
        Assert.Equal(2, json.GetProperty("contentItemsCount").GetInt32());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvokeAsync_HasANoteOnlyForACallerARestrictionAppliesTo(bool isRestricted)
    {
        // Arrange
        var restriction = new Mock<IContentListRestriction>();
        restriction
            .Setup(value => value.GetReadablePredicateAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(isRestricted ? index => index.Published : null);
        using var services = CreateServices(restriction.Object);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForContentsTool(), services, new()
        {
            ["term"] = "spring",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal(0, json.GetProperty("contentItemsCount").GetInt32());
        Assert.True(json.TryGetProperty("pageSize", out _));
        Assert.Equal(isRestricted, json.TryGetProperty("note", out var note));
        Assert.Equal(isRestricted, isRestricted && note.GetString().Contains("1,000", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task InvokeAsync_WithoutATerm_QueriesNothing(string term)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForContentsTool(), services, new()
        {
            ["term"] = term,
        });

        // Assert
        Assert.StartsWith("Unable to find a term argument", result, StringComparison.Ordinal);
        Assert.Empty(_queried);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheParserDoesNotKeepTheTerm_ListsNothing()
    {
        // Arrange: a filter without the term would list every content item.
        var parser = new Mock<IContentsAdminListFilterParser>();
        parser
            .Setup(filterParser => filterParser.Parse(It.IsAny<string>()))
            .Returns(() => new QueryFilterResult<ContentItem>(new Dictionary<string, QueryTermOption<ContentItem>>()));

        using var services = CreateServices(parser.Object);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SearchForContentsTool(), services, new()
        {
            ["term"] = "spring",
        });

        // Assert
        Assert.StartsWith("Nothing was searched", result, StringComparison.Ordinal);
        Assert.Empty(_queried);
    }

    private ServiceProvider CreateServices(params ContentItem[] contentItems)
        => CreateServices(CreateParser(), restriction: null, contentItems);

    private ServiceProvider CreateServices(IContentListRestriction restriction)
        => CreateServices(CreateParser(), restriction);

    private ServiceProvider CreateServices(IContentsAdminListFilterParser parser)
        => CreateServices(parser, restriction: null);

    // The parser of the admin Content Items page, built from Orchard Core's own filter provider.
    private static DefaultContentsAdminListFilterParser CreateParser()
    {
        var builder = new QueryEngineBuilder<ContentItem>();
        new DefaultContentsAdminListFilterProvider().Build(builder);

        return new DefaultContentsAdminListFilterParser(builder.Build());
    }

    private ServiceProvider CreateServices(IContentsAdminListFilterParser parser, IContentListRestriction restriction, params ContentItem[] contentItems)
    {
        var query = new Mock<IQuery<ContentItem, ContentItemIndex>>();
        query.Setup(items => items.With(It.IsAny<Expression<Func<ContentItemIndex, bool>>>())).Returns(query.Object);
        query.Setup(items => items.Skip(It.IsAny<int>())).Returns(query.Object);
        query.Setup(items => items.Take(It.IsAny<int>())).Returns(query.Object);
        query.Setup(items => items.CountAsync(It.IsAny<CancellationToken>())).ReturnsAsync(contentItems.Length);
        query.Setup(items => items.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(contentItems);

        var queryService = new Mock<IContentsAdminListQueryService>();
        queryService
            .Setup(service => service.QueryAsync(It.IsAny<ContentOptionsViewModel>(), It.IsAny<IUpdateModel>()))
            .ReturnsAsync((ContentOptionsViewModel options, IUpdateModel _) =>
            {
                _queried.Add(options);

                return query.Object;
            });

        var contentManager = new Mock<IContentManager>();
        contentManager
            .Setup(manager => manager.LoadAsync(It.IsAny<ContentItem>()))
            .ReturnsAsync((ContentItem contentItem) => contentItem);

        var services = AgentToolTestContext.CreateServices();

        services.AddSingleton(contentManager.Object);
        services.AddSingleton(parser);
        services.AddSingleton(queryService.Object);

        if (restriction is not null)
        {
            services.AddSingleton(restriction);
        }

        return services.BuildServiceProvider();
    }
}
