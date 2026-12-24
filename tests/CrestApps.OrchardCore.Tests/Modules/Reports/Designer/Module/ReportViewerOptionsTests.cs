using System.Globalization;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module;

// What a viewer chooses on a report page beyond filter values (sorts and excluded filters), and how links and filter
// choice sources are kept clean when a design is saved.
public sealed class ReportViewerOptionsTests
{
    [Fact]
    public void BindSelections_ReadsTheSortOfEachTable()
    {
        // Act
        var options = ReportFilterValueBinder.BindSelections(Query(
            ("sort.table", "-revenue"),
            ("sort.other", "customer"),
            ("sort.", "ignored"),
            ("sort.empty", "-")));

        // Assert
        Assert.Equal(2, options.Sorts.Count);
        Assert.Equal("revenue", options.Sorts["table"].ColumnId);
        Assert.True(options.Sorts["table"].Descending);
        Assert.Equal("customer", options.Sorts["other"].ColumnId);
        Assert.False(options.Sorts["other"].Descending);
    }

    [Fact]
    public void BindSelections_ReadsTheFiltersTheViewerTurnedAround()
    {
        // Act
        var options = ReportFilterValueBinder.BindSelections(Query(
            ("f.region.not", "1"),
            ("f.status.not", "0"),
            ("f.region", "West")));

        // Assert
        Assert.Equal(["region"], options.ExcludedFilterIds);
    }

    [Fact]
    public void Bind_IgnoresTheExcludeSwitchWhenReadingValues()
    {
        // Act
        var values = ReportFilterValueBinder.Bind(
            Query(("applied", "1"), ("f.region", "West"), ("f.region.not", "1")),
            [new ReportFilterDefinition { Id = "region", Exposed = true, Control = ReportFilterControl.MultiSelect }]);

        // Assert
        Assert.Equal(["West"], values["region"]);
    }

    [Theory]
    [InlineData("/Admin/orders/1", true)]
    [InlineData("https://example.com/a", true)]
    [InlineData("http://example.com/a", true)]
    [InlineData("mailto:someone@example.com", true)]
    [InlineData("tel:+15555550100", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,hi", false)]
    [InlineData("//evil.example.com", false)]
    [InlineData("/\\evil.example.com", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("", false)]
    public void IsSafeLinkUrl_AllowsOnlySitePathsAndWebMailAndPhoneAddresses(string url, bool expected)
    {
        // Act & Assert
        Assert.Equal(expected, ReportValue.IsSafeLinkUrl(url));
    }

    [Fact]
    public void Link_ThatOpensInANewTab_KeepsItsTextAndAddress()
    {
        // Arrange
        var value = ReportValue.Link("Order 1", "/Admin/orders/1", openInNewTab: true);

        // Act
        var parsed = ReportValue.TryGetLink(value, out var text, out var url, out var openInNewTab);

        // Assert
        Assert.True(parsed);
        Assert.Equal("Order 1", text);
        Assert.Equal("/Admin/orders/1", url);
        Assert.True(openInNewTab);
        Assert.Equal("Order 1", ReportValue.GetText(value));
    }

    [Fact]
    public void Link_WithoutNewTab_ReadsAsBefore()
    {
        // Arrange
        var value = ReportValue.Link("Order 1", "/Admin/orders/1");

        // Act
        var parsed = ReportValue.TryGetLink(value, out _, out _, out var openInNewTab);

        // Assert
        Assert.True(parsed);
        Assert.False(openInNewTab);
    }

    [Theory]
    [InlineData("/orders/{id}", "/orders/a%2Fb")]
    [InlineData("{value}", "https://example.com/x?y=1")]
    [InlineData(" {value} ", "https://example.com/x?y=1")]
    [InlineData("/search?q={value}&x={missing}", "/search?q=https%3A%2F%2Fexample.com%2Fx%3Fy%3D1&x=")]
    [InlineData("/keep/{not valid}/{id}", "/keep/{not valid}/a%2Fb")]
    [InlineData("/open/{", "/open/{")]
    public void FillUrl_EncodesValuesUnlessTheWholeAddressIsOnePlaceholder(string template, string expected)
    {
        // Arrange
        var values = new Dictionary<string, string> { ["id"] = "a/b", ["value"] = "https://example.com/x?y=1" };

        // Act
        var url = ReportLinkTemplates.FillUrl(template, name => values.GetValueOrDefault(name));

        // Assert
        Assert.Equal(expected, url);
    }

    [Fact]
    public void FillUrl_EmptyTemplateOrValue_GivesNoAddress()
    {
        // Act & Assert
        Assert.Null(ReportLinkTemplates.FillUrl("  ", _ => "x"));
        Assert.Null(ReportLinkTemplates.FillUrl("{value}", _ => null));
    }

    [Fact]
    public void GetPlaceholders_ListsTheNamesInOrder()
    {
        // Act & Assert
        Assert.Equal(["value", "order.Id"], ReportLinkTemplates.GetPlaceholders("/a/{value}/{order.Id}/{bad name}"));
    }

    [Fact]
    public void Normalize_ColumnLinkWithoutAnAddress_IsDropped()
    {
        // Arrange
        var query = new ReportQueryDefinition
        {
            Columns =
            [
                new ReportColumnDefinition { Id = "a", Link = new ReportColumnLink { Url = "  ", Text = "x" } },
                new ReportColumnDefinition { Id = "b", Link = new ReportColumnLink { Url = " /orders/{value} ", Text = " " } },
            ],
        };

        // Act
        ReportDesignNormalizer.Normalize(query);

        // Assert
        Assert.Null(query.Columns[0].Link);
        Assert.Equal("/orders/{value}", query.Columns[1].Link.Url);
        Assert.Null(query.Columns[1].Link.Text);
    }

    [Fact]
    public void Normalize_FilterChoices_KeepsOnlyWhatTheirKindUses()
    {
        // Arrange
        var query = new ReportQueryDefinition
        {
            Filters =
            [
                new ReportFilterDefinition { Id = "data", OptionSource = new ReportFilterOptionSource { Kind = ReportFilterOptionKind.Data, Source = "Users" } },
                new ReportFilterDefinition
                {
                    Id = "list",
                    OptionSource = new ReportFilterOptionSource
                    {
                        Kind = ReportFilterOptionKind.List,
                        Source = "Users",
                        Items = [new ReportFilterListItem { Value = " NV ", Text = " Nevada " }, new ReportFilterListItem { Value = " " }, null],
                    },
                },
                new ReportFilterDefinition
                {
                    Id = "users",
                    OptionSource = new ReportFilterOptionSource
                    {
                        Kind = ReportFilterOptionKind.DataSet,
                        Source = " Users ",
                        DataSet = "Users",
                        ValueField = " UserId ",
                        TextField = " ",
                        Items = [new ReportFilterListItem { Value = "x" }],
                    },
                },
            ],
        };

        // Act
        ReportDesignNormalizer.Normalize(query);

        // Assert
        Assert.Null(query.Filters[0].OptionSource);

        var list = query.Filters[1].OptionSource;
        Assert.Null(list.Source);
        var item = Assert.Single(list.Items);
        Assert.Equal("NV", item.Value);
        Assert.Equal("Nevada", item.Text);

        var users = query.Filters[2].OptionSource;
        Assert.Equal("Users", users.Source);
        Assert.Equal("UserId", users.ValueField);
        Assert.Null(users.TextField);
        Assert.Empty(users.Items);
    }

    [Theory]
    [InlineData("fr-FR", DayOfWeek.Monday)]
    [InlineData("en-US", DayOfWeek.Sunday)]
    [InlineData(null, DayOfWeek.Sunday)]
    public async Task ExecutionContextFactory_TakesTheFirstDayOfWeekFromTheSiteCulture(string siteCulture, DayOfWeek expected)
    {
        // Arrange: the request runs in another culture, as a workflow or a background refresh can.
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");

        try
        {
            var services = new ServiceCollection();

            if (siteCulture is not null)
            {
                var localization = new Mock<ILocalizationService>();
                localization.Setup(service => service.GetDefaultCultureAsync()).ReturnsAsync(siteCulture);
                services.AddSingleton(localization.Object);
            }

            var timeZone = new Mock<ITimeZone>();
            timeZone.SetupGet(value => value.TimeZoneId).Returns("UTC");
            var localClock = new Mock<ILocalClock>();
            localClock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(timeZone.Object);
            var factory = new ReportExecutionContextFactory(Mock.Of<IClock>(), localClock.Object, Options.Create(new ReportQueryLimits()), services.BuildServiceProvider());

            // Act
            var context = await factory.CreateAsync(null);

            // Assert
            Assert.Equal(expected, context.FirstDayOfWeek);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static QueryCollection Query(params (string Key, string Value)[] entries)
    {
        return new QueryCollection(entries
            .GroupBy(entry => entry.Key)
            .ToDictionary(group => group.Key, group => new StringValues(group.Select(entry => entry.Value).ToArray())));
    }
}
