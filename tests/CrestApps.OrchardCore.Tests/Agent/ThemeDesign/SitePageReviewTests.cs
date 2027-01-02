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
    public void AMenuOfANewTheme_IsOpenedByBootstrap()
    {
        // Arrange
        const string Working = """<h1>Hi</h1><header><nav class="navbar navbar-expand-lg"><button class="navbar-toggler" data-bs-toggle="collapse" data-bs-target="#main"></button><div class="collapse navbar-collapse" id="main"><a href="/shop/menu">Menu</a></div></nav></header>""";
        const string OwnScript = """<h1>Hi</h1><header><button class="ck-toggle" type="button" aria-label="Open the menu"></button><nav class="ck-menu"><a href="/shop/menu">Menu</a></nav></header>""";

        // Act and assert: a theme of the site's own may have a script that works; a new one is made here.
        Assert.Empty(Review(Working, isNewTheme: true, scripts: ["/OrchardCore.Resources/Vendor/bootstrap/js/bootstrap.min.js"]).Problems);
        Assert.Contains("Bootstrap's script isn't on the page", Assert.Single(Review(Working, isNewTheme: true).Problems), StringComparison.Ordinal);
        Assert.Empty(Review(Working).Problems);
        Assert.Contains("a script of its own", Assert.Single(Review(OwnScript, isNewTheme: true).Problems), StringComparison.Ordinal);
        Assert.Empty(Review(OwnScript).Problems);
    }

    [Theory]
    [InlineData("""<section class="page-hero"><h1>Bean There</h1><a class="btn" href="/shop/menu">See the menu</a></section><main><p>Coffee.</p></main><footer>Bean There</footer>""")]
    [InlineData("""<header class="masthead"><h1>Bean There</h1><a href="/shop/menu">See the menu</a></header><main><p>Coffee.</p></main>""")]
    [InlineData("""<main><h1>Bean There</h1><form action="/shop/contact"><button type="submit">Send</button></form></main>""")]
    public void AHomePageWithItsButtonInTheBanner_LeadsSomewhere(string markup)
        => Assert.Empty(Review("""<nav><a href="/shop/menu">Menu</a></nav>""" + markup, isHome: true).Problems);

    [Theory]
    [InlineData("""<button data-bs-toggle="collapse" data-bs-target=".navbar-collapse"></button><div class="collapse navbar-collapse"><a href="/shop/menu">Menu</a></div>""")]
    [InlineData("""<ul><li><button class="nav-link dropdown-toggle" data-bs-toggle="dropdown">More</button></li><li class="divider"></li></ul>""")]
    public void AMenuThatWorksInAnotherWay_IsNoProblem(string markup)
        => Assert.Empty(Review($"""<h1>Hi</h1><nav class="navbar-expand-lg">{markup}</nav>""", isNewTheme: true, scripts: ["/bootstrap.min.js"]).Problems);

    [Theory]
    [InlineData("New drinks are coming soon.")]
    [InlineData("You will be right at home here. Everyone goes here for the text of the day.")]
    [InlineData("Milk will be added to your coffee. Here is the menu.")]
    [InlineData("This is a sample of our coffee.")]
    public void AnOrdinarySentence_IsNoPlaceholder(string text)
        => Assert.DoesNotContain(Review($"<h1>Hi</h1><p>{text}</p>").Problems, problem => problem.Contains("Placeholder", StringComparison.Ordinal));

    [Theory]
    [InlineData("<div class=\"card\">&lt;p&gt;A &lt;strong&gt;rich&lt;/strong&gt; espresso.&lt;/p&gt;</div>", true)]
    [InlineData("<p>First line&lt;br /&gt;second line</p>", true)]
    [InlineData("<p>Write <code>&lt;p&gt;</code> for a paragraph.</p><pre>&lt;ul&gt;&lt;/ul&gt;</pre><textarea>&lt;p&gt;</textarea>", false)]
    [InlineData("<p>5 &lt; 6 and a &lt;b c</p><div data-html=\"&lt;p&gt;Hi&lt;/p&gt;\"></div>", false)]
    public void HtmlTagsVisitorsRead_AreNamed(string markup, bool isProblem)
    {
        // Act
        var problems = Review("<h1>Drinks</h1>" + markup).Problems;

        // Assert
        if (isProblem)
        {
            Assert.Contains("| raw", Assert.Single(problems), StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(problems);
        }
    }

    [Theory]
    [InlineData("<h1>Bean There</h1><p>Coffee worth the walk.</p><a class=\"btn\" href=\"/shop/menu\">See the menu</a></section><main><div class=\"card\">Coffee worth the walk. <a href=\"/shop/menu\">See the menu</a></div></main>", "'Coffee worth the walk.' and the link 'See the menu'")]
    [InlineData("<h1>Bean There</h1><p>Coffee worth the walk.</p></section><main><p>Coffee worth the walk.</p></main>", "'Coffee worth the walk.'.")]
    [InlineData("<h1>Bean There</h1><p>Coffee worth the walk.</p><a href=\"/shop/menu\">See the menu</a></section><main><p>Open daily.</p><a href=\"/shop/menu\">See the menu</a></main>", null)]
    [InlineData("<h1>Events</h1></section><main><h2>One</h2><p>Live music in the garden.</p><h2>Two</h2><p>Live music in the garden.</p></main>", null)]
    [InlineData("<h1>Events</h1></section><main><ul><li><p>Saturday, January 9</p></li><li><p>Saturday, January 9</p></li></ul></main>", null)]
    [InlineData("<h1>Events</h1></section><main><div class=\"card\"><p>Saturday, January 9</p></div><div class=\"card\"><p>Saturday, January 9</p></div></main>", null)]
    [InlineData("<h1>Bean There</h1><p>Coffee worth the walk.</p></section><main><p>Open daily.</p></main><footer>Coffee worth the walk.</footer>", null)]
    public void WhatTheBannerSays_IsNotSaidAgainBelowIt(string markup, string expected)
    {
        // Act
        var problems = Review("<section>" + markup).Problems;

        // Assert
        if (expected is null)
        {
            Assert.Empty(problems);
        }
        else
        {
            Assert.Contains(expected, Assert.Single(problems), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("<main><h1>Home</h1><a href=\"/shop/menu\">See the menu</a></main>", "The large heading of the home page is only 'Home'")]
    [InlineData("<main><h1>Bean There</h1><p>Coffee.</p></main>", "leads nowhere from its content")]
    public void AHomePage_SaysWhoseSiteItIs_AndWhereToGoNext(string markup, string expected)
    {
        // Arrange
        markup = """<nav><a href="/shop/menu">Menu</a></nav>""" + markup;

        // Act and assert
        Assert.Contains(expected, Assert.Single(Review(markup, isHome: true).Problems), StringComparison.Ordinal);
        Assert.Empty(Review(markup).Problems);
    }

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
    [InlineData("<h1>Contact</h1><p>Say hello.</p><p>The contact form will be added here.</p>", "'The contact form will be added here.'")]
    [InlineData("<h1>Hi</h1><p>A map of the shop is to be placed here</p>", "is to be placed here'")]
    [InlineData("<h1>Hi</h1><p>Text goes here.</p>", "goes here.'")]
    [InlineData("<h1>Hi</h1><p>This is a placeholder text for the story.</p>", "'This is a placeholder text for the story.'")]
    [InlineData("<h1>Hi</h1><p>Call [your phone number].</p>", "'[your phone number]'")]
    [InlineData("<h1>Hi</h1><p>Copyright &copy; Beans 2021</p>", "The copyright line says 2021")]
    [InlineData("<h1>Hi</h1><p>{{ Model.Price }}</p>", "Visitors read Liquid code")]
    [InlineData("<h1>Hi</h1><p>The list is empty</p>", "A list on the page is empty")]
    [InlineData("""<h1>Hi</h1><nav><ul><li class="ck-nav-item"> </li><li><a href="/shop/menu">Menu</a></li></ul></nav>""", "The menu has an empty list item")]
    [InlineData("""<h1>Hi</h1><nav class="navbar-expand-lg"><button data-bs-toggle="collapse" data-bs-target="#main"></button></nav>""", "nothing on the page has the ID 'main'")]
    [InlineData("""<h1>Hi</h1><nav class="navbar-expand-lg"><div class="collapse navbar-collapse" id="main"><a href="/shop/menu">Menu</a></div></nav>""", "nothing opens it")]
    [InlineData("""<h1>Hi</h1><nav><button data-bs-toggle="collapse" data-bs-target="#main"></button><div class="collapse navbar-collapse" id="main"></div></nav>""", "hidden on wide screens too")]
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
    [InlineData("""<h1>Hi</h1><a href="#" role="button">Open</a><a href="#menu" data-bs-toggle="collapse">Menu</a><div id="menu"></div><a id="top"></a>""")]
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

    [Theory]
    [InlineData("<dt>Address</dt><dd>Address: 214 Alder Street</dd>", "'Address'")]
    [InlineData("<p>Opening hours: Opening hours: 7 to 6</p>", "'Opening hours'")]
    [InlineData("<dt>Address</dt><dd>214 Alder Street</dd><dt>Hours</dt><dd>Every day: 7 to 6</dd>", null)]
    [InlineData("<p>Knock knock. Who is there?</p>", null)]
    public void ALabelThatIsThereTwice_IsAProblem(string markup, string expected)
    {
        // Act
        var problems = Review("<h1>Visit</h1>" + markup).Problems;

        // Assert
        if (expected is null)
        {
            Assert.Empty(problems);
        }
        else
        {
            Assert.Contains($"A label shows twice in a row: {expected}", Assert.Single(problems), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("", "no sentence under its heading (the Subtitle of the page, or heroText of the design) and no button")]
    [InlineData("<p class=\"sd-lead\">Coffee, roasted here.</p><a href=\"/shop/events/1\">Latte art</a>", "has no button")]
    [InlineData("<a class=\"btn btn-primary btn-lg\" href=\"/shop/menu\">See the menu</a>", "has no sentence")]
    [InlineData("<p class=\"sd-lead\">Coffee, roasted here.</p><a class=\"btn btn-primary btn-lg\" href=\"/shop/menu\">See the menu</a>", null)]
    public void TheTopOfADesignedHomePage_HasASentenceAndAButton(string hero, string expected)
    {
        // Arrange
        var markup = $"""<nav><a href="/shop/menu">Menu</a></nav><section class="sd-hero"><h1>Bean There</h1>{hero}</section><main><p>Coffee. <a href="/shop/menu">All drinks</a></p></main>""";

        // Act
        var problems = Review(markup, isHome: true).Problems;

        // Assert
        if (expected is null)
        {
            Assert.Empty(problems);
        }
        else
        {
            Assert.Contains(expected, Assert.Single(problems), StringComparison.Ordinal);
        }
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

    private static SitePageReviewResult Review(string markup, bool isHome = false, bool isNewTheme = false, string[] scripts = null)
        => SitePageReview.Review(new ThemePagePreview { StatusCode = 200, BodyMarkup = markup, Scripts = scripts ?? [] }, "/shop", isHome, 2026, "back-office", isNewTheme);
}
