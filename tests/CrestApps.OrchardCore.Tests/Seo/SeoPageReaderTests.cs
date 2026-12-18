using System.Net;
using System.Text;
using CrestApps.Core.DataIngestion;
using CrestApps.OrchardCore.Seo.Audits;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// The page reader of the audits fetches only the site's own pages, redirects included.
/// </summary>
public sealed class SeoPageReaderTests
{
    private const string BaseUrl = "https://example.com";

    [Fact]
    public async Task ReadAsync_RedirectToAnotherHost_IsNotFollowed()
    {
        // Arrange
        var handler = new FakeHandler(request => request.RequestUri.AbsolutePath == "/old"
            ? Redirect("http://10.0.0.5/admin")
            : Html("<html><body><main><p>Internal</p></main></body></html>"));
        var reader = CreateReader(handler);

        // Act
        var page = await reader.ReadAsync(BaseUrl + "/old", BaseUrl, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(302, page.StatusCode);
        Assert.Equal([BaseUrl + "/old"], handler.Requests);
        Assert.True(string.IsNullOrEmpty(page.Markdown));
    }

    [Fact]
    public async Task ReadAsync_RedirectOnTheSameHost_IsFollowed()
    {
        // Arrange
        var handler = new FakeHandler(request => request.RequestUri.AbsolutePath == "/old"
            ? Redirect("/new")
            : Html("<html><head><title>New page</title></head><body><main><h1>New page</h1><p>Moved here.</p></main></body></html>"));
        var reader = CreateReader(handler);

        // Act
        var page = await reader.ReadAsync(BaseUrl + "/old", BaseUrl, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(200, page.StatusCode);
        Assert.Equal([BaseUrl + "/old", BaseUrl + "/new"], handler.Requests);
        Assert.Equal(BaseUrl + "/new", page.FinalUrl);
        Assert.Contains("Moved here.", page.Markdown, StringComparison.Ordinal);
    }

    private static SeoPageReader CreateReader(HttpMessageHandler handler)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(clients => clients.CreateClient(SeoPageReader.HttpClientName)).Returns(() => new HttpClient(handler, disposeHandler: false));

        return new SeoPageReader(factory.Object, HtmlToMarkdownConverter.Default, NullLogger<SeoPageReader>.Instance);
    }

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);

        return response;
    }

    private static HttpResponseMessage Html(string html)
        => new(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") };

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri.ToString());

            var response = _respond(request);
            response.RequestMessage = request;

            return Task.FromResult(response);
        }
    }
}
