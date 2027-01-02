using CrestApps.OrchardCore.Telephony.PlaywrightTests.Infrastructure;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.Telephony.PlaywrightTests;

/// <summary>
/// A colleague's extension call rings this phone with Answer and Decline -- every time, not only the first -- driven
/// through the soft phone's own Telnyx adapter over <see cref="FakeTelnyxSdk"/>.
/// </summary>
/// <remarks>
/// Live, the first extension call to a phone rang and was answered. Every later one was answered on arrival, under a
/// second, with no ring and nothing on screen, so the caller heard nobody and the callee never knew. Answering a ring
/// had left the phone believing it was expecting a leg, for good: the flag that says "the agent answered" was never
/// cleared when that call ended, and the adapter read it as "answer the next leg".
/// </remarks>
public sealed class SoftPhoneIncomingExtensionRingTests : SoftPhoneBrowserTest
{
    // Stands in for the Contact Center's accept endpoint, which a Contact Center offer's Answer posts to.
    private const string AcceptScript =
        """
        window.acceptTest = { accepts: 0 };
        (function () {
            var realFetch = window.fetch.bind(window);
            window.fetch = function (url, init) {
                if (String(url).indexOf('/accept') !== 0) {
                    return realFetch(url, init);
                }

                window.acceptTest.accepts++;
                return Promise.resolve({ ok: true, json: function () { return Promise.resolve({ succeeded: true, requiresDeviceAnswer: false }); } });
            };
        }());
        """;

    [Theory]
    [InlineData("ringLeg")]
    [InlineData("ringColleagueLeg")]
    public async Task ASecondAndThirdExtensionCall_Ring_AfterAnEarlierOneWasAnsweredAndEnded(string ring)
    {
        // Arrange - a colleague calls, the agent answers, and the colleague hangs up.
        var page = await OpenTelnyxPhoneAsync();
        await RingAndAnswerAsync(page, ring, "ext-in-1");
        await page.EvaluateAsync("() => window.fakeTelnyx.byLeg('ext-in-1').hangup()");
        await page.WaitForFunctionAsync("() => window.telephonySoftPhone.getInstance().getActiveCalls().length === 0");

        // Act / Assert - the next call rings, and so does the one after it.
        foreach (var leg in new[] { "ext-in-2", "ext-in-3" })
        {
            await RingAsync(page, ring, leg);
            await page.Locator("[data-telephony-incoming]").WaitForAsync();
            await page.WaitForTimeoutAsync(300);
            Assert.Equal(0, await AnswersAsync(page, leg));
            Assert.True(await page.Locator("[data-telephony-incoming-answer]").IsVisibleAsync());
            await CaptureAsync(page, "extension-call-rings-again-" + leg);

            await page.ClickAsync("[data-telephony-incoming-answer]");
            await page.WaitForFunctionAsync("leg => window.fakeTelnyx.byLeg(leg).answers === 1", leg);
            await page.EvaluateAsync("leg => window.fakeTelnyx.byLeg(leg).hangup()", leg);
            await page.WaitForFunctionAsync("() => window.telephonySoftPhone.getInstance().getActiveCalls().length === 0");
        }
    }

    [Fact]
    public async Task AColleaguesRing_DuringAnAcceptedContactCenterCall_IsNeverAnsweredByItself()
    {
        // Arrange - a Contact Center offer is accepted, and its leg (untagged) reaches the browser after the accept: it is
        // the one leg the phone expects, and is answered without ringing.
        var page = await OpenTelnyxPhoneAsync(AcceptScript);
        await SetIncomingOfferAsync(page, "cc-call", "+17025550101", "res-1");
        await page.ClickAsync("[data-telephony-incoming-answer]");
        await page.WaitForFunctionAsync("() => window.acceptTest.accepts === 1");
        await page.EvaluateAsync("() => window.fakeTelnyx.ringLeg('cc-leg')");
        await page.WaitForFunctionAsync("() => window.fakeTelnyx.byLeg('cc-leg').answers === 1");

        // Act - a colleague calls while the agent is on that call, with a plain leg and with a tagged one.
        await page.EvaluateAsync("() => window.fakeTelnyx.ringLeg('colleague-1')");
        await page.EvaluateAsync("() => window.fakeTelnyx.ringColleagueLeg('colleague-2')");
        await page.WaitForTimeoutAsync(400);

        // Assert - neither was answered; the phone turned them away rather than dropping them into the call.
        Assert.Equal(0, await AnswersAsync(page, "colleague-1"));
        Assert.Equal(0, await AnswersAsync(page, "colleague-2"));
    }

    [Fact]
    public async Task AnExtensionDialThatFails_LeavesNothingExpected_SoTheNextCallRings()
    {
        // Arrange - the harness refuses every extension call, the way a busy or offline colleague's is refused.
        var page = await OpenTelnyxPhoneAsync();
        await page.ClickAsync("[data-telephony-dial-mode-toggle]");
        await page.FillAsync("[data-telephony-number]", "2");
        await page.ClickAsync("[data-telephony-dial]");
        await WaitForAsync(() => Server.Provider.GetExtensionDialCount() == 1);
        await page.WaitForTimeoutAsync(300);

        // Act
        await page.EvaluateAsync("() => window.fakeTelnyx.ringLeg('ext-in-1')");

        // Assert
        await page.Locator("[data-telephony-incoming]").WaitForAsync();
        await page.WaitForTimeoutAsync(300);
        Assert.Equal(0, await AnswersAsync(page, "ext-in-1"));
    }

    [Fact]
    public async Task AfterARingIsDeclined_TheNextExtensionCallRings()
    {
        // Arrange
        var page = await OpenTelnyxPhoneAsync();
        await RingAsync(page, "ringColleagueLeg", "ext-in-1");
        await page.Locator("[data-telephony-incoming]").WaitForAsync();
        await page.ClickAsync("[data-telephony-incoming-ignore]");
        await page.WaitForFunctionAsync("() => window.fakeTelnyx.byLeg('ext-in-1').state === 'destroy'");

        // Act
        await RingAsync(page, "ringLeg", "ext-in-2");

        // Assert
        await page.Locator("[data-telephony-incoming]").WaitForAsync();
        await page.WaitForTimeoutAsync(300);
        Assert.Equal(0, await AnswersAsync(page, "ext-in-2"));
    }

    [Fact]
    public async Task AfterTheCallerGivesUpWhileItRings_TheNextExtensionCallRings()
    {
        // Arrange - the colleague hangs up while this phone is still ringing.
        var page = await OpenTelnyxPhoneAsync();
        await RingAsync(page, "ringColleagueLeg", "ext-in-1");
        await page.Locator("[data-telephony-incoming]").WaitForAsync();
        await page.EvaluateAsync("() => window.fakeTelnyx.byLeg('ext-in-1').hangup()");
        await page.Locator("[data-telephony-incoming]").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden });

        // Act
        await RingAsync(page, "ringLeg", "ext-in-2");

        // Assert
        await page.Locator("[data-telephony-incoming]").WaitForAsync();
        await page.WaitForTimeoutAsync(300);
        Assert.Equal(0, await AnswersAsync(page, "ext-in-2"));
    }

    // Live: the callee's phone heard that ANOTHER agent -- the caller -- had accepted a Contact Center offer (the server
    // tells the offer's queue and every supervisor too), and armed its auto-answer for it. The caller then dialed the
    // callee's extension from that call, and the callee's phone answered it within the window, silently.
    [Fact]
    public async Task AColleaguesCallFromTheirAcceptedContactCenterCall_Rings_EvenAfterThisPhoneHeardOfThatAccept()
    {
        // Arrange - the Contact Center layer passes on the other agent's accept, as it does for any it hears of.
        var page = await OpenTelnyxPhoneAsync();
        await page.EvaluateAsync("() => window.telephonySoftPhone.getInstance().armInboundAutoAnswer('someone-elses-offer')");

        // Act - the colleague's extension call reaches this phone a few seconds later, on a leg with no client state.
        await RingAsync(page, "ringLeg", "ext-in-1");

        // Assert
        await page.Locator("[data-telephony-incoming]").WaitForAsync();
        await page.WaitForTimeoutAsync(300);
        Assert.Equal(0, await AnswersAsync(page, "ext-in-1"));
    }

    // Bug: the SDK's socket dropped (the agent's Wi-Fi went away) and came back without the call; the SDK never sent a
    // hang-up for it, so the phone showed "In call" for a call that no longer existed, indefinitely.
    [Fact]
    public async Task AColleaguesCall_TheSdkDropsAcrossAReconnect_LeavesThePhone()
    {
        // Arrange
        var page = await OpenTelnyxPhoneAsync();
        await RingAndAnswerAsync(page, "ringLeg", "ext-in-1");

        // Act - the socket drops, the call vanishes from the SDK without a word, and the client logs back in.
        await page.EvaluateAsync(
            """
            () => {
                const client = window.fakeTelnyx.client;
                client.emit('telnyx.socket.close', {});
                client.calls = {};
                client.emit('telnyx.socket.open', {});
                client.emit('telnyx.ready', {});
            }
            """);

        // Assert
        await page.WaitForFunctionAsync("() => window.telephonySoftPhone.getInstance().getActiveCalls().length === 0");
        await WaitForAsync(() => Server.Provider.ClientDiagnosticCodes.Contains("browser-call-vanished"));
    }

    private static async Task RingAsync(IPage page, string ring, string leg)
        => await page.EvaluateAsync("([ring, leg]) => window.fakeTelnyx[ring](leg)", new[] { ring, leg });

    private static async Task RingAndAnswerAsync(IPage page, string ring, string leg)
    {
        await RingAsync(page, ring, leg);
        await page.Locator("[data-telephony-incoming]").WaitForAsync();
        Assert.Equal(0, await AnswersAsync(page, leg));
        await page.ClickAsync("[data-telephony-incoming-answer]");
        await page.WaitForFunctionAsync("leg => window.fakeTelnyx.byLeg(leg).state === 'active'", leg);
    }

    private static Task<int> AnswersAsync(IPage page, string leg)
        => page.EvaluateAsync<int>("leg => (window.fakeTelnyx.byLeg(leg) || { answers: -1 }).answers", leg);

    private async Task<IPage> OpenTelnyxPhoneAsync(string extraScript = null)
    {
        Server.Provider.BrowserMediaAdapterName = "telnyx-webrtc";
        var page = await Browser.NewPageAsync(new BrowserNewPageOptions { ViewportSize = DesktopAppViewport });
        await page.AddInitScriptAsync(FakeTelnyxSdk.Script);

        if (extraScript is not null)
        {
            await page.AddInitScriptAsync(extraScript);
        }

        await page.GotoAsync(Server.BaseUrl + "?browserAudio=true&styled");
        await WaitForConnectedAsync(page);
        await page.ClickAsync("[data-telephony-toggle]");
        await page.WaitForFunctionAsync("() => window.fakeTelnyx.ready", null, new PageWaitForFunctionOptions { Timeout = 5000 });

        return page;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
        {
            await Task.Delay(100);
        }

        Assert.True(condition());
    }
}
