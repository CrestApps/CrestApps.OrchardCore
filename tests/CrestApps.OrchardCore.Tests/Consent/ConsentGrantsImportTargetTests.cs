using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.ContentTransfer;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Services;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Moq;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Consent;

/// <summary>
/// The import of consents a business already holds: what is usable, what is incomplete and what is refused.
/// </summary>
public sealed class ConsentGrantsImportTargetTests
{
    [Fact]
    public async Task ACompleteRow_IsRecorded_AndImportingTwiceAddsNothing()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);

        // Act
        var first = await ImportAsync(site, Row());
        var second = await ImportAsync(site, Row());
        var grant = Assert.Single(await site.UseAsync(grants => grants.FindAsync("+13055550101")));

        // Assert
        Assert.False(first.Failed);
        Assert.False(second.Failed);
        Assert.Equal(ConsentGrantSources.Import, grant.Source);
        Assert.Equal("owner-1", grant.Evidence.AddedByUserId);
        Assert.Equal([ConsentPurposes.Informational, ConsentPurposes.Marketing], grant.Purposes);
        // Noon at the site, which is five hours behind here.
        Assert.Equal(new DateTime(2026, 3, 31, 17, 0, 0), grant.GivenUtc);
    }

    [Theory]
    [InlineData("Wording")]
    [InlineData("Given")]
    [InlineData("Channel")]
    [InlineData("Kind")]
    [InlineData("Method")]
    public async Task ARowWithoutWhatMakesItProof_IsIncomplete(string column)
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);

        // Act
        var row = await ImportAsync(site, Row((column, string.Empty)));

        // Assert
        Assert.Equal("Incomplete", row.ErrorCategory);
        Assert.Empty(await site.UseAsync(grants => grants.FindAsync("+13055550101")));
    }

    [Fact]
    public async Task APersonWhoSaidStop_StaysStopped_WhateverTheFileSays()
    {
        // Arrange
        await using var site = await ConsentGrantSite.CreateAsync(TestContext.Current.CancellationToken);

        // Act
        var row = await ImportAsync(site, Row(), hasOptedOut: true);

        // Assert
        Assert.Equal("Refused", row.ErrorCategory);
        Assert.Empty(await site.UseAsync(grants => grants.FindAsync("+13055550101")));
    }

    private static async Task<ContentTransferImportRow> ImportAsync(ConsentGrantSite site, ContentTransferImportRow row, bool hasOptedOut = false)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using ISession session = site.Store.CreateSession();

        var consent = new Mock<IConsentService>();
        consent
            .Setup(service => service.GetAsync(It.IsAny<ConsentQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasOptedOut ? ConsentStatus.OptedOutBy("sms") : ConsentStatus.NotOptedOut);

        var timeZone = new Mock<ITimeZone>();
        timeZone.SetupGet(item => item.TimeZoneId).Returns("America/Panama");
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(clock => clock.GetLocalTimeZoneAsync()).ReturnsAsync(timeZone.Object);

        var phoneNumbers = new DefaultPhoneNumberService();
        var target = new ConsentGrantsImportTarget(
            site.CreateService(session),
            consent.Object,
            new ConsentGrantDescriptions(phoneNumbers, new ConsentPurposeNames(new PassThroughStringLocalizer<ConsentPurposeNames>()), new PassThroughStringLocalizer<ConsentGrantDescriptions>()),
            phoneNumbers,
            localClock.Object,
            new PassThroughStringLocalizer<ConsentGrantsImportTarget>());

        await target.ImportAsync(new ContentTransferImportBatch(new ContentTransferEntry { Owner = "owner-1" }, [row]), cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        return row;
    }

    private static ContentTransferImportRow Row(params (string Column, string Value)[] changes)
    {
        var values = new Dictionary<string, string>
        {
            ["Phone"] = "+1 305 555 0101",
            ["Channel"] = "phone",
            ["Kind"] = "expresswritten",
            ["Purposes"] = "marketing; informational",
            ["Given"] = "2026-03-31 12:00",
            ["Wording"] = "You may call me.",
            ["Method"] = "webform",
        };

        foreach (var (column, value) in changes)
        {
            values[column] = value;
        }

        return new ContentTransferImportRow(1, values);
    }
}
