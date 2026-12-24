using CrestApps.OrchardCore.Telephony.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

[assembly: AssemblyFixture(typeof(PlaywrightBrowserFixture))]

namespace CrestApps.OrchardCore.Telephony.PlaywrightTests.Infrastructure;

/// <summary>
/// Installs Chromium once for the whole test run and launches a few browsers the tests share, taking turns. Every test
/// still gets its own harness server and its own browser contexts (see <see cref="SoftPhoneBrowserTest"/>), so nothing a
/// page stores or does reaches another test.
/// </summary>
/// <remarks>
/// Each test used to install and launch its own Chromium. The installs queue on one lock, and with every collection
/// running at once a test's setup reached 25 seconds, while a score of browsers starting together starved the pages of
/// the tests already running. One browser for every page went the other way: with every test running at once, its
/// single browser process fell behind and the Telnyx phones never registered. A few spread the pages out.
/// </remarks>
public sealed class PlaywrightBrowserFixture : IAsyncLifetime
{
    private static readonly int _browserCount = Math.Clamp(Environment.ProcessorCount / 4, 1, 6);

    private BrowserPool _browsers;

    /// <summary>
    /// Returns the browser the next test opens its pages in, taking the browsers in turn.
    /// </summary>
    public IBrowser NextBrowser()
        => _browsers.Next();

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _browsers = await BrowserPool.StartAsync(_browserCount, new BrowserTypeLaunchOptions
        {
            Headless = true,

            // The soft phone sends a real MediaStreamTrack: it swaps the capture into a long-lived send stream, so a
            // scripted stand-in for getUserMedia no longer gets as far as the media adapter. Chromium's fake capture
            // device gives it a real track without a microphone or a permission prompt.
            Args = ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream"],
        }, required: true);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_browsers is not null)
        {
            await _browsers.DisposeAsync();
        }
    }
}
