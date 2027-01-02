using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Grants;
using Moq;

namespace CrestApps.OrchardCore.Tests.Consent;

/// <summary>
/// What a consent needs to be recorded, and that a recorded one never changes: it only ends or is withdrawn.
/// </summary>
public sealed class DefaultConsentGrantServiceTests
{
    private const string Number = "+13055550101";

    [Fact]
    public async Task RecordAsync_KeepsWhoAgreedToWhatInWhichWords()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await site.UseAsync(grants => grants.RecordAsync(Written()));
        var grant = await site.UseAsync(grants => grants.GetAsync(result.Grant.ItemId));

        // Assert
        Assert.True(result.IsNew);
        Assert.Equal(Number, grant.Address);
        Assert.Equal([ConsentPurposes.Marketing], grant.Purposes);
        Assert.Equal([ConsentTechnologies.ArtificialVoice, ConsentTechnologies.AutomatedDialing], grant.Technologies);
        Assert.Equal("You may call me with an AI voice.", grant.Evidence.Text);
        Assert.Equal(ConsentWording.Hash("You may call me with an AI voice."), grant.WordingSha256);
        Assert.Equal(RemoteAddressStorageMode.Encrypted, grant.Evidence.SignUpAddress.Mode);
        Assert.DoesNotContain("203.0.113.7", grant.Evidence.SignUpAddress.Value, StringComparison.Ordinal);
        Assert.Equal(ConsentGrantState.Active, grant.GetState(site.NowUtc));
    }

    [Fact]
    public async Task RecordAsync_TheSameConsentTwice_IsOneRecord()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);
        var first = await site.UseAsync(grants => grants.RecordAsync(Written()));

        // Act
        var second = await site.UseAsync(grants => grants.RecordAsync(Written()));
        var other = await site.UseAsync(grants => grants.RecordAsync(Written(request => request.Seller = "Contoso")));

        // Assert
        Assert.False(second.IsNew);
        Assert.Equal(first.Grant.ItemId, second.Grant.ItemId);
        Assert.True(other.IsNew);
        Assert.Equal(2, (await site.UseAsync(grants => grants.FindAsync(Number))).Count);
    }

    [Theory]
    [InlineData(ConsentGrantProblem.Wording)]
    [InlineData(ConsentGrantProblem.Given)]
    [InlineData(ConsentGrantProblem.GivenInTheFuture)]
    [InlineData(ConsentGrantProblem.Channel)]
    [InlineData(ConsentGrantProblem.Address)]
    [InlineData(ConsentGrantProblem.Purpose)]
    [InlineData(ConsentGrantProblem.Method)]
    [InlineData(ConsentGrantProblem.Basis)]
    [InlineData(ConsentGrantProblem.End)]
    [InlineData(ConsentGrantProblem.EndsBeforeGiven)]
    public async Task RecordAsync_WithSomethingMissing_RecordsNothing_AndSaysWhat(ConsentGrantProblem problem)
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);
        var request = Written(item =>
        {
            switch (problem)
            {
                case ConsentGrantProblem.Wording: item.Wording = " "; break;
                case ConsentGrantProblem.Given: item.GivenUtc = null; break;
                case ConsentGrantProblem.GivenInTheFuture: item.GivenUtc = site.NowUtc.AddHours(1); break;
                case ConsentGrantProblem.Channel: item.Channel = "Fax"; break;
                case ConsentGrantProblem.Address: item.Address = "305 555"; break;
                case ConsentGrantProblem.Purpose: item.Purposes = []; break;
                case ConsentGrantProblem.Method: item.Method = null; break;
                case ConsentGrantProblem.Basis: item.Kind = ConsentGrantKind.Implied; break;
                case ConsentGrantProblem.End: item.Kind = ConsentGrantKind.Implied; item.Basis = ConsentBases.Purchase; break;
                default: item.EndsUtc = item.GivenUtc; break;
            }
        });

        // Act
        var result = await site.UseAsync(grants => grants.RecordAsync(request));

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal([problem], result.Problems);
        Assert.Equal(0, (await site.UseAsync(grants => grants.PageAsync(new ConsentGrantQuery()))).Count);
    }

    [Fact]
    public async Task AnImpliedConsent_TakesTheEndTheLawGivesIt_AndEndsThen()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);
        var given = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var source = new Mock<IConsentTermSource>();
        source.Setup(item => item.GetEndAsync(It.IsAny<ConsentGrantRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(given.AddMonths(3));
        site.Terms.Add(source.Object);

        // Act
        var result = await site.UseAsync(grants => grants.RecordAsync(Implied(given)));

        // Assert
        Assert.Equal(given.AddMonths(3), result.Grant.EndsUtc);
        Assert.Equal(ConsentGrantState.Active, result.Grant.GetState(given.AddMonths(3).AddSeconds(-1)));
        Assert.Equal(ConsentGrantState.Ended, result.Grant.GetState(given.AddMonths(3)));
        Assert.Empty(result.Grant.Technologies);
    }

    [Fact]
    public async Task RevokeAsync_EndsItOnce_AndRecordingItAgainDoesNotBringItBack()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);
        var id = (await site.UseAsync(grants => grants.RecordAsync(Written()))).Grant.ItemId;

        // Act
        var first = await site.UseAsync(grants => grants.RevokeAsync(id, "asked on a call", "user-1"));
        site.NowUtc = site.NowUtc.AddDays(1);
        var second = await site.UseAsync(grants => grants.RevokeAsync(id, "again", "user-2"));
        var again = await site.UseAsync(grants => grants.RecordAsync(Written()));

        // Assert
        Assert.True(first);
        Assert.False(second);
        Assert.Equal("asked on a call", again.Grant.RevocationReason);
        Assert.Equal(ConsentGrantState.Revoked, again.Grant.GetState(site.NowUtc));
    }

    [Fact]
    public async Task ListAsync_FiltersByAddressChannelAndState()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);
        await site.UseAsync(grants => grants.RecordAsync(Written()));
        await site.UseAsync(grants => grants.RecordAsync(Written(request => request.EndsUtc = request.GivenUtc.Value.AddDays(1))));
        await site.UseAsync(grants => grants.RecordAsync(Written(request => { request.Channel = ConsentChannels.Email; request.Address = "Sam@Example.com"; })));
        var ended = Written(request => { request.Seller = "Contoso"; request.EndsUtc = request.GivenUtc.Value.AddDays(1); });
        await site.UseAsync(grants => grants.RecordAsync(ended));

        // Act
        var byAddress = await site.UseAsync(grants => grants.PageAsync(new ConsentGrantQuery { Address = " sam@example.com" }));
        var calls = await site.UseAsync(grants => grants.PageAsync(new ConsentGrantQuery { Channel = ConsentChannels.Phone }));
        var over = await site.UseAsync(grants => grants.PageAsync(new ConsentGrantQuery { State = ConsentGrantState.Ended }));
        var active = await site.UseAsync(grants => grants.PageAsync(new ConsentGrantQuery { State = ConsentGrantState.Active, Take = 1 }));

        // Assert
        Assert.Equal([1, 2, 1, 2], [byAddress.Count, calls.Count, over.Count, active.Count]);
        Assert.Single(active.Grants);
    }

    internal static ConsentGrantRequest Written(Action<ConsentGrantRequest> change = null)
    {
        var request = new ConsentGrantRequest
        {
            Channel = ConsentChannels.Phone,
            Address = Number,
            Kind = ConsentGrantKind.ExpressWritten,
            Purposes = [ConsentPurposes.Marketing],
            Technologies = [ConsentTechnologies.AutomatedDialing, ConsentTechnologies.ArtificialVoice],
            Method = ConsentGrantMethods.WebForm,
            Wording = "You may call me with an AI voice.",
            GivenUtc = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc),
            NetworkAddress = "203.0.113.7",
        };

        change?.Invoke(request);

        return request;
    }

    internal static ConsentGrantRequest Implied(DateTime givenUtc, string basis = ConsentBases.Purchase)
        => new()
        {
            Channel = ConsentChannels.Phone,
            Address = Number,
            Kind = ConsentGrantKind.Implied,
            Basis = basis,
            Purposes = [ConsentPurposes.Marketing],
            GivenUtc = givenUtc,
        };
}
