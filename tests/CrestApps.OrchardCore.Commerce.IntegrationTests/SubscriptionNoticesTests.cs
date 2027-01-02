using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// What a subscriber is told about a renewal that failed and a trial that ends, on the store's calendar: each notice once and
/// in order, in their language, and no more once they paid on the page the notice links to.
/// </summary>
public sealed partial class SubscriptionNoticesTests : IClassFixture<SubscriptionNoticesFixture>
{
    private readonly SubscriptionNoticesFixture _site;

    public SubscriptionNoticesTests(SubscriptionNoticesFixture site)
    {
        _site = site;
        _site.StartOnMondayNoon();
    }

    [Fact]
    public async Task AFailedRenewal_IsToldInOrder_AndASecondFailureStartsNothingOver()
    {
        // Arrange
        const string email = "in-order@example.com";
        var id = await _site.SubscribeAsync(email);
        var failed = _site.Now;

        // Act and assert: at once, after three days and a day before the grace days are over.
        await _site.FailRenewalAsync(id);
        await _site.PassAsync(TimeSpan.FromMinutes(1));
        Assert.Equal("Your payment for Garden club is overdue", Assert.Single(_site.EmailsTo(email)).Subject);

        await _site.PassAsync(TimeSpan.FromDays(1));
        await _site.FailRenewalAsync(id);
        await _site.PassAsync(TimeSpan.FromMinutes(1));
        Assert.Single(_site.EmailsTo(email));

        await _site.PassAsync(TimeSpan.FromDays(2));
        Assert.Equal(2, _site.EmailsTo(email).Count);

        await _site.PassAsync(TimeSpan.FromDays(3));
        var messages = _site.EmailsTo(email);
        Assert.Equal(3, messages.Count);
        Assert.Contains("Garden club stops on " + failed.AddDays(7).ToString("D", CultureInfo.InvariantCulture), messages[2].Subject, StringComparison.Ordinal);

        // The grace days are over: the subscription ends and nothing more is sent.
        _site.Clock.Offset += TimeSpan.FromDays(2);
        await _site.SweepAsync();
        await _site.PassAsync(TimeSpan.FromDays(10));
        Assert.Equal(SubscriptionStatus.Expired, (await _site.FindAsync(id)).Status);
        Assert.Equal(3, _site.EmailsTo(email).Count);
    }

    [Fact]
    public async Task ANotice_WaitsForTheSendWindow_AndIsWrittenInTheSubscribersLanguage()
    {
        // Arrange: it fails at 20:00, and mail goes out from 9:00 to 17:00.
        const string email = "french@example.com";
        _site.Clock.Offset += TimeSpan.FromHours(8);
        var id = await _site.SubscribeAsync(email, subscription => subscription.Culture = "fr-FR");
        await _site.FailRenewalAsync(id);

        // Act and assert
        await _site.PassAsync(TimeSpan.FromHours(1));
        Assert.Empty(_site.EmailsTo(email));

        await _site.PassAsync(TimeSpan.FromHours(14));
        var message = Assert.Single(_site.EmailsTo(email));
        var graceEnds = (await _site.FindAsync(id)).GraceEndsUtc.Value.ToString("D", CultureInfo.GetCultureInfo("fr-FR"));
        Assert.Contains(graceEnds, message.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PayingOnTheLinkedPage_NeedsNoSignIn_AndEndsTheNotices()
    {
        // Arrange
        const string email = "pays@example.com";
        var id = await _site.SubscribeAsync(email);
        await _site.FailRenewalAsync(id);
        await _site.PassAsync(TimeSpan.FromMinutes(1));
        var link = LinkIn(Assert.Single(_site.EmailsTo(email)));
        using var client = await _site.CreateClientAsync();

        // Act
        using var opened = await client.GetAsync(link, TestContext.Current.CancellationToken);
        var html = await opened.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var paid = await PostAsync(client, link, html);
        var answer = await paid.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert: the page is private and shows only this subscription, and the payment counts at once.
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        Assert.Contains("no-store", opened.Headers.CacheControl.ToString(), StringComparison.Ordinal);
        Assert.Equal("noindex", Assert.Single(opened.Headers.GetValues("X-Robots-Tag")));
        Assert.Equal("no-referrer", Assert.Single(opened.Headers.GetValues("Referrer-Policy")));
        Assert.DoesNotContain(email, html, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam Lee", html, StringComparison.Ordinal);
        Assert.Contains("Your payment was received", answer, StringComparison.Ordinal);

        var subscription = await _site.FindAsync(id);
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(4, subscription.CyclesBilled);
        Assert.Null(subscription.GraceEndsUtc);

        await _site.PassAsync(TimeSpan.FromDays(7));
        Assert.Single(_site.EmailsTo(email));
        Assert.All(await FollowUpsOfAsync(id), followUp => Assert.Equal(FollowUpState.Canceled, followUp.State));
    }

    [Fact]
    public async Task PayingAfterTheGraceDays_BringsTheSubscriptionBack()
    {
        // Arrange
        const string email = "late@example.com";
        var id = await _site.SubscribeAsync(email);
        await _site.FailRenewalAsync(id);
        await _site.PassAsync(TimeSpan.FromMinutes(1));
        var link = LinkIn(Assert.Single(_site.EmailsTo(email)));
        _site.Clock.Offset += TimeSpan.FromDays(9);
        await _site.SweepAsync();
        Assert.Equal(SubscriptionStatus.Expired, (await _site.FindAsync(id)).Status);
        using var client = await _site.CreateClientAsync();

        // Act
        var html = await client.GetStringAsync(link, TestContext.Current.CancellationToken);
        using var paid = await PostAsync(client, link, html);

        // Assert
        Assert.Contains("Paying starts it again", html, StringComparison.Ordinal);
        var subscription = await _site.FindAsync(id);
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.True(subscription.IsCurrent(_site.Now));
    }

    [Fact]
    public async Task ADeclinedCard_IsSaidOnThePage_AndTheNoticesGoOn()
    {
        // Arrange: the test provider declines an amount that ends in .02.
        const string email = "declined@example.com";
        var id = await _site.SubscribeAsync(email, subscription => subscription.Amount = 25.02m);
        await _site.FailRenewalAsync(id);
        await _site.PassAsync(TimeSpan.FromMinutes(1));
        var link = LinkIn(Assert.Single(_site.EmailsTo(email)));
        using var client = await _site.CreateClientAsync();

        // Act
        using var answer = await PostAsync(client, link, await client.GetStringAsync(link, TestContext.Current.CancellationToken));
        var html = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        await _site.PassAsync(TimeSpan.FromDays(3));

        // Assert
        Assert.Contains("the payment didn't go through", WebUtility.HtmlDecode(html), StringComparison.Ordinal);
        Assert.Equal(SubscriptionStatus.PastDue, (await _site.FindAsync(id)).Status);
        Assert.Equal(2, _site.EmailsTo(email).Count);
    }

    [Fact]
    public async Task ATrial_IsToldToEnd_AWeekAndADayBefore()
    {
        // Arrange
        const string email = "trial@example.com";
        var ends = _site.Now.AddDays(10);
        var id = await StartTrialAsync(email, ends);

        // Act and assert
        await _site.PassAsync(TimeSpan.FromDays(2));
        Assert.Empty(_site.EmailsTo(email));
        await _site.PassAsync(TimeSpan.FromDays(1));
        var first = Assert.Single(_site.EmailsTo(email));
        Assert.Contains("25.00", first.TextBody, StringComparison.Ordinal);
        Assert.Contains(ends.ToString("D", CultureInfo.InvariantCulture), first.Subject, StringComparison.Ordinal);
        await _site.PassAsync(TimeSpan.FromDays(6));
        Assert.Equal(2, _site.EmailsTo(email).Count);

        // The first payment ends the trial.
        await _site.InTenantAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().RecordRenewalAsync(id, ends, cancellationToken: TestContext.Current.CancellationToken));
        await _site.PassAsync(TimeSpan.FromDays(7));
        Assert.Equal(2, _site.EmailsTo(email).Count);
    }

    [Fact]
    public async Task AShortTrial_SkipsTheNoticeItIsTooLateFor()
    {
        // Arrange and act
        const string email = "short-trial@example.com";
        await StartTrialAsync(email, _site.Now.AddDays(3));
        await _site.PassAsync(TimeSpan.FromMinutes(1));

        // Assert: "a week before" was over when it started.
        Assert.Empty(_site.EmailsTo(email));
        await _site.PassAsync(TimeSpan.FromDays(2));
        Assert.Single(_site.EmailsTo(email));
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("CfDJ8nonsense")]
    public async Task ALinkThatWasAltered_ShowsNothing(string token)
    {
        // Arrange
        using var client = await _site.CreateClientAsync();

        // Act
        using var response = await client.GetAsync("subscriptions/card/" + token, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("This link no longer works", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private async Task<string> StartTrialAsync(string email, DateTime ends)
    {
        var id = await _site.SubscribeAsync(email, subscription =>
        {
            subscription.Status = SubscriptionStatus.Paused;
            subscription.CyclesBilled = 0;
            subscription.CurrentPeriodStartUtc = _site.Now;
            subscription.CurrentPeriodEndUtc = ends;
            subscription.TrialEndsUtc = ends;
        });

        // Resuming puts it in its trial, which tells the handlers as a purchase does.
        var resumed = await _site.InTenantAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().ResumeAsync(id, TestContext.Current.CancellationToken));
        Assert.Equal(SubscriptionStatus.Trialing, resumed.Status);

        return id;
    }

    private Task<IReadOnlyList<FollowUp>> FollowUpsOfAsync(string id)
        => _site.InTenantAsync(services => services.GetRequiredService<IFollowUpService>().ListBySubjectAsync(new RecordRef(SubscriptionConstants.RecordKind, id), TestContext.Current.CancellationToken));

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string link, string html)
        => client.PostAsync(link, new FormUrlEncodedContent(TestForm.Read(html, "/subscriptions/card/").Fields), TestContext.Current.CancellationToken);

    private static string LinkIn(MimeMessage message)
    {
        var link = CardLink().Match(message.TextBody);
        Assert.True(link.Success, message.TextBody);

        return link.Value;
    }

    [GeneratedRegex(@"https?://\S+/subscriptions/card/[^\s]+")]
    private static partial Regex CardLink();
}

/// <summary>
/// A store without Follow-ups.
/// </summary>
public sealed class SubscriptionsWithoutFollowUpsTests : IClassFixture<SubscriptionNoticesFixture>
{
    private readonly SubscriptionNoticesFixture _site;

    public SubscriptionsWithoutFollowUpsTests(SubscriptionNoticesFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task TurningFollowUpsOff_LeavesTheLifecycleAsItIs()
    {
        // Arrange
        const string email = "quiet@example.com";
        await _site.DisableFeatureAsync(FollowUpsConstants.Features.FollowUps);
        var id = await _site.SubscribeAsync(email);

        // Act
        await _site.FailRenewalAsync(id);
        var pastDue = await _site.FindAsync(id);
        _site.Clock.Offset += TimeSpan.FromDays(8);
        await _site.SweepAsync();

        // Assert
        Assert.Equal(SubscriptionStatus.PastDue, pastDue.Status);
        Assert.NotNull(pastDue.GraceEndsUtc);
        Assert.Equal(SubscriptionStatus.Expired, (await _site.FindAsync(id)).Status);
        Assert.Empty(_site.EmailsTo(email));
    }
}
