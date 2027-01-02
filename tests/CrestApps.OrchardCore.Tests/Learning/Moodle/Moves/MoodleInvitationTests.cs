using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Invitations;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Core.Indexes;
using CrestApps.OrchardCore.Outreach.Core.Services;
using CrestApps.OrchardCore.Outreach.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The waves of invitations after a move, through the real outreach engine over the test database.
/// </summary>
public sealed class MoodleInvitationTests
{
    private const string MoodleHash = "carried";

    private readonly List<(string To, TemplatedEmailContent Email)> _sent = [];
    private readonly HashSet<string> _refused = [];

    private bool _canSend = true;
    private string _signInUrl = "https://new.test/Login";

    [Fact]
    public async Task AWave_InvitesWhomTheMoveBrought_Once_AtItsPace()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await harness.AddUserAsync("host", "host", "host@lab.test");
        await CarryAsync(harness, 5);
        await harness.ChangeUserAsync("p4", user => user.IsEnabled = false);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<global::YesSql.ISession>();
            var user = await session.Query<User, UserIndex>(index => index.NormalizedUserName == "P5").FirstOrDefaultAsync(TestContext.Current.CancellationToken);

            user.Email = null;
            await session.SaveAsync(user, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var wave = await StartAsync(harness, new MoodleInvitation { Subject = "Hello", Message = "We moved.", PerHour = 24, StartUtc = harness.Clock.UtcNow.AddHours(1) });
        var sent = new List<int>();

        foreach (var minutes in (int[])[0, 60, 4, 1, 5])
        {
            harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(minutes);
            await ProcessAsync(harness);
            sent.Add(_sent.Count);
        }

        // Assert
        Assert.Equal([0, 2, 2, 3, 3], sent);
        Assert.Equal(["p1@lab.test", "p2@lab.test", "p3@lab.test"], _sent.Select(email => email.To));

        var finished = Assert.Single(await WavesAsync(harness));

        Assert.Equal((wave, OutreachRunStatus.Completed, 3, 1, 0), (finished.ItemId, finished.Status, finished.Sent, finished.Skipped, finished.Failed));

        // Nobody is left for a second wave, but for who came since.
        await harness.CarryAsync(MoodleTables.Users, new StubRecordSource { SiteKey = "Moodle/lab" }.AddPerson("20", "new", "new@lab.test"));
        await StartAsync(harness, new MoodleInvitation { Subject = "Again", Message = "We moved." });
        await ProcessAsync(harness);
        Assert.Equal("new@lab.test", Assert.Single(_sent.Skip(3)).To);
    }

    [Fact]
    public async Task APersonWhoseEmailWasRefused_IsInvitedByTheNextWave()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await CarryAsync(harness, 2);
        _refused.Add("p1@lab.test");

        // Act
        await StartAsync(harness, new MoodleInvitation { Subject = "Hello", Message = "We moved." });
        await ProcessAsync(harness);

        var first = Assert.Single(await WavesAsync(harness));

        _refused.Clear();
        await StartAsync(harness, new MoodleInvitation { Subject = "Hello", Message = "We moved." });
        await ProcessAsync(harness);

        // Assert
        Assert.Equal((1, 1), (first.Sent, first.Failed));
        Assert.Equal(["p2@lab.test", "p1@lab.test"], _sent.Select(email => email.To));
    }

    [Fact]
    public async Task AReminder_GoesToWhoHasNoPasswordOfTheirOwn_InvitedBeforeOrNot()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await CarryAsync(harness, 3);
        await harness.ChangeUserAsync("p1", user => user.PasswordHash = "of the site");
        await harness.ChangeUserAsync("p2", user => user.PasswordHash = MoodleHash);
        await StartAsync(harness, new MoodleInvitation { Subject = "Hello", Message = "We moved." });
        await ProcessAsync(harness);
        Assert.Equal(3, _sent.Count);

        // Act
        await StartAsync(harness, new MoodleInvitation { Subject = "Reminder", Message = "We moved.", Audience = MoodleInvitationAudience.NoPassword });
        await ProcessAsync(harness);

        // Assert
        Assert.Equal(["p2@lab.test", "p3@lab.test"], _sent.Skip(3).Select(email => email.To));
        Assert.Contains("the password you had in Moodle", _sent[3].Email.Text, StringComparison.Ordinal);
        Assert.Contains("You have no password here yet", _sent[4].Email.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneWave_RunsAtATime_AndAStoppedOneSendsNothingMore()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await CarryAsync(harness, 3);

        var wave = await StartAsync(harness, new MoodleInvitation { Subject = "Hello", Message = "We moved.", PerHour = 12 });

        await ProcessAsync(harness);

        // Act
        Assert.Null(await StartAsync(harness, new MoodleInvitation { Subject = "Second", Message = "We moved." }));
        Assert.False(await harness.RunAsync(services => services.GetRequiredService<MoodleInvitationService>().StopAsync(Move("other"), wave, TestContext.Current.CancellationToken)));
        Assert.True(await harness.RunAsync(services => services.GetRequiredService<MoodleInvitationService>().StopAsync(Move(), wave, TestContext.Current.CancellationToken)));
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddHours(1);
        await ProcessAsync(harness);

        // Assert
        Assert.Single(_sent);
        Assert.Equal(OutreachRunStatus.Canceled, Assert.Single(await WavesAsync(harness)).Status);
    }

    [Theory]
    [InlineData(false, "https://new.test/Login")]
    [InlineData(true, null)]
    public async Task ASiteThatCanNotSend_Waits_AndCountsNobodyAsFailed(bool canSend, string signInUrl)
    {
        // Arrange
        await using var harness = await CreateAsync();

        await CarryAsync(harness, 1);
        (_canSend, _signInUrl) = (canSend, signInUrl);

        // Act
        await StartAsync(harness, new MoodleInvitation { Subject = "Hello", Message = "We moved." });
        await ProcessAsync(harness);

        // Assert
        var waiting = Assert.Single(await WavesAsync(harness));

        Assert.Equal((false, 0), (waiting.IsFinished, waiting.Failed));

        (_canSend, _signInUrl) = (true, "https://new.test/Login");
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddHours(1);
        await ProcessAsync(harness);
        Assert.Single(_sent);
    }

    [Fact]
    public async Task ATest_GoesToTheWriterAlone_AndMarksNobody()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await harness.AddUserAsync("host", "host", "host@lab.test");
        await CarryAsync(harness, 1);

        // Act
        var address = await harness.RunAsync(services => services.GetRequiredService<MoodleInvitationService>()
            .SendTestAsync(new MoodleInvitation { Subject = "Hello", Message = "We moved." }, "host", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("host@lab.test", address);
        Assert.Equal("host@lab.test", Assert.Single(_sent).To);
        Assert.All(await harness.ListUsersAsync(), user => Assert.Null(MoodleInvitationMark.Find(user)));
    }

    [Fact]
    public async Task TheEmail_IsInTheLanguageOfThePerson()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await CarryAsync(harness, 2);
        await harness.ChangeUserAsync("p1", user => user.Properties["UserLocalizationSettings"] = new JsonObject { ["Culture"] = "ar" });

        // Act
        await StartAsync(harness, new MoodleInvitation { Subject = "Hello", Message = "We moved." });
        await ProcessAsync(harness);

        // Assert
        Assert.StartsWith("<div dir=\"rtl\" ", _sent[0].Email.Html, StringComparison.Ordinal);
        Assert.StartsWith("<div dir=\"ltr\" ", _sent[1].Email.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 1, 60)]
    [InlineData(12, 1, 5)]
    [InlineData(200, 16, 4.8)]
    [InlineData(1200, 100, 5)]
    public void APace_IsKeptInSmallBatches(int perHour, int size, double minutes)
    {
        var pace = MoodleInvitationPace.Of(perHour);

        Assert.Equal(size, pace.PageSize);
        Assert.Equal(minutes, pace.Interval.TotalMinutes, 3);
    }

    [Fact]
    public void WhatSomebodyWrote_IsText_AndNotMarkup()
    {
        // Arrange
        var writer = new MoodleInvitationWriter(HtmlEncoder.Default, new PassThroughStringLocalizer<MoodleInvitationWriter>());

        // Act
        var email = writer.Write(
            new OutreachTemplate { Subject = "Hello", Body = "One <b>line</b>\r\nand another\r\n\r\nNext" },
            new MoodleInvitationReader("<Ada>", "ada&co", MoodleInvitationPassword.Own),
            new MoodleInvitationLinks("https://new.test/Login?a=1&b=2", "https://new.test/ForgotPassword", null));

        // Assert
        Assert.Contains("<p>One &lt;b&gt;line&lt;/b&gt;<br>and another</p><p>Next</p>", email.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("<Ada>", email.Body, StringComparison.Ordinal);
        Assert.Contains("href=\"https://new.test/Login?a=1&amp;b=2\"", email.Body, StringComparison.Ordinal);
        Assert.Contains("Hello <Ada>,\n\nOne <b>line</b>\nand another\n\nNext\n\nYour user name: ada&co", email.TextBody, StringComparison.Ordinal);
        Assert.EndsWith("Choose a new one: https://new.test/ForgotPassword", email.TextBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://new.test/choose", "https://new.test/code", "Choose a password: https://new.test/choose")]
    [InlineData(null, "https://new.test/code", "Sign in with a code: https://new.test/code")]
    [InlineData(null, null, "Sign in: https://new.test/Login")]
    public void APersonWithoutAPassword_IsSentWhereTheyGetIn(string choose, string code, string button)
    {
        var writer = new MoodleInvitationWriter(HtmlEncoder.Default, new PassThroughStringLocalizer<MoodleInvitationWriter>());

        var email = writer.Write(new OutreachTemplate { Body = "Hi" }, new MoodleInvitationReader("Ada", "ada", MoodleInvitationPassword.None), new MoodleInvitationLinks("https://new.test/Login", choose, code));

        Assert.EndsWith(button, email.TextBody, StringComparison.Ordinal);
    }

    private static MoodleSource Move(string id = "move")
        => new() { ItemId = id, SiteKey = "lab" };

    private static async Task CarryAsync(MoodleMoveHarness harness, int count)
    {
        var people = new StubRecordSource { SiteKey = "Moodle/lab" };

        for (var number = 1; number <= count; number++)
        {
            people.AddPerson((number + 2).ToString(System.Globalization.CultureInfo.InvariantCulture), $"p{number}", $"p{number}@lab.test");
        }

        await harness.CarryAsync(MoodleTables.Users, people);
    }

    private static async Task<string> StartAsync(MoodleMoveHarness harness, MoodleInvitation invitation)
    {
        var isStarted = await harness.RunAsync(services => services.GetRequiredService<MoodleInvitationService>().StartAsync(Move(), invitation, "host", TestContext.Current.CancellationToken));

        return isStarted ? (await WavesAsync(harness))[0].ItemId : null;
    }

    private static Task<IReadOnlyList<OutreachRun>> WavesAsync(MoodleMoveHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<MoodleInvitationService>().GetWavesAsync(Move(), TestContext.Current.CancellationToken));

    private static Task<int> ProcessAsync(MoodleMoveHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<OutreachBatchProcessor>().ProcessDueAsync(100, TestContext.Current.CancellationToken));

    private Task<MoodleMoveHarness> CreateAsync()
        => MoodlePeopleTestServices.CreateAsync(
            services =>
            {
                services.AddOutreachEngine();
                services.AddSingleton(HtmlEncoder.Default);
                services.AddSingleton(CreateEmails());
                services.AddSingleton(CreateLinks());
                services.AddSingleton(Mock.Of<ILegacyPasswordService>(passwords => passwords.IsCarried(MoodleHash)));
                services.AddMoodleInvitations();
            },
            createSchema: OutreachIndexSchema.CreateAsync,
            indexProviders: [new OutreachRunIndexProvider(), new OutreachBatchIndexProvider()],
            collections: [OutreachConstants.CollectionName]);

    private ITemplatedEmailSender CreateEmails()
    {
        var emails = new Mock<ITemplatedEmailSender>();

        emails.SetupGet(sender => sender.CanSend).Returns(() => _canSend);
        emails.Setup(sender => sender.SendAsync(It.IsAny<TemplatedEmail>(), It.IsAny<Func<CancellationToken, Task<TemplatedEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (TemplatedEmail email, Func<CancellationToken, Task<TemplatedEmailContent>> build, CancellationToken cancellationToken) =>
            {
                if (_refused.Contains(email.To))
                {
                    return false;
                }

                _sent.Add((email.To, await build(cancellationToken)));

                return true;
            });

        return emails.Object;
    }

    private ISignInLinks CreateLinks()
    {
        var links = new Mock<ISignInLinks>();

        links.Setup(pages => pages.GetSignInUrlAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _signInUrl);
        links.Setup(pages => pages.GetPasswordResetUrlAsync(It.IsAny<CancellationToken>())).ReturnsAsync("https://new.test/ForgotPassword");

        return links.Object;
    }
}
