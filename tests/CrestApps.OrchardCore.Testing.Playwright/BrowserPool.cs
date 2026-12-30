using Microsoft.Playwright;

namespace CrestApps.OrchardCore.Testing.Playwright;

/// <summary>
/// Installs Chromium once for a test run and launches the browsers a suite shares, handing them out in turn. Every test
/// still opens its own browser context (<see cref="SitePage"/>), so nothing a page stores reaches another test.
/// </summary>
/// <remarks>
/// When Chromium can't be installed or started (no network, no browser dependencies), the pool records why in
/// <see cref="SkipReason"/> so a suite can skip its tests on a machine without a browser, unless the
/// <see cref="RequiredVariable"/> environment variable is <c>true</c> (CI sets it) or the suite asks for a browser to be
/// required, which turns the problem into a failure.
/// </remarks>
public sealed class BrowserPool : IAsyncDisposable
{
    /// <summary>
    /// The environment variable that turns a missing browser into a failure instead of a skip.
    /// </summary>
    public const string RequiredVariable = "CRESTAPPS_PLAYWRIGHT_REQUIRED";

    /// <summary>
    /// The environment variable with the path of an installed Chromium to use, for a machine that can't download one.
    /// </summary>
    public const string ExecutablePathVariable = "CRESTAPPS_PLAYWRIGHT_EXECUTABLE_PATH";

    private static readonly SemaphoreSlim _installLock = new(1, 1);
    private static bool _installed;

    private readonly List<IBrowser> _browsers = [];
    private IPlaywright _playwright;
    private int _next = -1;

    private BrowserPool()
    {
    }

    /// <summary>
    /// Gets why there is no browser, or <see langword="null"/> when the pool has browsers.
    /// </summary>
    public string SkipReason { get; private set; }

    /// <summary>
    /// Gets whether the pool has browsers.
    /// </summary>
    public bool IsAvailable => SkipReason is null;

    /// <summary>
    /// Installs Chromium if needed and launches the browsers. Nothing is installed when the launch options or
    /// <see cref="ExecutablePathVariable"/> name a browser.
    /// </summary>
    /// <param name="count">How many browsers to launch.</param>
    /// <param name="launchOptions">The launch options, or <see langword="null"/> for headless Chromium.</param>
    /// <param name="required">Whether a missing browser fails instead of being recorded in <see cref="SkipReason"/>;
    /// it is also required when <see cref="RequiredVariable"/> is <c>true</c>.</param>
    /// <returns>The pool.</returns>
    public static async Task<BrowserPool> StartAsync(int count = 1, BrowserTypeLaunchOptions launchOptions = null, bool required = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        var pool = new BrowserPool();
        required |= bool.TryParse(Environment.GetEnvironmentVariable(RequiredVariable), out var fromEnvironment) && fromEnvironment;

        try
        {
            launchOptions ??= new BrowserTypeLaunchOptions { Headless = true };

            if (Environment.GetEnvironmentVariable(ExecutablePathVariable) is { Length: > 0 } executablePath)
            {
                launchOptions.ExecutablePath ??= executablePath;
            }

            if (string.IsNullOrEmpty(launchOptions.ExecutablePath))
            {
                await InstallChromiumAsync();
            }

            pool._playwright = await Microsoft.Playwright.Playwright.CreateAsync();

            // One at a time, so a browser that launched before a failure is in the pool to be closed.
            for (var index = 0; index < count; index++)
            {
                pool._browsers.Add(await pool._playwright.Chromium.LaunchAsync(launchOptions));
            }
        }
        catch (Exception exception)
        {
            // The browsers that did launch, and the driver, are not left running.
            await pool.DisposeAsync();
            pool._browsers.Clear();
            pool._playwright = null;

            if (required)
            {
                throw;
            }

            pool.SkipReason = $"No browser: {exception.Message} Set {RequiredVariable}=true to fail instead of skipping.";
        }

        return pool;
    }

    /// <summary>
    /// Returns the browser the next test opens its pages in, taking the browsers in turn.
    /// </summary>
    /// <returns>The browser.</returns>
    public IBrowser Next()
        => IsAvailable
            ? _browsers[(int)((uint)Interlocked.Increment(ref _next) % (uint)_browsers.Count)]
            : throw new InvalidOperationException(SkipReason);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        foreach (var browser in _browsers)
        {
            await browser.DisposeAsync();
        }

        _playwright?.Dispose();
    }

    private static async Task InstallChromiumAsync()
    {
        // The installs of several suites in one process would queue on Playwright's own lock; this keeps it to one.
        await _installLock.WaitAsync();

        try
        {
            if (_installed)
            {
                return;
            }

            var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);

            if (exitCode != 0)
            {
                throw new InvalidOperationException($"Playwright could not install Chromium (exit code {exitCode}).");
            }

            _installed = true;
        }
        finally
        {
            _installLock.Release();
        }
    }
}
