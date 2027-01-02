using CrestApps.Core.Services;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Indexes;
using CrestApps.OrchardCore.Omnichannel.Managements.Migrations;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Tests.Consent;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel;

/// <summary>
/// A person who opts out loses the automated contacts still planned for them, and nothing else.
/// </summary>
public sealed class PlannedContactConsentObserverTests
{
    private const string Number = "+12125550100";
    private const string Contact = "contact";

    [Theory]
    [InlineData("the automated text", ActivitySources.Automatic, ActivityInteractionType.Automated, OmnichannelConstants.Channels.Sms, Number, ActivityStatus.Scheduled, true)]
    [InlineData("a dialer's call to another number of the person", ActivitySources.PowerDial, ActivityInteractionType.Manual, OmnichannelConstants.Channels.Sms, "+12125550199", ActivityStatus.NotStated, true)]
    [InlineData("another channel", ActivitySources.Automatic, ActivityInteractionType.Automated, OmnichannelConstants.Channels.Phone, Number, ActivityStatus.Scheduled, false)]
    [InlineData("an agent's own task", ActivitySources.Manual, ActivityInteractionType.Manual, OmnichannelConstants.Channels.Sms, Number, ActivityStatus.NotStated, false)]
    [InlineData("a callback the person asked for", ActivitySources.Callback, ActivityInteractionType.Automated, OmnichannelConstants.Channels.Sms, Number, ActivityStatus.Scheduled, false)]
    [InlineData("one that is over", ActivitySources.Automatic, ActivityInteractionType.Automated, OmnichannelConstants.Channels.Sms, Number, ActivityStatus.Completed, false)]
    public async Task AStop_CancelsWhatAMachineStillPlans(string _, string source, ActivityInteractionType type, string channel, string destination, ActivityStatus status, bool isCancelled)
    {
        // Arrange
        await using var site = await CreateAsync();
        await SaveAsync(site, new OmnichannelActivity
        {
            ItemId = "activity",
            Source = source,
            InteractionType = type,
            Channel = channel,
            PreferredDestination = destination,
            ContactContentItemId = Contact,
            Status = status,
            CreatedUtc = site.NowUtc.AddDays(-1),
        });

        // Act
        var saved = await ObserveAsync(site, new ConsentChangeNotice { OptedOut = true });

        // Assert
        Assert.Equal(isCancelled ? ActivityStatus.Cancelled : status, saved.Status);
        Assert.Equal(isCancelled ? PlannedContactConsentObserver.ReasonCode : null, saved.TerminalReasonCode);
    }

    [Theory]
    [InlineData(true, ConsentPurposes.Informational)]
    [InlineData(false, null)]
    public async Task AnotherPurposeOrAnOptIn_CancelsNothing(bool optedOut, string purpose)
    {
        // Arrange
        await using var site = await CreateAsync();
        await SaveAsync(site, new OmnichannelActivity
        {
            ItemId = "activity",
            Source = ActivitySources.Automatic,
            InteractionType = ActivityInteractionType.Automated,
            Channel = OmnichannelConstants.Channels.Sms,
            PreferredDestination = Number,
            Status = ActivityStatus.Scheduled,
        });

        // Act
        var saved = await ObserveAsync(site, new ConsentChangeNotice { OptedOut = optedOut, Purpose = purpose });

        // Assert
        Assert.Equal(ActivityStatus.Scheduled, saved.Status);
    }

    private static async Task<ConsentChangeSite> CreateAsync()
    {
        var site = await ConsentChangeSite.CreateAsync();
        site.Store.RegisterIndexes([new OmnichannelActivityIndexProvider()], OmnichannelConstants.CollectionName);
        await site.Store.InitializeCollectionAsync(OmnichannelConstants.CollectionName, TestContext.Current.CancellationToken);
        await site.MigrateAsync(schema => new OmnichannelActivityIndexMigrations(site.Store) { SchemaBuilder = schema }.CreateAsync());

        return site;
    }

    private static Task SaveAsync(ConsentChangeSite site, OmnichannelActivity activity)
        => site.UseAsync(services => services.GetRequiredService<ISession>().SaveAsync(activity, collection: OmnichannelConstants.CollectionName));

    private static async Task<OmnichannelActivity> ObserveAsync(ConsentChangeSite site, ConsentChangeNotice notice)
    {
        notice.Channel = OmnichannelConstants.Channels.Sms;
        notice.Address = Number;
        notice.ContactId = Contact;
        notice.HonoredUtc = site.NowUtc;

        await site.UseAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var manager = new Mock<IOmnichannelActivityManager>();
            manager
                .Setup(item => item.UpdateAsync(It.IsAny<OmnichannelActivity>(), It.IsAny<System.Text.Json.Nodes.JsonNode>(), It.IsAny<CancellationToken>()))
                .Returns((OmnichannelActivity activity, System.Text.Json.Nodes.JsonNode _, CancellationToken _) => new ValueTask(session.SaveAsync(activity, collection: OmnichannelConstants.CollectionName)));

            await new PlannedContactConsentObserver(session, manager.Object, services.GetRequiredService<IClock>()).ConsentChangedAsync(notice, TestContext.Current.CancellationToken);
        });

        return await site.UseAsync(services => services.GetRequiredService<ISession>()
            .Query<OmnichannelActivity, OmnichannelActivityIndex>(collection: OmnichannelConstants.CollectionName)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken));
    }
}
