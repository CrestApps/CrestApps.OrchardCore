using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Controllers;
using CrestApps.OrchardCore.Shipping.Indexes;
using CrestApps.OrchardCore.Shipping.Migrations;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Shipping;

/// <summary>
/// A label the carrier sold is recorded whatever happens next, so staff never buy a second: the request is aborted, or the
/// shipment can't be shipped. The shipments are in a real SQLite store.
/// </summary>
public sealed class ShipmentLabelAbortTests : IAsyncLifetime
{
    private const string ShipmentId = "shipment-1";

    private static readonly Address _shipFrom = new() { Name = "Store", AddressLine1 = "1 Main St", City = "Portland", Region = "OR", PostalCode = "97201", Country = "US" };
    private static readonly Address _seattle = new() { Name = "Sam", AddressLine1 = "1 Pike Pl", City = "Seattle", Region = "WA", PostalCode = "98101", Country = "US" };

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-label-abort-{Guid.NewGuid():N}.db");
    private readonly Order _order = new() { ItemId = "order-1", OrderNumber = "261116-LABEL1", Status = OrderStatus.Paid, ShippingAddress = _seattle };
    private readonly SignedTokenService _tokens = SignedLinkDoubles.Tokens();
    private readonly RecordingNotifier _notifier = new();
    private ShipmentResult _shippingRefusal;
    private Exception _shippingFailure;
    private DateTime? _emailSentUtc;
    private Func<Task> _shipping = () => Task.CompletedTask;
    private Func<Task> _saving;
    private readonly ArrivalLock _lock = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new ShipmentIndexProvider()], ShippingConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(ShippingConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);

            await new ShippingMigrations(Mock.Of<IContentDefinitionManager>()) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await new ShipmentStore(session).CreateAsync(new Shipment
            {
                ItemId = ShipmentId,
                OrderId = _order.ItemId,
                Number = 1,
                Status = ShipmentStatus.Pending,
                Lines = [new ShipmentLine { LineId = "line-1", Quantity = 1 }],
            }, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Buy_WhenTheRequestIsAbortedAfterTheCarrierSoldTheLabel_StillRecordsTheLabel()
    {
        // Arrange
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);

        // Act: the request is aborted while the carrier sells the label.
        await using (var session = _store.CreateSession())
        {
            var controller = CreateController(session, carrier, aborted.Token);

            try
            {
                await controller.Buy(ShipmentId, quoted);
            }
            catch (OperationCanceledException)
            {
                // What the request saw doesn't matter: what was recorded does.
            }
        }

        // Assert
        await using var check = _store.CreateSession();
        var shipment = await new ShipmentStore(check).FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken);

        Assert.Equal(1, carrier.Purchases);
        Assert.Equal("https://labels.example.com/1.pdf", shipment.LabelUrl);
        Assert.Equal(ShipmentStatus.Shipped, shipment.Status);
        Assert.Equal("94001", shipment.TrackingNumber);
    }

    /// <summary>
    /// The label and the shipping were saved together, so whatever stopped the shipping (a handler that threw) lost the
    /// label that was paid for, and staff bought a second. When shipping was only refused, the notice was a success.
    /// </summary>
    /// <param name="throws">Whether shipping stops with an error rather than being refused.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Buy_WhenTheShipmentCantBeShipped_KeepsTheLabelAndItsTracking_SaysSo_AndSellsNoSecondLabel(bool throws)
    {
        // Arrange
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);

        _shippingFailure = throws ? new InvalidOperationException("A handler of the shipment failed.") : null;
        _shippingRefusal = throws ? null : ShipmentResult.Fail(ShipmentError.InvalidStatus);

        // Act: the label is bought, and then staff press Buy again on the page they still have open.
        await BuyAsync(carrier, quoted);
        var notices = _notifier.Entries.ToList();
        await BuyAsync(carrier, quoted);

        // Assert
        await using var check = _store.CreateSession();
        var shipment = await new ShipmentStore(check).FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken);

        Assert.Equal(1, carrier.Purchases);
        Assert.Equal("https://labels.example.com/1.pdf", shipment.LabelUrl);
        Assert.Equal((7.5m, "USD"), (shipment.LabelCost, shipment.LabelCurrency));
        Assert.Equal(("USPS", "94001", "https://track.example.com/94001"), (shipment.Carrier, shipment.TrackingNumber, shipment.TrackingUrl));
        Assert.Equal(ShipmentStatus.Pending, shipment.Status);

        var notice = Assert.Single(notices);
        Assert.Equal(NotifyType.Warning, notice.Type);

        using var text = new StringWriter();
        notice.Message.WriteTo(text, HtmlEncoder.Default);
        Assert.Contains("94001", text.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A label the carrier gave no web address for was paid for all the same: it stays on the shipment, with its tracking, staff
    /// are told where to print it, and no second one is sold.
    /// </summary>
    /// <param name="labelUrl">The address the carrier gave, if any.</param>
    [Theory]
    [InlineData("ftp://labels.example.com/1.pdf")]
    [InlineData(null)]
    public async Task Buy_WhenTheLabelHasNoWebLink_KeepsTheLabel_AndSellsNoSecondOne(string labelUrl)
    {
        // Arrange: the shipment can't be marked shipped, so it stays on the page with its label.
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted) { LabelUrl = labelUrl };
        var quoted = await QuoteAsync(carrier);

        _shippingRefusal = ShipmentResult.Fail(ShipmentError.InvalidStatus);

        // Act: staff press Buy again on the page they still have open.
        await BuyAsync(carrier, quoted);
        await BuyAsync(carrier, quoted);

        // Assert
        await using var check = _store.CreateSession();
        var shipment = Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        Assert.Equal(1, carrier.Purchases);
        Assert.Equal((null, 7.5m, "USD"), (shipment.LabelUrl, shipment.LabelCost, shipment.LabelCurrency));
        Assert.Equal(("USPS", "94001"), (shipment.Carrier, shipment.TrackingNumber));
        Assert.Equal(2, _notifier.Entries.Count);
        Assert.All(_notifier.Entries, notice =>
        {
            using var text = new StringWriter();
            notice.Message.WriteTo(text, HtmlEncoder.Default);

            Assert.Equal(NotifyType.Warning, notice.Type);
            Assert.Contains("in the carrier account", text.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("from the shipment", text.ToString(), StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// The buyer is told that the shipment left while it is being shipped. When something fails after that, staff mark it
    /// shipped by hand, and the buyer must not be told a second time.
    /// </summary>
    /// <param name="commitFails">Whether the shipping fails when it is committed, because the shipment changed at that
    /// moment, rather than in a handler.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Buy_WhenShippingFailsAfterTheBuyerWasEmailed_RemembersTheEmail(bool commitFails)
    {
        // Arrange
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);

        _emailSentUtc = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        _shippingFailure = commitFails ? null : new InvalidOperationException("A later handler of the shipment failed.");
        _shipping = commitFails ? ChangeNoteAsync : _shipping;

        // Act
        await BuyAsync(carrier, quoted);

        // Assert
        await using var check = _store.CreateSession();
        var shipment = Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        Assert.Equal(_emailSentUtc, shipment.ShippedEmailSentUtc);
        Assert.Equal((ShipmentStatus.Pending, "https://labels.example.com/1.pdf", "94001"), (shipment.Status, shipment.LabelUrl, shipment.TrackingNumber));
        Assert.Null(shipment.ShippedUtc);
    }

    /// <summary>
    /// EasyPost sends the first tracking update as soon as it sells the label, when the label is saved and its shipment is
    /// being shipped. The update read the shipment before it was shipped and saved that copy after, which took it back to
    /// being packed.
    /// </summary>
    [Fact]
    public async Task Buy_WhileTheCarrierSendsTheFirstTrackingUpdate_KeepsBothTheShippingAndTheUpdate()
    {
        // Arrange: the update arrives while the shipment's handlers run.
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);
        var update = Task.FromResult(false);

        _shipping = () =>
        {
            var arrived = _lock.WaitForRequestAsync("SHIPMENT_LABEL_" + ShipmentId);
            update = Task.Run(ApplyTrackingUpdateAsync, TestContext.Current.CancellationToken);

            return arrived.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        };

        // Act
        await BuyAsync(carrier, quoted);
        var applied = await update;

        // Assert
        await using var check = _store.CreateSession();
        var shipment = Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        Assert.True(applied);
        Assert.Equal((ShipmentStatus.Shipped, "Pre transit"), (shipment.Status, shipment.TrackingStatus));
    }

    /// <summary>
    /// Someone removes the shipment while the carrier sells its label: the label can't be saved, and staff were told to print
    /// it from a shipment that is gone.
    /// </summary>
    [Fact]
    public async Task Buy_WhenTheShipmentIsRemovedMeanwhile_SaysThatTheLabelWasntSaved()
    {
        // Arrange
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);

        carrier.Selling = async () =>
        {
            await using var session = _store.CreateSession();
            var store = new ShipmentStore(session);

            await store.DeleteAsync(await store.FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        };

        // Act
        await BuyAsync(carrier, quoted);

        // Assert
        await using var check = _store.CreateSession();

        Assert.Empty(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        var notice = Assert.Single(_notifier.Entries);
        Assert.Equal(NotifyType.Error, notice.Type);
    }

    /// <summary>
    /// Someone changes the shipment while the carrier sells its label. The label is paid for, so it goes on the shipment as it
    /// is now, with the change.
    /// </summary>
    [Fact]
    public async Task Buy_WhenTheShipmentChangesMeanwhile_KeepsTheLabelAndTheChange()
    {
        // Arrange
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);

        carrier.Selling = ChangeNoteAsync;

        // Act
        await BuyAsync(carrier, quoted);

        // Assert
        await using var check = _store.CreateSession();
        var shipment = Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        Assert.Equal((ShipmentStatus.Shipped, "https://labels.example.com/1.pdf", "94001", "Fragile"), (shipment.Status, shipment.LabelUrl, shipment.TrackingNumber, shipment.Note));
        Assert.Equal(NotifyType.Success, Assert.Single(_notifier.Entries).Type);
    }

    /// <summary>
    /// Someone changes the shipment as its label is being saved, between the read and the commit, which refuses the save. The
    /// label is paid for, so it is saved again on the shipment as it is now, and staff are told to mark it shipped.
    /// </summary>
    [Fact]
    public async Task Buy_WhenTheShipmentChangesAsTheLabelIsSaved_SavesTheLabelAgain()
    {
        // Arrange
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);

        _saving = ChangeNoteAsync;

        // Act
        await BuyAsync(carrier, quoted);

        // Assert
        await using var check = _store.CreateSession();
        var shipment = Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        Assert.Equal((ShipmentStatus.Pending, "https://labels.example.com/1.pdf", "94001", "Fragile"), (shipment.Status, shipment.LabelUrl, shipment.TrackingNumber, shipment.Note));
        Assert.Equal(NotifyType.Warning, Assert.Single(_notifier.Entries).Type);
    }

    /// <summary>
    /// Staff mark a shipment shipped, the buyer is emailed, and the save is refused because someone else changed the shipment.
    /// Staff are told to try again, and the buyer must not be told again.
    /// </summary>
    [Fact]
    public async Task ASaveThatIsRefused_RemembersWhatTheBuyerWasTold()
    {
        // Arrange
        await using var session = _store.CreateSession();
        var store = new ShipmentStore(session);
        var shipment = await store.FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken);

        shipment.Status = ShipmentStatus.Shipped;
        shipment.TrackingNumber = "1Z999";
        shipment.ShippedEmailSentUtc = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        shipment.ShippedEmailTrackingNumber = "1Z999";
        await store.UpdateAsync(shipment, TestContext.Current.CancellationToken);
        await ChangeNoteAsync();

        // Act
        var saved = await new ShipmentSaver(session, _store, NullLogger<ShipmentSaver>.Instance).TrySaveAsync(shipment);

        // Assert
        await using var check = _store.CreateSession();
        var stored = Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        Assert.False(saved);
        Assert.Equal((ShipmentStatus.Pending, "Fragile", null), (stored.Status, stored.Note, stored.TrackingNumber));
        Assert.Equal((shipment.ShippedEmailSentUtc, "1Z999"), (stored.ShippedEmailSentUtc, stored.ShippedEmailTrackingNumber));
    }

    /// <summary>
    /// Someone marks the shipment shipped by hand, and the buyer is told its tracking, while the carrier sells its label. The
    /// label is kept, but the shipment follows the parcel that left.
    /// </summary>
    [Fact]
    public async Task Buy_WhenTheShipmentLeavesMeanwhile_KeepsTheLabelBesideTheTrackingItLeftWith()
    {
        // Arrange
        using var aborted = new CancellationTokenSource();
        var carrier = new AbortingCarrier(aborted);
        var quoted = await QuoteAsync(carrier);

        carrier.Selling = () => EditAsync(shipment =>
        {
            shipment.Status = ShipmentStatus.Shipped;
            shipment.Carrier = "UPS";
            shipment.TrackingNumber = "1Z999";
            shipment.TrackingUrl = "https://track.example.com/1Z999";
        });

        // Act
        await BuyAsync(carrier, quoted);

        // Assert
        await using var check = _store.CreateSession();
        var shipment = Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));

        Assert.Equal((ShipmentStatus.Shipped, "UPS", "1Z999", "https://track.example.com/1Z999"), (shipment.Status, shipment.Carrier, shipment.TrackingNumber, shipment.TrackingUrl));
        Assert.Equal(("https://labels.example.com/1.pdf", 7.5m, "USD"), (shipment.LabelUrl, shipment.LabelCost, shipment.LabelCurrency));

        var notice = Assert.Single(_notifier.Entries);
        Assert.Equal(NotifyType.Warning, notice.Type);

        using var text = new StringWriter();
        notice.Message.WriteTo(text, HtmlEncoder.Default);
        Assert.Contains("94001", text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Mark shipped", text.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Staff mark a waiting shipment shipped while a tracking update for it is handled. The update saved the whole shipment
    /// as it had read it, which took it back to being packed; now it fails, and EasyPost sends it again.
    /// </summary>
    /// <param name="flushed">Whether something, such as a handler's query, makes the session write what changed before the
    /// shipment is saved.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AShipmentShippedByHand_IsNotTakenBackByAnUpdateThatReadItBefore(bool flushed)
    {
        // Arrange
        await using var updating = _store.CreateSession();
        var before = await new ShipmentStore(updating).FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken);

        await using (var shipping = _store.CreateSession())
        {
            var store = new ShipmentStore(shipping);
            var shipment = await store.FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken);

            shipment.Status = ShipmentStatus.Shipped;
            await store.UpdateAsync(shipment, TestContext.Current.CancellationToken);
            await shipping.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        before.TrackingStatus = "In transit";

        if (flushed)
        {
            await updating.FlushAsync(TestContext.Current.CancellationToken);
        }

        await new ShipmentStore(updating).UpdateAsync(before, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<ConcurrencyException>(() => updating.SaveChangesAsync(TestContext.Current.CancellationToken));

        // Assert
        await using var check = _store.CreateSession();
        Assert.Equal(ShipmentStatus.Shipped, (await new ShipmentStore(check).FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken)).Status);
    }

    /// <summary>
    /// YesSql deletes a document whatever its version, so a shipment that left, or got its label, after it was read was removed.
    /// </summary>
    /// <param name="changed">Whether someone changed the shipment after it was read.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AShipmentIsRemoved_OnlyAsItWasRead(bool changed)
    {
        // Arrange
        await using var session = _store.CreateSession();
        var store = new ShipmentStore(session);
        var shipment = await store.FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken);
        var service = new DefaultShipmentService(
            store,
            Mock.Of<IOrderStore>(),
            SiteServiceFactory.Create(new ShippingSettings()),
            [],
            new TestClock(new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc)));

        if (changed)
        {
            await EditAsync(entry => entry.LabelUrl = "https://labels.example.com/1.pdf");
        }

        // Act
        var result = await new ShipmentSaver(session, _store, NullLogger<ShipmentSaver>.Instance).TryDeleteAsync(service, shipment);

        // Assert
        await using var check = _store.CreateSession();

        Assert.Equal(changed ? null : ShipmentError.None, result?.Error);
        Assert.Equal(changed ? 1 : 0, (await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken)).Count);
    }

    /// <summary>
    /// A label was bought, its shipment couldn't be marked shipped, and nobody did it by hand. When the carrier delivers the
    /// parcel, the shipment is shipped and delivered. While a shipment handler still fails, what the carrier said and that the
    /// buyer was emailed are kept, and the update EasyPost sends again finishes it from where it stopped.
    /// </summary>
    /// <param name="commitFails">Whether the first try fails when it is committed rather than in a handler.</param>
    /// <param name="delivering">Whether it is the delivery that fails, once the shipment was shipped.</param>
    /// <param name="reached">How far the first try gets.</param>
    /// <param name="shipped">How many times the shipment is shipped in all.</param>
    [Theory]
    [InlineData(false, false, ShipmentStatus.Pending, 2)]
    [InlineData(true, false, ShipmentStatus.Pending, 2)]
    [InlineData(false, true, ShipmentStatus.Shipped, 1)]
    [InlineData(true, true, ShipmentStatus.Shipped, 1)]
    public async Task AParcelDeliveredBeforeItsShipmentWasMarkedShipped_IsShippedAndDelivered_OnceNothingFails(bool commitFails, bool delivering, ShipmentStatus reached, int shipped)
    {
        // Arrange
        var delivered = JsonNode.Parse("""
            {"description":"tracker.updated","result":{"tracking_code":"94001","status":"delivered","tracking_details":[
              {"datetime":"2026-11-17T08:00:00Z","message":"Label created","status":"pre_transit"},
              {"datetime":"2026-11-18T09:00:00Z","message":"In transit","status":"in_transit"},
              {"datetime":"2026-11-20T11:00:00Z","message":"Delivered","status":"delivered"}]}}
            """) as JsonObject;
        var emailed = new DateTime(2026, 11, 20, 11, 30, 0, DateTimeKind.Utc);
        var failing = true;
        var shippings = 0;
        var left = new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc);

        async Task FailAsync()
        {
            if (failing && commitFails)
            {
                await ChangeNoteAsync();
            }
            else if (failing)
            {
                throw new InvalidOperationException("A handler of the shipment failed.");
            }
        }

        await EditAsync(shipment => shipment.TrackingNumber = "94001");

        async Task<bool> SendAsync()
        {
            await using var session = _store.CreateSession();
            var store = new ShipmentStore(session);
            var service = new Mock<IShipmentService>();
            service.Setup(value => value.ShipAsync(It.IsAny<Shipment>(), null, It.IsAny<CancellationToken>())).Returns(async (Shipment shipment, ShipmentDetails _, CancellationToken token) =>
            {
                shippings++;

                // Told before the handlers run, as webhooks and workflows are.
                Assert.Equal(left, shipment.ShippedUtc);
                shipment.Status = ShipmentStatus.Shipped;
                shipment.ShippedEmailSentUtc ??= emailed;

                if (!delivering)
                {
                    await FailAsync();
                }

                await store.UpdateAsync(shipment, token);

                return ShipmentResult.Success(shipment);
            });
            service.Setup(value => value.DeliverAsync(It.IsAny<Shipment>(), It.IsAny<CancellationToken>())).Returns(async (Shipment shipment, CancellationToken token) =>
            {
                shipment.Status = ShipmentStatus.Delivered;
                await FailAsync();
                await store.UpdateAsync(shipment, token);

                return ShipmentResult.Success(shipment);
            });

            return await CreateUpdater(session, service.Object).TryApplyAndSaveAsync(delivered, TestContext.Current.CancellationToken);
        }

        async Task<Shipment> ReadAsync()
        {
            await using var check = _store.CreateSession();

            return Assert.Single(await new ShipmentStore(check).ListByOrderAsync(_order.ItemId, TestContext.Current.CancellationToken));
        }

        // Act
        var first = await SendAsync();
        var afterFirst = await ReadAsync();

        failing = false;

        var second = await SendAsync();
        var afterSecond = await ReadAsync();

        // Assert
        Assert.Equal((false, true), (first, second));
        Assert.Equal((reached, "Delivered", emailed), (afterFirst.Status, afterFirst.TrackingStatus, afterFirst.ShippedEmailSentUtc));
        Assert.Equal((ShipmentStatus.Delivered, "Delivered", emailed), (afterSecond.Status, afterSecond.TrackingStatus, afterSecond.ShippedEmailSentUtc));
        Assert.Equal(left, afterSecond.ShippedUtc);
        Assert.Equal(shipped, shippings);
    }

    // Someone else edits the shipment.
    private Task ChangeNoteAsync()
        => EditAsync(shipment => shipment.Note = "Fragile");

    private async Task EditAsync(Action<Shipment> edit)
    {
        await using var session = _store.CreateSession();
        var store = new ShipmentStore(session);
        var shipment = await store.FindByIdAsync(ShipmentId, TestContext.Current.CancellationToken);

        edit(shipment);
        await store.UpdateAsync(shipment, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<bool> ApplyTrackingUpdateAsync()
    {
        await using var session = _store.CreateSession();

        return await CreateUpdater(session, Mock.Of<IShipmentService>()).TryApplyAndSaveAsync(JsonNode.Parse("""
            {"description":"tracker.created","result":{"tracking_code":"94001","status":"pre_transit","tracking_details":[
              {"datetime":"2026-11-20T11:59:00Z","message":"Label created","status":"pre_transit"}]}}
            """) as JsonObject, TestContext.Current.CancellationToken);
    }

    private EasyPostTrackingUpdater CreateUpdater(ISession session, IShipmentService shipmentService)
        => new(
            new ShipmentStore(session),
            shipmentService,
            new TestClock(new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc)),
            session,
            _lock,
            new ShipmentSaver(session, _store, NullLogger<ShipmentSaver>.Instance),
            NullLogger<EasyPostTrackingUpdater>.Instance);

    private async Task BuyAsync(AbortingCarrier carrier, ShipmentLabelViewModel quoted)
    {
        await using var session = _store.CreateSession();

        await CreateController(session, carrier, CancellationToken.None).Buy(ShipmentId, quoted);
    }

    private async Task<ShipmentLabelViewModel> QuoteAsync(AbortingCarrier carrier)
    {
        await using var session = _store.CreateSession();
        var result = await CreateController(session, carrier, CancellationToken.None).Rates(ShipmentId, new ShipmentLabelViewModel { Weight = 2m });
        var model = Assert.IsType<ShipmentLabelViewModel>(Assert.IsType<ViewResult>(result).Model);

        model.RateId = model.Rates[0].RateId;

        return model;
    }

    private ShipmentLabelsAdminController CreateController(ISession session, AbortingCarrier carrier, CancellationToken requestAborted)
    {
        var shipments = new ShipmentStore(session);

        // Shipping a shipment saves it through the store, as the shipment service does.
        var shipmentService = new Mock<IShipmentService>();
        shipmentService.Setup(service => service.ShipAsync(It.IsAny<Shipment>(), It.IsAny<ShipmentDetails>(), It.IsAny<CancellationToken>()))
            .Returns(async (Shipment shipment, ShipmentDetails details, CancellationToken cancellationToken) =>
            {
                if (_shippingRefusal is not null)
                {
                    return _shippingRefusal;
                }

                await _shipping();

                shipment.Status = ShipmentStatus.Shipped;
                shipment.Carrier = details.Carrier;
                shipment.TrackingNumber = details.TrackingNumber;
                shipment.ShippedEmailSentUtc = _emailSentUtc;
                await shipments.UpdateAsync(shipment, cancellationToken);

                // A handler fails after the shipment was changed.
                return _shippingFailure is null ? ShipmentResult.Success(shipment) : throw _shippingFailure;
            });

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(_order.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(_order);

        var carriers = new Mock<ICarrierProviderResolver>();
        carriers.Setup(resolver => resolver.GetDefaultAsync()).ReturnsAsync(carrier);

        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var services = new ServiceCollection()
            .AddSingleton(Interrupted(shipments))
            .AddSingleton(shipmentService.Object)
            .AddSingleton(orders.Object)
            .AddSingleton(carriers.Object)
            .AddSingleton(new ShippingOrderRateService(Mock.Of<IShippingRateService>(), Mock.Of<IContentManager>()))
            .AddSingleton(SiteServiceFactory.Create(new ShippingSettings { ShipFrom = _shipFrom, WeightUnit = WeightUnit.Pound }))
            .AddSingleton(authorization.Object)
            .AddSingleton<INotifier>(_notifier)
            .AddSingleton(session)
            .AddSingleton<ILogger<ShipmentLabelRecorder>>(NullLogger<ShipmentLabelRecorder>.Instance)
            .AddSingleton<ILogger<ShipmentSaver>>(NullLogger<ShipmentSaver>.Instance)
            .AddSingleton(_store)
            .AddSingleton<ShipmentSaver>()
            .AddSingleton<ShipmentLabelRecorder>()
            .AddSingleton<IDistributedLock>(_lock)
            .AddSingleton(_tokens)
            .AddSingleton(typeof(IHtmlLocalizer<>), typeof(PassThroughHtmlLocalizer<>))
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .BuildServiceProvider();

        var controller = ActivatorUtilities.CreateInstance<ShipmentLabelsAdminController>(services);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = services,
                RequestAborted = requestAborted,
                User = new ClaimsPrincipal(new ClaimsIdentity("Test")),
            },
        };
        controller.TempData = Mock.Of<ITempDataDictionary>();
        controller.Url = Mock.Of<IUrlHelper>();

        return controller;
    }

    // The store, with what happens elsewhere just before the first save.
    private IShipmentStore Interrupted(ShipmentStore shipments)
    {
        var store = new Mock<IShipmentStore>();
        store.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns((string id, CancellationToken token) => shipments.FindByIdAsync(id, token));
        store.Setup(value => value.UpdateAsync(It.IsAny<Shipment>(), It.IsAny<CancellationToken>())).Returns(async (Shipment shipment, CancellationToken token) =>
        {
            var saving = Interlocked.Exchange(ref _saving, null);

            if (saving is not null)
            {
                await saving();
            }

            await shipments.UpdateAsync(shipment, token);
        });

        return store.Object;
    }

    /// <summary>
    /// The site's lock, which tells when someone asks for a key.
    /// </summary>
    private sealed class ArrivalLock : IDistributedLock
    {
        private readonly LocalLock _inner = new(NullLogger<LocalLock>.Instance);
        private string _awaitedKey;
        private TaskCompletionSource _arrived;

        public Task WaitForRequestAsync(string key)
        {
            _arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _awaitedKey = key;

            return _arrived.Task;
        }

        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => _inner.AcquireLockAsync(key, expiration);

        public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
        {
            if (key == _awaitedKey)
            {
                _arrived.TrySetResult();
            }

            return _inner.TryAcquireLockAsync(key, timeout, expiration);
        }

        public Task<bool> IsLockAcquiredAsync(string key)
            => _inner.IsLockAcquiredAsync(key);
    }

    /// <summary>
    /// A carrier that sells the label and, as it answers, the request is aborted.
    /// </summary>
    private sealed class AbortingCarrier : ICarrierProvider
    {
        private readonly CancellationTokenSource _aborted;
        private int _purchases;

        public AbortingCarrier(CancellationTokenSource aborted)
            => _aborted = aborted;

        public int Purchases
            => _purchases;

        /// <summary>
        /// Gets where a label is printed from, with <c>{0}</c> for its number.
        /// </summary>
        public string LabelUrl { get; init; } = "https://labels.example.com/{0}.pdf";

        /// <summary>
        /// Gets or sets what happens elsewhere while the label is being sold.
        /// </summary>
        public Func<Task> Selling { get; set; } = () => Task.CompletedTask;

        public string Name
            => "TestCarrier";

        public LocalizedString DisplayName
            => new("TestCarrier", "Test carrier");

        public Task<bool> IsEnabledAsync()
            => Task.FromResult(true);

        public Task<CarrierQuote> QuoteAsync(CarrierShipmentRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new CarrierQuote
            {
                QuoteId = "shp_" + request.Reference,
                Rates = [new CarrierRate { RateId = "rate_" + request.Reference, Carrier = "USPS", Service = "Ground", Amount = 7.5m, Currency = "USD" }],
            });

        public async Task<CarrierLabel> BuyLabelAsync(string quoteId, string rateId, CancellationToken cancellationToken = default)
        {
            _purchases++;
            await Selling();
            await _aborted.CancelAsync();

            return new CarrierLabel
            {
                Carrier = "USPS",
                Service = "Ground",
                TrackingNumber = "9400" + _purchases,
                LabelUrl = LabelUrl?.Replace("{0}", _purchases.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal),
                TrackingUrl = "https://track.example.com/9400" + _purchases,
                Amount = 7.5m,
                Currency = "USD",
            };
        }
    }
}
