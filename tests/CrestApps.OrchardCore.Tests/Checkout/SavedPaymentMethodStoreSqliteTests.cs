using CrestApps.Core;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout.BankDebits.Models;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Migrations;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The kept payment methods are found by owner and by the provider's reference, so they run through a real YesSql store:
/// a card kept twice must stay one record, and one owner must never see or remove another's card.
/// </summary>
public sealed class SavedPaymentMethodStoreSqliteTests
{
    private static readonly DateTime _now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly PartyRef _user1 = new(PartyKinds.User, "user-1");
    private static readonly PartyRef _user2 = new(PartyKinds.User, "user-2");
    private static readonly PartyRef _account1 = new(PartyKinds.Account, "user-1");

    [Fact]
    public async Task SaveAsync_TheFirstCard_BecomesTheDefault_AndTheSecondDoesNot()
    {
        await RunAsync(async (store, session) =>
        {
            // Act
            var first = await store.SaveAsync(_user1, CreateMethod("pm_1"), "session-1", cancellationToken: TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.True(first.IsDefault);
            Assert.False(second.IsDefault);
            Assert.Equal("session-1", first.SourceSessionId);

            var listed = await store.ListAsync(_user1, TestContext.Current.CancellationToken);

            Assert.Equal(["pm_1", "pm_2"], listed.Select(method => method.PaymentMethod.PaymentMethodReference));
        });
    }

    [Fact]
    public async Task SaveAsync_TheSameCardAgain_UpdatesItInsteadOfAddingASecond()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var first = await store.SaveAsync(_user1, CreateMethod("pm_1", expirationYear: 2027), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var again = await store.SaveAsync(_user1, CreateMethod("pm_1", expirationYear: 2031), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(first.ItemId, again.ItemId);

            var only = Assert.Single(await store.ListAsync(_user1, TestContext.Current.CancellationToken));

            Assert.Equal(2031, only.PaymentMethod.ExpirationYear);
        });
    }

    [Fact]
    public async Task ASuspendedDefault_StaysTheDefault_AndNoOtherIsChargedInstead()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var suspended = CreateMethod("bank-1");
            var first = await store.SaveAsync(_user1, CreateMethod("bank-1"), cancellationToken: TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            suspended.IsSuspended = true;

            // Act
            await store.SaveAsync(_user1, suspended, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            var kept = await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal((first.ItemId, true, true), (kept.ItemId, kept.IsDefault, kept.PaymentMethod.IsSuspended));

            // The owner picks another, and the suspended one can't be picked.
            Assert.True(await store.SetDefaultAsync(_user1, second.ItemId, TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            Assert.False(await store.SetDefaultAsync(_user1, first.ItemId, TestContext.Current.CancellationToken));
            Assert.Equal(second.ItemId, (await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken)).ItemId);
        });
    }

    // The marked default expired, so the newest one is charged. When that one is suspended, its charge waits.
    [Fact]
    public async Task ASuspendedMethodThatWouldBeChargedInsteadOfAnExpiredDefault_IsNotPassedOver()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var suspended = CreateMethod("bank-1");

            suspended.IsSuspended = true;

            await store.SaveAsync(_user1, CreateMethod("pm_expired", expirationYear: 2025), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user1, CreateMethod("pm_older"), cancellationToken: TestContext.Current.CancellationToken);
            var newest = await store.SaveAsync(_user1, suspended, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var chosen = await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(newest.ItemId, chosen.ItemId);
        });
    }

    // The bank corrected the account, and what its owner signed for the old numbers doesn't count for the new ones.
    [Theory]
    [InlineData(BankAccountStatus.Verified)]
    [InlineData(BankAccountStatus.Unverified)]
    public async Task ACorrectedBankAccount_GetsANewPaymentMethod_ThatIsStillTheDefault(BankAccountStatus status)
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var account = new BankAccount { ItemId = "bank-1", Owner = _account1, Status = BankAccountStatus.Verified };
            var siteService = new Mock<ISiteService>();
            var observer = new BankPaymentMethodObserver(new BankPaymentMethods(store), siteService.Object);

            account.Put(new BankPaymentAccount { Owner = _account1 });
            siteService.Setup(entry => entry.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings());

            await observer.OnChangedAsync(new BankAccountChange { Account = account, Kinds = [BankAccountChangeKind.StatusChanged] }, TestContext.Current.CancellationToken);
            await store.SaveAsync(_account1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            var before = await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);
            var oldId = before.ItemId;

            // Act
            account.Status = status;
            account.Corrections.Add(new BankAccountCorrection { NumbersChanged = true, IsFromBank = true });
            await observer.OnChangedAsync(new BankAccountChange { Account = account, Kinds = [BankAccountChangeKind.NumberChanged, BankAccountChangeKind.StatusChanged] }, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            var meanwhile = await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);
            var newId = meanwhile.ItemId;

            // Assert
            Assert.Equal(("bank-1", true, status != BankAccountStatus.Verified), (meanwhile.PaymentMethod.PaymentMethodReference, meanwhile.IsDefault, meanwhile.PaymentMethod.IsSuspended));
            Assert.NotEqual(oldId, newId);
            Assert.NotNull(meanwhile.RenewedUtc);
            Assert.Null(await store.FindByIdAsync(oldId, TestContext.Current.CancellationToken));

            account.Status = BankAccountStatus.Verified;
            await observer.OnChangedAsync(new BankAccountChange { Account = account, Kinds = [BankAccountChangeKind.StatusChanged] }, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            var after = await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);

            Assert.Equal((newId, true, false), (after.ItemId, after.IsDefault, after.PaymentMethod.IsSuspended));
            Assert.Single(await store.ListAsync(_account1, TestContext.Current.CancellationToken), method => method.IsDefault);
        });
    }

    [Fact]
    public async Task ListByProviderAsync_PagesThroughTheMethodsOfOneProvider_WhoeverTheyBelongTo()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var other = CreateMethod("pm_other");

            other.ProviderKey = "other";

            await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user1, other, cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user2, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_account1, CreateMethod("pm_3"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            var providerKey = CreateMethod("pm_1").ProviderKey;

            // Act
            var first = await store.ListByProviderAsync(providerKey, 1, 2, TestContext.Current.CancellationToken);
            var second = await store.ListByProviderAsync(providerKey, 2, 2, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(["pm_1", "pm_2"], first.Select(method => method.PaymentMethod.PaymentMethodReference));
            Assert.Equal(["pm_3"], second.Select(method => method.PaymentMethod.PaymentMethodReference));
        });
    }

    [Fact]
    public async Task RemovingTheDefault_PicksOneThatCanBeChargedNow()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: the suspended one is the newest.
            var suspended = CreateMethod("bank-3");

            suspended.IsSuspended = true;

            var first = await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user1, suspended, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            Assert.True(await store.RemoveAsync(_user1, first.ItemId, TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            var kept = await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken);

            Assert.Equal((second.ItemId, true), (kept.ItemId, kept.IsDefault));
        });
    }

    [Fact]
    public async Task Lookups_NeverReachAnotherOwnersCard()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var theirs = await store.SaveAsync(_user2, CreateMethod("pm_theirs"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var found = await store.FindAsync(_user1, theirs.ItemId, TestContext.Current.CancellationToken);
            var removed = await store.RemoveAsync(_user1, theirs.ItemId, TestContext.Current.CancellationToken);
            var madeDefault = await store.SetDefaultAsync(_user1, theirs.ItemId, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Null(found);
            Assert.False(removed);
            Assert.False(madeDefault);
            Assert.Empty(await store.ListAsync(_user1, TestContext.Current.CancellationToken));
            Assert.Single(await store.ListAsync(_user2, TestContext.Current.CancellationToken));
            Assert.NotNull(await store.FindAsync(_user2, theirs.ItemId, TestContext.Current.CancellationToken));
        });
    }

    [Fact]
    public async Task SetDefaultAsync_MovesTheDefaultToTheChosenCard()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var changed = await store.SetDefaultAsync(_user1, second.ItemId, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.True(changed);

            var listed = await store.ListAsync(_user1, TestContext.Current.CancellationToken);

            Assert.Equal(second.ItemId, listed[0].ItemId);
            Assert.Single(listed, method => method.IsDefault);
            Assert.Equal(second.ItemId, (await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken)).ItemId);
        });
    }

    [Fact]
    public async Task RemoveAsync_TheDefaultCard_MakesTheRemainingOneTheDefault()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var first = await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var removed = await store.RemoveAsync(_user1, first.ItemId, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.True(removed);

            var only = Assert.Single(await store.ListAsync(_user1, TestContext.Current.CancellationToken));

            Assert.Equal(second.ItemId, only.ItemId);
            Assert.True(only.IsDefault);
        });
    }

    [Fact]
    public async Task GetDefaultAsync_SkipsAnExpiredDefault()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            await store.SaveAsync(_user1, CreateMethod("pm_expired", expirationYear: 2025), cancellationToken: TestContext.Current.CancellationToken);
            var current = await store.SaveAsync(_user1, CreateMethod("pm_current", expirationYear: 2030), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var chosen = await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(current.ItemId, chosen.ItemId);
        });
    }

    [Fact]
    public async Task RemoveAllAsync_ForgetsOnlyThatOwnersCards()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user2, CreateMethod("pm_3"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var removed = await store.RemoveAllAsync(_user1, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(2, removed);
            Assert.Empty(await store.ListAsync(_user1, TestContext.Current.CancellationToken));
            Assert.Single(await store.ListAsync(_user2, TestContext.Current.CancellationToken));
        });
    }

    [Fact]
    public async Task MarkChargedAsync_RecordsWhenTheCardWasLastCharged()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var method = await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            await store.MarkChargedAsync(method.ItemId, _now.AddDays(3), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(_now.AddDays(3), (await store.FindByIdAsync(method.ItemId, TestContext.Current.CancellationToken)).LastChargedUtc);
        });
    }

    [Fact]
    public async Task Lookups_KeepAnAccountsMethodsApartFromAUserWithTheSameId()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: an account whose id happens to equal a user's.
            var accounts = await store.SaveAsync(_account1, CreateMethod("pm_account"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user1, CreateMethod("pm_user"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var listed = await store.ListAsync(_account1, TestContext.Current.CancellationToken);
            var foundAsUser = await store.FindAsync(_user1, accounts.ItemId, TestContext.Current.CancellationToken);
            var removedAsUser = await store.RemoveAsync(_user1, accounts.ItemId, TestContext.Current.CancellationToken);

            // Assert
            var only = Assert.Single(listed);
            Assert.Equal("pm_account", only.PaymentMethod.PaymentMethodReference);
            Assert.Equal(_account1, only.Owner);
            Assert.True(only.IsDefault);
            Assert.Null(foundAsUser);
            Assert.False(removedAsUser);
            Assert.Equal("pm_user", (await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken)).PaymentMethod.PaymentMethodReference);
        });
    }

    [Fact]
    public async Task Lookups_ReadAMethodKeptBeforeOwnersHadAKind_AsAUsers()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: a document as it was stored before owners had a kind.
            var legacy = await SaveLegacyAsync(session, "pm_legacy");

            // Act
            var listed = await store.ListAsync(_user1, TestContext.Current.CancellationToken);
            var asAccount = await store.ListAsync(_account1, TestContext.Current.CancellationToken);
            var again = await store.SaveAsync(_user1, CreateMethod("pm_legacy"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert: the user's lookups find it, an account with the same id does not, and keeping it again updates it.
            Assert.Equal(legacy.ItemId, Assert.Single(listed).ItemId);
            Assert.Empty(asAccount);
            Assert.Equal(legacy.ItemId, again.ItemId);
            Assert.Equal(PartyKinds.User, again.OwnerKind);
        });
    }

    [Fact]
    public async Task OwnerStep_CutShort_GoesOnWhereItStopped_UntilEveryMethodHasAKind()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: more methods than one run handles, kept before owners had a kind, and one an account kept since.
            for (var i = 0; i < CustomerPaymentMethodOwnerStep.BatchSize + 3; i++)
            {
                await SaveLegacyAsync(session, $"pm_{i}", commit: false);
            }

            await store.SaveAsync(_account1, CreateMethod("pm_account"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            var document = new ResumableStepsDocument();
            var steps = CheckoutMigrationTestHelper.Steps(document);
            await steps.RequestAsync(CustomerPaymentMethodOwnerStep.StepName);

            // Act 1: a run that fails after part of its work, as when the site stops; nothing of it is saved.
            await using (var stopped = session.Store.CreateSession())
            {
                await steps.RunPendingAsync([new FailingStep(new CustomerPaymentMethodOwnerStep(stopped))], NullLogger.Instance, TestContext.Current.CancellationToken);
                await stopped.CancelAsync();
            }

            // Assert 1: the step is still asked for.
            Assert.Contains(CustomerPaymentMethodOwnerStep.StepName, document.Pending.Keys);
            Assert.Equal(CustomerPaymentMethodOwnerStep.BatchSize + 3, await CountWithoutKindAsync(session.Store));

            // Act 2: the next runs, a batch each.
            await RunStepInItsOwnSessionAsync(steps, session.Store);
            var left = await CountWithoutKindAsync(session.Store);
            var pendingBetween = document.Pending.ContainsKey(CustomerPaymentMethodOwnerStep.StepName);
            await RunStepInItsOwnSessionAsync(steps, session.Store);

            // Assert 2
            Assert.Equal(3, left);
            Assert.True(pendingBetween);
            Assert.Empty(document.Pending);
            Assert.Equal(0, await CountWithoutKindAsync(session.Store));
            Assert.Equal(CustomerPaymentMethodOwnerStep.BatchSize + 3, await session.QueryIndex<CustomerPaymentMethodIndex>(index => index.OwnerKind == PartyKinds.User).CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(_account1, Assert.Single(await store.ListAsync(_account1, TestContext.Current.CancellationToken)).Owner);
        });
    }

    [Fact]
    public async Task GetDefaultAsync_NeverReturnsAMethodOfTheProvidersOtherMode()
    {
        await RunAsync(async (_, session) =>
        {
            // Arrange: a card kept while the site was tested, then the site goes live.
            var mode = new FakeModeProvider { Mode = GatewayMode.Testing };
            await using var store = CreateMethodStore(session, modes: mode);
            var test = await store.SaveAsync(_account1, CreateMethod("pm_test", GatewayMode.Testing), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            Assert.True(test.IsDefault);

            // Act
            mode.Mode = GatewayMode.Live;
            var none = await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);
            var live = await store.SaveAsync(_account1, CreateMethod("pm_live", GatewayMode.Live), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_account1, CreateMethod("pm_live_2", GatewayMode.Live), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert: the first live card is the live default, the test card stays the test mode's, and can't become the live one.
            Assert.Null(none);
            Assert.Equal(live.ItemId, (await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken)).ItemId);
            Assert.Equal([live.ItemId, test.ItemId], (await store.ListAsync(_account1, TestContext.Current.CancellationToken)).Where(method => method.IsDefault).Select(method => method.ItemId));
            Assert.False(await store.SetDefaultAsync(_account1, test.ItemId, TestContext.Current.CancellationToken));

            // Act and assert: when the default is removed, the other live card follows, then none.
            Assert.True(await store.RemoveAsync(_account1, live.ItemId, TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            Assert.Equal([second.ItemId, test.ItemId], (await store.ListAsync(_account1, TestContext.Current.CancellationToken)).Where(method => method.IsDefault).Select(method => method.ItemId));
            Assert.True(await store.RemoveAsync(_account1, second.ItemId, TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            Assert.Null(await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken));
            Assert.Equal(test.ItemId, Assert.Single(await store.ListAsync(_account1, TestContext.Current.CancellationToken)).ItemId);
        });
    }

    [Fact]
    public async Task GetDefaultAsync_StillReturnsAMethodWithNoKnownMode()
    {
        await RunAsync(async (_, session) =>
        {
            // Arrange: kept before modes were recorded.
            await using var store = CreateMethodStore(session, modes: new FakeModeProvider { Mode = GatewayMode.Live });
            var kept = await store.SaveAsync(_user1, CreateMethod("pm_old"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act and assert
            Assert.Equal(kept.ItemId, (await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken)).ItemId);
        });
    }

    [Fact]
    public async Task TryingTestKeys_NeverChangesTheLiveDefault()
    {
        await RunAsync(async (_, session) =>
        {
            // Arrange: a live site whose account picked its second card.
            var mode = new FakeModeProvider { Mode = GatewayMode.Live };
            await using var store = CreateMethodStore(session, modes: mode);
            await store.SaveAsync(_account1, CreateMethod("pm_live_1", GatewayMode.Live), cancellationToken: TestContext.Current.CancellationToken);
            var picked = await store.SaveAsync(_account1, CreateMethod("pm_live_2", GatewayMode.Live), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(await store.SetDefaultAsync(_account1, picked.ItemId, TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act: test keys are tried, two test cards are kept and the second is made the default; then the site is live again.
            mode.Mode = GatewayMode.Testing;
            var firstTest = await store.SaveAsync(_account1, CreateMethod("pm_test_1", GatewayMode.Testing), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            var defaultWhileTested = await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);
            var secondTest = await store.SaveAsync(_account1, CreateMethod("pm_test_2", GatewayMode.Testing), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(await store.SetDefaultAsync(_account1, secondTest.ItemId, TestContext.Current.CancellationToken));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            var pickedWhileTested = await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);
            mode.Mode = GatewayMode.Live;
            var defaultWhenLive = await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);
            await store.RemoveAsync(_account1, secondTest.ItemId, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert: each mode keeps a default of its own, whatever happens in the other.
            Assert.Equal(firstTest.ItemId, defaultWhileTested.ItemId);
            Assert.Equal(secondTest.ItemId, pickedWhileTested.ItemId);
            Assert.Equal(picked.ItemId, defaultWhenLive.ItemId);
            Assert.Equal(picked.ItemId, (await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken)).ItemId);
            Assert.Equal(
                [picked.ItemId, firstTest.ItemId],
                (await store.ListAsync(_account1, TestContext.Current.CancellationToken)).Where(method => method.IsDefault).Select(method => method.ItemId));
        });
    }

    [Theory]
    [InlineData(false, true, "pm_live_1")]
    [InlineData(true, true, "pm_old")]
    [InlineData(false, false, "pm_old")]
    public async Task ADefaultWithNoKnownMode_GivesWayToTheFirstCardKnownToWork_UnlessSomeonePickedIt(bool picked, bool providerHasModes, string expected)
    {
        await RunAsync(async (_, session) =>
        {
            // Arrange: a card kept before modes were recorded, which may be a test card.
            var modes = providerHasModes ? new ICheckoutGatewayModeProvider[] { new FakeModeProvider { Mode = GatewayMode.Live } } : [];
            await using var store = CreateMethodStore(session, modes: modes);
            var old = await store.SaveAsync(_account1, CreateMethod("pm_old"), cancellationToken: TestContext.Current.CancellationToken);

            if (picked)
            {
                Assert.True(await store.SetDefaultAsync(_account1, old.ItemId, TestContext.Current.CancellationToken));
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act: two cards known to be live are added.
            foreach (var reference in new[] { "pm_live_1", "pm_live_2" })
            {
                await store.SaveAsync(_account1, CreateMethod(reference, GatewayMode.Live), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            // Assert
            Assert.Equal(expected, (await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken)).PaymentMethod.PaymentMethodReference);
        });
    }

    [Fact]
    public async Task ACardWhoseModeBecomesKnown_IsNoLongerTheDefaultOfTheOtherMode()
    {
        await RunAsync(async (_, session) =>
        {
            // Arrange: the live default, and a card kept before modes were recorded.
            var mode = new FakeModeProvider { Mode = GatewayMode.Live };
            await using var store = CreateMethodStore(session, modes: mode);
            await store.SaveAsync(_account1, CreateMethod("pm_old"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_account1, CreateMethod("pm_live", GatewayMode.Live), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act: the old card is kept again, now known to be a test card.
            await store.SaveAsync(_account1, CreateMethod("pm_old", GatewayMode.Testing), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal("pm_live", (await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken)).PaymentMethod.PaymentMethodReference);
            mode.Mode = GatewayMode.Testing;
            Assert.Equal("pm_old", (await store.GetDefaultAsync(_account1, TestContext.Current.CancellationToken)).PaymentMethod.PaymentMethodReference);
        });
    }

    [Fact]
    public async Task TwoAdminsPickingAtOnce_LeaveOneDefault()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: three cards, and two admins whose pages read them before either picks one.
            var ids = await SaveThreeAsync(store, session);
            var distributedLock = new LocalLock(NullLogger<LocalLock>.Instance);
            await using var firstSession = session.Store.CreateSession();
            await using var secondSession = session.Store.CreateSession();
            await using var first = CreateMethodStore(firstSession, distributedLock);
            await using var second = CreateMethodStore(secondSession, distributedLock);
            await first.ListAsync(_account1, TestContext.Current.CancellationToken);
            await second.ListAsync(_account1, TestContext.Current.CancellationToken);

            // Act: the second one starts before the first is saved.
            Assert.True(await first.SetDefaultAsync(_account1, ids[1], TestContext.Current.CancellationToken));
            var waiting = second.SetDefaultAsync(_account1, ids[2], TestContext.Current.CancellationToken);
            await Task.Delay(200, TestContext.Current.CancellationToken);
            var waited = !waiting.IsCompleted;
            await firstSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            await first.DisposeAsync();
            Assert.True(await waiting);
            await secondSession.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert: the later choice is the only default.
            Assert.True(waited);
            Assert.Equal([ids[2]], await ReadDefaultsAsync(session.Store));
        });
    }

    [Fact]
    public async Task MarkChargedAsync_KeepsADefaultPickedWhileTheCardWasCharged()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: the charge read the default, and an admin picks another one before it is done.
            var ids = await SaveThreeAsync(store, session);
            await using var chargeSession = session.Store.CreateSession();
            await using var charging = CreateMethodStore(chargeSession);
            var charged = await charging.GetDefaultAsync(_account1, TestContext.Current.CancellationToken);
            await using (var adminSession = session.Store.CreateSession())
            {
                await using var admin = CreateMethodStore(adminSession);
                Assert.True(await admin.SetDefaultAsync(_account1, ids[1], TestContext.Current.CancellationToken));
                await adminSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            // Act
            await charging.MarkChargedAsync(charged.ItemId, _now.AddDays(3), TestContext.Current.CancellationToken);
            await chargeSession.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(ids[0], charged.ItemId);
            Assert.Equal([ids[1]], await ReadDefaultsAsync(session.Store));
        });
    }

    [Fact]
    public async Task OwnerStep_NeverUndoesAChoiceMadeWhileItRan()
    {
        await RunAsync(async (_, session) =>
        {
            // Arrange: a card kept before owners had a kind, which the step read and its user made the default meanwhile.
            var legacy = await SaveLegacyAsync(session, "pm_legacy");
            await using (var stepSession = session.Store.CreateSession())
            {
                await new CustomerPaymentMethodOwnerStep(stepSession).RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken);

                await using (var userSession = session.Store.CreateSession())
                {
                    await using var store = CreateMethodStore(userSession);
                    Assert.True(await store.SetDefaultAsync(_user1, legacy.ItemId, TestContext.Current.CancellationToken));
                    await userSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                // Act and assert: the step's batch is refused instead of putting back what it read.
                await Assert.ThrowsAsync<ConcurrencyException>(() => stepSession.SaveChangesAsync(TestContext.Current.CancellationToken));
            }

            Assert.Equal([legacy.ItemId], await ReadDefaultsAsync(session.Store, _user1));
        });
    }

    [Fact]
    public async Task SaveAsync_RemembersWhoAddedTheMethodFirst()
    {
        await RunAsync(async (store, session) =>
        {
            // Act: an admin adds the account's card, and another one adds the same card again.
            await store.SaveAsync(_account1, CreateMethod("pm_1"), addedById: "admin-1", cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            await store.SaveAsync(_account1, CreateMethod("pm_1"), addedById: "admin-2", cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert: it is the account's, and names the first.
            var kept = Assert.Single(await store.ListAsync(_account1, TestContext.Current.CancellationToken));
            Assert.Equal("admin-1", kept.AddedById);
            Assert.Equal(_now.Date, kept.CreatedUtc.Date);
        });
    }

    [Fact]
    public async Task UpdateFrom2Async_AddsTheOwnerKindToAnExistingTable()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-saved-cards-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        try
        {
            // Arrange: the table as version 2 created it, without the owner's kind, holding a user's method.
            store.RegisterIndexes([new CustomerPaymentMethodIndexProvider()]);
            await store.InitializeAsync(TestContext.Current.CancellationToken);

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
                var schemaBuilder = new SchemaBuilder(store.Configuration, transaction);
                await schemaBuilder.CreateMapIndexTableAsync<CustomerPaymentMethodIndex>(table => table
                    .Column<string>("ItemId", column => column.WithLength(26))
                    .Column<string>("OwnerId", column => column.WithLength(64))
                    .Column<string>("ProviderKey", column => column.WithLength(64))
                    .Column<string>("PaymentMethodReference", column => column.WithLength(255))
                    .Column<bool>("IsDefault")
                    .Column<DateTime>("CreatedUtc"));

                // Act
                var steps = new ResumableStepsDocument();
                var version = await CheckoutMigrationTestHelper.Create(schemaBuilder, steps).UpdateFrom2Async();
                await transaction.CommitAsync(TestContext.Current.CancellationToken);

                Assert.Equal(3, version);
                Assert.Contains(CustomerPaymentMethodOwnerStep.StepName, steps.Pending.Keys);
            }

            // Assert: a method kept now records its owner's kind, and is found by it.
            await using (var session = store.CreateSession())
            {
                await using var paymentMethods = CreateMethodStore(session);
                await paymentMethods.SaveAsync(_account1, CreateMethod("pm_account"), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);

                Assert.Single(await paymentMethods.ListAsync(_account1, TestContext.Current.CancellationToken));
                Assert.Empty(await paymentMethods.ListAsync(_user1, TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    private static async Task<string[]> SaveThreeAsync(SavedPaymentMethodStore store, ISession session)
    {
        var ids = new List<string>();

        foreach (var reference in new[] { "pm_1", "pm_2", "pm_3" })
        {
            ids.Add((await store.SaveAsync(_account1, CreateMethod(reference), cancellationToken: TestContext.Current.CancellationToken)).ItemId);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        await store.DisposeAsync();

        return [.. ids];
    }

    // The defaults as they are stored, read in a session of its own.
    private static async Task<string[]> ReadDefaultsAsync(IStore store, PartyRef? owner = null)
    {
        await using var session = store.CreateSession();
        await using var methods = CreateMethodStore(session);

        return [.. (await methods.ListAsync(owner ?? _account1, TestContext.Current.CancellationToken)).Where(method => method.IsDefault).Select(method => method.ItemId)];
    }

    // Saves a method as it was stored before owners had a kind: a user's id and no kind.
    private static async Task<CustomerPaymentMethod> SaveLegacyAsync(ISession session, string reference, bool commit = true)
    {
        var method = new CustomerPaymentMethod
        {
            ItemId = global::OrchardCore.IdGenerator.GenerateId(),
            OwnerId = "user-1",
            PaymentMethod = CreateMethod(reference),
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };

        await session.SaveAsync(method, cancellationToken: TestContext.Current.CancellationToken);

        if (commit)
        {
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return method;
    }

    // Runs the pending steps once, as the background task does each minute.
    private static async Task RunStepAsync(ResumableSteps steps, ISession session)
    {
        await steps.RunPendingAsync([new CustomerPaymentMethodOwnerStep(session)], NullLogger.Instance, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // The background task gives every run a scope, and so a session, of its own.
    private static async Task RunStepInItsOwnSessionAsync(ResumableSteps steps, IStore store)
    {
        await using var session = store.CreateSession();

        await RunStepAsync(steps, session);
    }

    // Counts in a session of its own, so no read transaction stays open while the next run writes.
    private static async Task<int> CountWithoutKindAsync(IStore store)
    {
        await using var session = store.CreateSession();

        return await session.QueryIndex<CustomerPaymentMethodIndex>(index => index.OwnerKind == null).CountAsync(TestContext.Current.CancellationToken);
    }

    private static SavedPaymentMethod CreateMethod(string reference, GatewayMode mode)
    {
        var method = CreateMethod(reference);
        method.GatewayMode = mode;

        return method;
    }

    private static SavedPaymentMethod CreateMethod(string reference, int expirationYear = 2030)
        => new()
        {
            ProviderKey = "test",
            CustomerReference = "cus_1",
            PaymentMethodReference = reference,
            Brand = "visa",
            Last4 = "4242",
            ExpirationMonth = 12,
            ExpirationYear = expirationYear,
        };

    private static async Task RunAsync(Func<SavedPaymentMethodStore, ISession, Task> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-saved-cards-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            await using var session = store.CreateSession();
            await using var paymentMethods = CreateMethodStore(session);

            await test(paymentMethods, session);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    // Each card is kept a moment after the one before, so "newest first" has an order to follow.
    private static SavedPaymentMethodStore CreateMethodStore(ISession session, IDistributedLock distributedLock = null, IClock clock = null, params ICheckoutGatewayModeProvider[] modes)
        => new(
            session,
            clock ?? new SteppingClock(new TestClock(_now)),
            modes,
            distributedLock ?? new LocalLock(NullLogger<LocalLock>.Instance),
            NullLogger<SavedPaymentMethodStore>.Instance);

    private static async Task<IStore> CreateStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));
        store.RegisterIndexes([new CustomerPaymentMethodIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var schemaBuilder = new SchemaBuilder(store.Configuration, transaction);
        var migration = CheckoutMigrationTestHelper.Create(schemaBuilder);
        await migration.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }

    private sealed class FakeModeProvider : ICheckoutGatewayModeProvider
    {
        public string Key => "test";

        public GatewayMode Mode { get; set; }
    }

    // Does its work, then fails before it is saved.
    private sealed class FailingStep : IResumableStep
    {
        private readonly IResumableStep _step;

        public FailingStep(IResumableStep step)
            => _step = step;

        public string Name => _step.Name;

        public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        {
            await _step.RunAsync(context, cancellationToken);

            throw new InvalidOperationException("The site stopped.");
        }
    }

    private sealed class SteppingClock : IClock
    {
        private readonly TestClock _clock;
        private int _ticks;

        public SteppingClock(TestClock clock)
            => _clock = clock;

        public DateTime UtcNow
            => _clock.UtcNow.AddSeconds(_ticks++);

        public ITimeZone GetTimeZone(string timeZoneId)
            => _clock.GetTimeZone(timeZoneId);

        public ITimeZone[] GetTimeZones()
            => _clock.GetTimeZones();

        public ITimeZone GetSystemTimeZone()
            => _clock.GetSystemTimeZone();

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
            => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);
    }
}