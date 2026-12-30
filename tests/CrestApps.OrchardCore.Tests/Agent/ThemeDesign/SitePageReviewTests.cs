using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

/// <summary>
/// What checkSitePages finds wrong in the markup of a page, and what it leaves alone.
/// </summary>
public sealed class SitePageReviewTests
{
    private const string GoodPage =
        """
        <!--1--><header><a href="/shop/">Bean There</a><nav><a href="/shop/menu">Menu</a><a href="#story">Our story</a></nav></header>
        <main><h1>Bean There</h1><section id="story">Roasted here.</section><img src="/shop/media/cup.jpg" alt="A cup">
        <form action="/shop/workflows/Invoke?token=abc" method="post"><input name="Name"><button>Send</button></form></main>
        <footer>© 2019-2026 Bean There <a href="https://example.com">Friends</a> <a href="mailto:hello@example.com">Write</a></footer><!--/1-->
        """;

    [Fact]
    public void AGoodPage_HasNoProblems_AndGivesTheAddressesToCheck()
    {
        // Act
        var result = Review(GoodPage, isHome: true);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Equal(["/", "/menu", "/media/cup.jpg"], result.Links.Select(link => link.Path));
        Assert.Equal(["/media/cup.jpg"], result.Links.Where(link => link.IsImage).Select(link => link.Path));
    }

    [Theory]
    [InlineData("<h1>Hi</h1><p>Copyright &copy; Your Website</p>", "'Your Website'")]
    [InlineData("<h1>Hi</h1><p>Copyright &copy; Beans 2021</p>", "The copyright line says 2021")]
    [InlineData("<h1>Hi</h1><p>{{ Model.Price }}</p>", "Visitors read Liquid code")]
    [InlineData("<h1>Hi</h1><p>The list is empty</p>", "A list on the page is empty")]
    [InlineData("<p>Hi</p>", "There is no h1 heading")]
    [InlineData("<h1>Hi</h1><main><div> </div></main>", "The main part of the page is empty")]
    [InlineData("""<h1>Hi</h1><form action="#"><button>Send</button></form>""", "goes nowhere")]
    [InlineData("""<h1>Hi</h1><form id="contact" action="/shop/x"><input name="a"></form>""", "The form 'contact' has no button that sends it")]
    [InlineData("""<h1>Hi</h1><form action="/shop/x"><button type="button">Send</button></form>""", "has no button that sends it")]
    [InlineData("""<h1>Hi</h1><a href="#!"><i class="fab fa-twitter"></i></a>""", "These links go nowhere: 'fab fa-twitter'")]
    [InlineData("""<h1>Hi</h1><a href="#team">Team</a>""", "a place that isn't on the page: 'Team' (#team)")]
    [InlineData("""<h1>Hi</h1><a href="~/menu">Menu</a>""", "only the href filter resolves: ~/menu. Write {{ \"~/about\" | href }}")]
    [InlineData("""<h1>Hi</h1><a href="/menu">Menu</a>""", "leave out the site's own prefix, so they lead to another site: /menu")]
    [InlineData("""<h1>Hi</h1><img alt="A cup">""", "An image has no address")]
    public void WhatAVisitorWouldTrip_IsAProblem(string markup, string expected)
    {
        // Act
        var result = Review(markup);

        // Assert
        Assert.Contains(expected, Assert.Single(result.Problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""<h1>Hi</h1><a href="#" role="button">Open</a><a href="#menu" data-bs-toggle="collapse">Menu</a><a id="top"></a>""")]
    [InlineData("<h1>Hi</h1><p>Copyright &copy; Beans 2026</p>")]
    [InlineData("<h1>Hi</h1><p>&copy; Beans, serving Boston since 1998</p>")]
    [InlineData("""<h1>Hi</h1><main><img src="/shop/a.jpg"></main>""")]
    public void WhatHasAPurpose_IsNoProblem(string markup)
    {
        // Act & Assert
        Assert.Empty(Review(markup).Problems);
    }

    [Theory]
    [InlineData("<h1>Hi</h1>")]
    [InlineData("""<h1>Hi</h1><nav><a href="/shop/">Bean There</a><a href="#">Menu</a></nav>""")]
    public void TheHomePage_NeedsAMenuThatLeadsToAPage(string markup)
    {
        // Act & Assert
        Assert.Contains(Review(markup, isHome: true).Problems, problem => problem.Contains("There is no menu with links", StringComparison.Ordinal));
        Assert.DoesNotContain(Review(markup).Problems, problem => problem.Contains("There is no menu with links", StringComparison.Ordinal));
    }

    [Fact]
    public void AddressesThatDoSomething_AreNotRequested()
    {
        // Act
        var result = Review("""<h1>Hi</h1><a href="/shop/blog/../back-office/x">Up</a><a href="/shop/blog/%2e%2E/back-office/x">Up</a><img src="/shop/back-office/x"><a href="/shop/back-office/x">Ours</a><a href="/shop/Users/LogOff">Log off</a><a href="/shop/find?q=1">Find</a><a href="/shop/administration">Ours</a>""");

        // Assert
        Assert.Equal(["/administration"], result.Links.Select(link => link.Path));
    }

    [Fact]
    public void AnAddressThatClimbsOutOfTheSite_LeadsToAnotherSite()
    {
        // Act
        var result = Review("""<h1>Hi</h1><a href="/shop/../other/x">Other</a>""");

        // Assert
        Assert.Contains("lead to another site: /shop/../other/x", Assert.Single(result.Problems), StringComparison.Ordinal);
        Assert.Empty(result.Links);
    }

    [Fact]
    public void APageThatFailsOrRedirects_IsOnlyThat()
    {
        // Act
        var missing = SitePageReview.Review(new ThemePagePreview { StatusCode = 404, BodyMarkup = "<p>Not found</p>" }, string.Empty, isHome: true, 2026);
        var redirected = SitePageReview.Review(new ThemePagePreview { StatusCode = 302, RedirectedTo = "/Login" }, string.Empty, isHome: true, 2026);

        // Assert
        Assert.Equal("The page answers 404.", Assert.Single(missing.Problems));
        Assert.Equal("The page only redirects to /Login.", Assert.Single(redirected.Problems));
    }

    private static SitePageReviewResult Review(string markup, bool isHome = false)
        => SitePageReview.Review(new ThemePagePreview { StatusCode = 200, BodyMarkup = markup }, "/shop", isHome, 2026, "back-office");
}
