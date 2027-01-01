using Microsoft.Playwright;

namespace CrestApps.OrchardCore.Testing.Playwright;

/// <summary>
/// A page of its own browser context, at a viewport, that records what went wrong while it was open: console errors,
/// uncaught script errors and failed requests to the site. A test opens one, drives it, and asserts that
/// <see cref="Problems"/> is empty along with what it checks.
/// </summary>
public sealed class SitePage : IAsyncDisposable
{
    private readonly List<string> _problems = [];
    private readonly HashSet<string> _downloads = new(StringComparer.Ordinal);
    private readonly Uri _baseAddress;

    // The page the test is leaving, while it does.
    private volatile string _leftUrl;

    private SitePage(IBrowserContext context, IPage page, Uri baseAddress, Viewport viewport)
    {
        Context = context;
        Page = page;
        Viewport = viewport;
        _baseAddress = baseAddress;
    }

    /// <summary>
    /// Gets the browser context, which holds the page's cookies.
    /// </summary>
    public IBrowserContext Context { get; }

    /// <summary>
    /// Gets the page.
    /// </summary>
    public IPage Page { get; }

    /// <summary>
    /// Gets the viewport the page is shown at.
    /// </summary>
    public Viewport Viewport { get; }

    /// <summary>
    /// Gets what went wrong since the page opened or since <see cref="ClearProblems"/>: console errors, uncaught script
    /// errors, requests to the site that failed, and responses from the site with a 4xx or 5xx status.
    /// </summary>
    public IReadOnlyList<string> Problems
    {
        get
        {
            lock (_problems)
            {
                return [.. _problems];
            }
        }
    }

    /// <summary>
    /// Opens a page in a new browser context.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="baseAddress">The site's address; relative paths are resolved against it.</param>
    /// <param name="viewport">The viewport, or <see langword="null"/> for <see cref="Viewport.Desktop"/>.</param>
    /// <returns>The page.</returns>
    public static async Task<SitePage> OpenAsync(IBrowser browser, Uri baseAddress, Viewport viewport = null)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(baseAddress);

        viewport ??= Viewport.Desktop;

        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = baseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = viewport.Width, Height = viewport.Height },
            IsMobile = viewport.IsMobile,
            HasTouch = viewport.IsMobile,
        });

        var page = await context.NewPageAsync();
        var sitePage = new SitePage(context, page, baseAddress, viewport);

        page.Console += (_, message) =>
        {
            // A failed load is logged to the console as well; the request and response handlers record the site's own
            // and ignore other hosts, such as a CDN a runner cannot reach.
            if (message.Type == "error" && !message.Text.StartsWith("Failed to load resource", StringComparison.Ordinal))
            {
                sitePage.AddProblem($"console: {message.Text}");
            }
        };
        page.PageError += (_, error) => sitePage.AddProblem($"script: {error}");
        page.RequestFailed += (_, request) =>
        {
            if (sitePage.IsSite(request.Url) && !sitePage.IsExpectedDownload(request) && !sitePage.IsDroppedByLeaving(request))
            {
                sitePage.AddProblem($"request failed: {request.Method} {request.Url}: {request.Failure} ({request.ResourceType}, redirected from {request.RedirectedFrom?.Url ?? "nowhere"}, while the page was {page.Url})");
            }
        };
        page.Response += (_, response) =>
        {
            if (response.Status >= 400 && sitePage.IsSite(response.Url))
            {
                sitePage.AddProblem($"response: {response.Request.Method} {response.Url}: {response.Status}");
            }
        };

        return sitePage;
    }

    /// <summary>
    /// Goes to a page of the site and waits until it reaches a load state.
    /// </summary>
    /// <param name="path">The path, relative to the site's address.</param>
    /// <param name="state">The state to wait for: the network being idle by default. A page that keeps a connection open,
    /// such as a live feed, never gets there; use <see cref="LoadState.Load"/> for it.</param>
    /// <returns>The main response.</returns>
    public async Task<IResponse> GotoAsync(string path, LoadState state = LoadState.NetworkIdle)
    {
        IResponse response;
        _leftUrl = Page.Url;

        try
        {
            response = await Page.GotoAsync(path);
        }
        finally
        {
            _leftUrl = null;
        }

        await Page.WaitForLoadStateAsync(state);

        return response;
    }

    /// <summary>
    /// Signs in through the site's login page and waits to leave it. What goes wrong on the way in is not kept: the page
    /// the site lands on is not what a test checks (a blank site has no home page and answers 404). Problems recorded
    /// before are kept.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The site did not sign the user in.</exception>
    public async Task SignInAsync(string userName, string password)
    {
        int before;

        lock (_problems)
        {
            before = _problems.Count;
        }

        await Page.GotoAsync("Login");
        await Page.Locator("input[name='LoginForm.UserName']").FillAsync(userName);
        await Page.Locator("input[name='LoginForm.Password']").FillAsync(password);
        await Page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();

        // The site either leaves the login page or shows why it did not; the first sign-in of a run can be slow while the
        // pages it lands on compile, so only a shown error ends the wait early.
        var signedIn = Page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase), new PageWaitForURLOptions { Timeout = 90_000 });
        var refused = Page.Locator(".validation-summary-errors li, .field-validation-error:not(:empty)").First.WaitForAsync(new LocatorWaitForOptions { Timeout = 90_000 });

        // The wait that loses ends later, when it times out or the page closes; its failure is not news.
        _ = refused.ContinueWith(wait => wait.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

        if (await Task.WhenAny(signedIn, refused) != signedIn || !signedIn.IsCompletedSuccessfully)
        {
            var errors = await Page.Locator(".validation-summary-errors, .field-validation-error").AllInnerTextsAsync();

            throw new InvalidOperationException($"Signing in as '{userName}' failed: {string.Join(" ", errors).Trim()}", signedIn.Exception);
        }

        lock (_problems)
        {
            if (_problems.Count > before)
            {
                _problems.RemoveRange(before, _problems.Count - before);
            }
        }
    }

    /// <summary>
    /// Checks the page with <see cref="AccessibilityChecker"/>.
    /// </summary>
    /// <returns>The findings.</returns>
    public Task<IReadOnlyList<string>> CheckAccessibilityAsync()
        => AccessibilityChecker.CheckAsync(Page);

    /// <summary>
    /// Checks the page with <see cref="UxChecker"/>.
    /// </summary>
    /// <returns>The findings.</returns>
    public Task<IReadOnlyList<string>> CheckUxAsync()
        => UxChecker.CheckAsync(Page);

    /// <summary>
    /// Saves a full-page screenshot in <see cref="ScreenshotArtifacts.Folder"/>, named after the viewport.
    /// </summary>
    /// <param name="name">The screenshot's name, such as the page.</param>
    /// <returns>The path of the file.</returns>
    public async Task<string> ScreenshotAsync(string name)
    {
        var path = ScreenshotArtifacts.PathFor($"{name}-{Viewport.Name}");
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = path, FullPage = true });

        return path;
    }

    /// <summary>
    /// Says that the test is about to download a file from an address. Chromium reports a navigation that turns into a
    /// download as an aborted request, which is then no problem for that address; any other failure of it still is.
    /// </summary>
    /// <param name="url">The absolute address of the file.</param>
    public void ExpectDownload(string url)
    {
        lock (_problems)
        {
            _downloads.Add(url);
        }
    }

    /// <summary>
    /// Forgets the problems recorded so far, such as those of a step a test caused on purpose.
    /// </summary>
    public void ClearProblems()
    {
        lock (_problems)
        {
            _problems.Clear();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
        => await Context.DisposeAsync();

    private bool IsExpectedDownload(IRequest request)
    {
        lock (_problems)
        {
            return request.Method == "GET" && request.Failure == "net::ERR_ABORTED" && _downloads.Contains(request.Url);
        }
    }

    // The test left a page that was still loading something with its script, such as the small cart. The browser drops that
    // request, which says nothing about the site.
    private bool IsDroppedByLeaving(IRequest request)
        => _leftUrl is { } url && url == Page.Url && request.Failure == "net::ERR_ABORTED" && request.ResourceType is ("fetch" or "xhr");

    private void AddProblem(string problem)
    {
        lock (_problems)
        {
            _problems.Add(problem);
        }
    }

    private bool IsSite(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var address)
            && string.Equals(address.Host, _baseAddress.Host, StringComparison.OrdinalIgnoreCase)
            && address.Port == _baseAddress.Port;
}
