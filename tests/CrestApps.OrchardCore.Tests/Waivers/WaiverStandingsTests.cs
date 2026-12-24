using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;

namespace CrestApps.OrchardCore.Tests.Waivers;

/// <summary>
/// Where a person stands with a waiver document: a signature counts until it is withdrawn, its re-sign interval passes
/// (days, months, or the next season in the site's time zone) or a newer version asks everyone to sign again; a small
/// change published without asking keeps earlier signatures counting.
/// </summary>
public sealed class WaiverStandingsTests
{
    private const string NewYork = "America/New_York";

    private static readonly DateTime _now = new(2026, 11, 2, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NoSignature_OrOnlyAWithdrawnOne_IsNotSigned()
    {
        // Arrange
        var document = Document();
        var withdrawn = Signature(document, 1, _now.AddDays(-3));
        withdrawn.WithdrawnUtc = _now.AddDays(-1);

        // Act
        var none = WaiverStandings.Evaluate(document, [], _now, NewYork);
        var onlyWithdrawn = WaiverStandings.Evaluate(document, [withdrawn], _now, NewYork);

        // Assert
        Assert.Equal(WaiverStandingState.NotSigned, none.State);
        Assert.Null(none.Signature);
        Assert.Equal(WaiverStandingState.NotSigned, onlyWithdrawn.State);
    }

    [Fact]
    public void ANewVersionThatAsksEveryoneToSignAgain_MakesAnOlderSignatureNotCount_ButASmallChangeDoesNot()
    {
        // Arrange
        var document = Document();
        var signature = Signature(document, 1, _now.AddDays(-10));

        // Act
        WaiverDocumentVersions.Publish(document, "<p>Typo fixed.</p>", requiresResign: false, "Typo", _now.AddDays(-5), "admin");
        var afterSmallChange = WaiverStandings.Evaluate(document, [signature], _now, NewYork);

        WaiverDocumentVersions.Publish(document, "<p>New terms.</p>", requiresResign: true, "Terms", _now.AddDays(-1), "admin");
        var afterNewTerms = WaiverStandings.Evaluate(document, [signature], _now, NewYork);

        // Assert
        Assert.Equal(WaiverStandingState.Signed, afterSmallChange.State);
        Assert.Equal(WaiverStandingState.SignAgain, afterNewTerms.State);
        Assert.Equal(WaiverSignAgainReason.NewVersion, afterNewTerms.SignAgainReason);
        Assert.Equal(3, WaiverStandings.GetMinimumVersion(document));
    }

    [Fact]
    public void AMonthsInterval_CountsASignatureForThatManyMonths()
    {
        // Arrange
        var document = Document(interval: new WaiverResignInterval { Kind = WaiverResignIntervalKind.Months, Value = 12 });
        var recent = Signature(document, 1, _now.AddMonths(-11));
        var old = Signature(document, 1, _now.AddMonths(-13));

        // Act
        var recentStanding = WaiverStandings.Evaluate(document, [recent], _now, NewYork);
        var oldStanding = WaiverStandings.Evaluate(document, [old], _now, NewYork);

        // Assert
        Assert.Equal(WaiverStandingState.Signed, recentStanding.State);
        Assert.Equal(recent.SignedUtc.AddMonths(12), recentStanding.ValidUntilUtc);
        Assert.Equal(WaiverStandingState.SignAgain, oldStanding.State);
        Assert.Equal(WaiverSignAgainReason.IntervalPassed, oldStanding.SignAgainReason);
    }

    [Fact]
    public void TheLatestSignatureCounts_WhenAnOlderOneHasExpired()
    {
        // Arrange
        var document = Document(interval: new WaiverResignInterval { Kind = WaiverResignIntervalKind.Days, Value = 30 });
        var old = Signature(document, 1, _now.AddDays(-40));
        var renewed = Signature(document, 1, _now.AddDays(-2));

        // Act
        var standing = WaiverStandings.Evaluate(document, [old, renewed], _now, NewYork);

        // Assert
        Assert.True(standing.IsSigned);
        Assert.Same(renewed, standing.Signature);
    }

    [Fact]
    public void ASeason_EndsAtMidnightOfItsStartDay_InTheSiteTimeZone()
    {
        // Arrange (seasons start on September 1 in New York, 04:00 UTC in summer time)
        var interval = new WaiverResignInterval { Kind = WaiverResignIntervalKind.Season, SeasonStartMonth = 9, SeasonStartDay = 1 };

        // Act
        var beforeTheSeason = WaiverStandings.GetValidUntilUtc(interval, new DateTime(2026, 8, 20, 15, 0, 0, DateTimeKind.Utc), NewYork);
        var onItsFirstDay = WaiverStandings.GetValidUntilUtc(interval, new DateTime(2026, 9, 1, 14, 0, 0, DateTimeKind.Utc), NewYork);

        // Late on August 31 in New York is already September 1 in UTC: the signature is still of the old season.
        var lastEvening = WaiverStandings.GetValidUntilUtc(interval, new DateTime(2026, 9, 1, 2, 0, 0, DateTimeKind.Utc), NewYork);

        // Assert
        Assert.Equal(new DateTime(2026, 9, 1, 4, 0, 0, DateTimeKind.Utc), beforeTheSeason);
        Assert.Equal(new DateTime(2027, 9, 1, 4, 0, 0, DateTimeKind.Utc), onItsFirstDay);
        Assert.Equal(new DateTime(2026, 9, 1, 4, 0, 0, DateTimeKind.Utc), lastEvening);
        Assert.False(WaiverStandings.IsValidSeasonStart(2, 29));
        Assert.True(WaiverStandings.IsValidSeasonStart(2, 28));
    }

    [Fact]
    public void NeverInterval_CountsUntilANewVersion()
    {
        // Arrange
        var document = Document();
        var signature = Signature(document, 1, _now.AddYears(-5));

        // Act
        var standing = WaiverStandings.Evaluate(document, [signature], _now, NewYork);

        // Assert
        Assert.True(standing.IsSigned);
        Assert.Null(standing.ValidUntilUtc);
    }

    [Fact]
    public void Publishing_TheSameTextAgain_AddsNoVersion_AndTheFirstVersionAlwaysAsksForSignatures()
    {
        // Arrange
        var document = new WaiverDocument { ItemId = "doc" };

        // Act
        var first = WaiverDocumentVersions.Publish(document, "<p>Terms</p>", requiresResign: false, null, _now, "admin");
        var same = WaiverDocumentVersions.Publish(document, " <p>Terms</p> ", requiresResign: true, null, _now, "admin");
        var empty = WaiverDocumentVersions.Publish(document, "  ", requiresResign: true, null, _now, "admin");

        // Assert
        Assert.Equal(1, first.Number);
        Assert.True(first.RequiresResign);
        Assert.Null(same);
        Assert.Null(empty);
        Assert.Single(document.Versions);
    }

    [Fact]
    public void TheSignLink_CarriesThePersonTheDocumentsAndTheReturnAddress()
    {
        // Act
        var forDependent = WaiverLinks.Sign(new PartyRef("Dependent", "abc"), ["d1", "d2"], "/register?step=2");
        var forMyself = WaiverLinks.Sign(default);

        // Assert
        Assert.Equal("~/waivers/sign?for=Dependent%3Aabc&documents=d1%2Cd2&returnUrl=%2Fregister%3Fstep%3D2", forDependent);
        Assert.Equal("~/waivers/sign", forMyself);
    }

    private static WaiverDocument Document(WaiverResignInterval interval = null)
    {
        var document = new WaiverDocument
        {
            ItemId = "liability",
            Name = "Liability waiver",
            ResignInterval = interval ?? new WaiverResignInterval(),
        };

        WaiverDocumentVersions.Publish(document, "<p>Version 1</p>", requiresResign: true, null, _now.AddYears(-6), "admin");

        return document;
    }

    private static WaiverSignature Signature(WaiverDocument document, int version, DateTime signedUtc)
        => new()
        {
            ItemId = Guid.NewGuid().ToString("N"),
            DocumentId = document.ItemId,
            VersionNumber = version,
            SignedFor = new PartyRef(PartyKinds.User, "u1"),
            SignedForName = "Jane Doe",
            SignerUserId = "u1",
            SignerName = "Jane Doe",
            Method = WaiverSignatureMethods.Typed,
            SignedUtc = signedUtc,
        };
}
