using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements.Services;

public sealed partial class DefaultContactActivityBatchLoaderTests
{
    [Theory]
    [InlineData(null, 5)]
    [InlineData(3, 3)]
    public async Task ThePreviewSource_ListsWhoTheLoadWouldLoad_APageAtATime_AndStoresNothing(int? limit, int expected)
    {
        // Arrange
        var databasePath = DatabasePath($"outbound-preview-{limit}");
        var connectionString = $"Data Source={databasePath};Pooling=False";
        var store = await CreateStoreAsync(connectionString);

        try
        {
            await using (var seedSession = store.CreateSession())
            {
                for (var index = 1; index <= 5; index++)
                {
                    await SaveContactAsync(seedSession, cellPhoneNumber: $"+1305555010{index}", cellNationalNumber: $"305555010{index}");
                }

                await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            var batch = NewBatch(ActivitySources.Manual, OmnichannelConstants.Channels.Phone);
            batch.Limit = limit;

            await using var session = store.CreateSession();
            var source = CreatePreviewSource(batch, CreateLoader(session, store, connectionString, batch.Source));

            // Act
            var pages = new List<OutboundPreviewPage>();
            string cursor = null;

            do
            {
                var page = await source.GetPageAsync(batch.ItemId, cursor, 2, TestContext.Current.CancellationToken);
                pages.Add(page);
                cursor = page.NextCursor;
            }
            while (cursor is not null && pages.Count < 10);

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            var contacts = pages.SelectMany(page => page.Contacts).ToArray();
            Assert.Equal(expected, contacts.Length);
            Assert.Equal(expected, contacts.Select(contact => contact.Request.Destination).Distinct().Count());
            Assert.All(pages, page => Assert.True(page.Contacts.Count <= 2));
            Assert.All(contacts, contact => Assert.Equal((OutboundNumberCheck.CallSourceKey, null, null), (contact.Request.SourceKey, contact.Request.SubjectId, contact.Request.AttemptKey)));
            Assert.Empty(await ListLoadedActivitiesAsync(store));
            Assert.Equal((0, null), (batch.TotalLoaded, batch.LoadCursor));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Fact]
    public async Task ThePreviewSource_OfADialerLoad_AsksWhatTheDialerAsks()
    {
        // Arrange
        var databasePath = DatabasePath("outbound-preview-dialer");
        var connectionString = $"Data Source={databasePath};Pooling=False";
        var store = await CreateStoreAsync(connectionString);

        try
        {
            await using (var seedSession = store.CreateSession())
            {
                await SaveContactAsync(seedSession, cellPhoneNumber: "+13055550101", cellNationalNumber: "3055550101");
                await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            var batch = NewBatch(ActivitySources.Dialer, OmnichannelConstants.Channels.Phone);
            batch.DialerProfileId = "profile-1";
            var dialer = new Mock<IActivityDialerContributor>();
            dialer
                .Setup(item => item.CreateContactRequestAsync(It.IsAny<OmnichannelActivity>(), "profile-1", It.IsAny<PhoneNumber>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((OmnichannelActivity _, string _, PhoneNumber number, CancellationToken _) => new OutboundContactRequest { SourceKey = "paced", Destination = number, AttemptKey = "dial:1" });

            await using var session = store.CreateSession();
            var source = CreatePreviewSource(batch, CreateLoader(session, store, connectionString, batch.Source), dialer.Object);

            // Act
            var page = await source.GetPageAsync(batch.ItemId, cursor: null, 10, TestContext.Current.CancellationToken);

            // Assert
            var contact = Assert.Single(page.Contacts);
            Assert.Equal(("paced", "+13055550101", null), (contact.Request.SourceKey, contact.Request.Destination.Value, contact.Request.AttemptKey));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePreviewSource_ShowsALoadOnlyToPeopleWhoManageLoads(bool isManager)
    {
        // Arrange
        var batch = NewBatch(ActivitySources.Manual, OmnichannelConstants.Channels.Phone);
        var source = CreatePreviewSource(batch, loader: null, isManager: isManager);

        // Act
        var subject = await source.FindAsync(new ClaimsPrincipal(), batch.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isManager ? "Outreach batch" : null, subject?.Title);
    }

    private static ActivityLoadPreviewSource CreatePreviewSource(
        OmnichannelActivityBatch batch,
        DefaultContactActivityBatchLoader loader,
        IActivityDialerContributor dialer = null,
        bool isManager = true)
    {
        var catalog = new Mock<ICatalog<OmnichannelActivityBatch>>();
        catalog.Setup(item => item.FindByIdAsync(batch.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(batch);

        return new ActivityLoadPreviewSource(
            catalog.Object,
            loader,
            dialer is null ? [] : [dialer],
            Mock.Of<ICatalog<OmnichannelChannelEndpoint>>(),
            new ActivityOutboundRequests(Mock.Of<ICatalog<OmnichannelCampaign>>()),
            new DefaultPhoneNumberService(),
            new FakeAuthorizationService((permission, _) => isManager && permission == OmnichannelConstants.Permissions.ManageActivityBatches),
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<LinkGenerator>(),
            new PassThroughStringLocalizer<ActivityLoadPreviewSource>());
    }
}
