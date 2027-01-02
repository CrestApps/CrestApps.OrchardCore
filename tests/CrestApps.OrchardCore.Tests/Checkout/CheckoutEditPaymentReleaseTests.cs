using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Controllers;
using CrestApps.OrchardCore.Checkout.Core.Api;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Checkout.ViewModels;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// SEC-C1 commit 2 (round 5): an edit of a checkout sets aside the payment begun for the old total, and the checkout's
/// lock (the one a payment is begun under) is held from that release until the edit is committed, on the MVC page and
/// on the API routes alike. Before, the lock was let go right after the release, so a payment begun in parallel, before
/// the edit was saved, was made for the old total. Which posts are edits is decided from the persisted step and the
/// layout, and a payment-step submit counts as an edit only when it changed what the checkout costs.
/// </summary>
public sealed class CheckoutEditPaymentReleaseTests
{
    private const string SessionId = "session-1";
    private const string ProviderKey = "card";

    [Theory]
    [InlineData(false, CheckoutConstants.PaymentStepKey, CheckoutConstants.PaymentStepKey, "", true)]
    [InlineData(false, CheckoutConstants.PaymentStepKey, null, "", true)]
    [InlineData(false, CheckoutConstants.PaymentStepKey, CheckoutConstants.PaymentStepKey, CheckoutConstants.FormActions.Update, false)]
    [InlineData(false, CheckoutConstants.PaymentStepKey, CheckoutConstants.PaymentStepKey, CheckoutConstants.FormActions.ApplyCoupon, false)]
    [InlineData(false, "details", CheckoutConstants.PaymentStepKey, "", false)]
    [InlineData(false, CheckoutConstants.PaymentStepKey, "details", "", false)]
    [InlineData(true, CheckoutConstants.PaymentStepKey, CheckoutConstants.PaymentStepKey, "", false)]
    public void MayOnlyConfirmPayment_ComesFromThePersistedStepAndTheLayout(bool onePage, string currentStep, string postedStep, string postedAction, bool expected)
    {
        // Arrange: the buyer saved the details step; the payment step is saved only once the checkout completes.
        var session = NewSession(currentStep);

        // Act
        var result = CheckoutController.MayOnlyConfirmPayment(session, onePage, postedStep, postedAction);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task APaymentStepSubmitThatOnlyConfirmsThePayment_KeepsIt_AndCommitsBeforeCompleting()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession(CheckoutConstants.PaymentStepKey));

        var edit = new FakePaymentEdit(CheckoutPaymentReleaseResult.PaymentInProgress);
        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.TryCompleteAsync(SessionId, It.IsAny<CancellationToken>()))
            .Callback(() => Assert.Equal(1, edit.CommitCalls))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Completed });

        var controller = OnePageCheckoutPaymentReleaseTests.CreateController(sessions, FakePaymentEdit.Releaser(edit), new Mock<IDisplayManager<CheckoutFlow>>().Object, CheckoutLayout.Steps, engine.Object);

        // Act
        await controller.DisplayPost(new CheckoutViewModel { SessionId = SessionId, Step = CheckoutConstants.PaymentStepKey });

        // Assert
        Assert.Equal(0, edit.ReleaseCalls);
        Assert.Equal(1, edit.CommitCalls);
        engine.Verify(value => value.TryCompleteAsync(SessionId, It.IsAny<CancellationToken>()), Times.Once());
    }

    /// <summary>
    /// The order bump updates on the payment step without a button of its own when scripts are off: ticking it and
    /// paying changes the total in the same submit, which is an edit.
    /// </summary>
    [Fact]
    public async Task APaymentStepSubmitThatChangesTheTotal_WhileThePaymentStands_SavesNothing()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession(CheckoutConstants.PaymentStepKey));

        var edit = new FakePaymentEdit(CheckoutPaymentReleaseResult.PaymentInProgress);
        var engine = new Mock<ICheckoutEngine>();
        var controller = OnePageCheckoutPaymentReleaseTests.CreateController(sessions, FakePaymentEdit.Releaser(edit), AddsToTheTotal().Object, CheckoutLayout.Steps, engine.Object);

        // Act
        var result = await controller.DisplayPost(new CheckoutViewModel { SessionId = SessionId, Step = CheckoutConstants.PaymentStepKey });

        // Assert
        Assert.IsType<RedirectToRouteResult>(result);
        Assert.Equal(1, edit.ReleaseCalls);
        Assert.Equal(0, edit.CommitCalls);
        Assert.Equal(0, sessions.SaveCount);
        engine.Verify(value => value.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task APaymentStepSubmitThatChangesTheTotal_SetsThePaymentAside_ThenSaves()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession(CheckoutConstants.PaymentStepKey));

        var edit = new FakePaymentEdit(CheckoutPaymentReleaseResult.Released);
        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.TryCompleteAsync(SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending });

        var controller = OnePageCheckoutPaymentReleaseTests.CreateController(sessions, FakePaymentEdit.Releaser(edit), AddsToTheTotal().Object, CheckoutLayout.Steps, engine.Object);

        // Act
        await controller.DisplayPost(new CheckoutViewModel { SessionId = SessionId, Step = CheckoutConstants.PaymentStepKey });

        // Assert: what was canceled at the provider is saved on its own, so an edit that can't be saved doesn't undo it.
        Assert.Equal(1, edit.ReleaseCalls);
        Assert.True(edit.ReleaseSaved);
        Assert.Equal(1, edit.CommitCalls);
        Assert.Equal(1, sessions.SaveCount);
    }

    /// <summary>
    /// Issue 1798, item 3: a buyer who closes the page while the provider cancels their payment ends the request. The payment
    /// is canceled by then, so that is saved whatever becomes of the request and of the edit.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePaymentSetAside_IsSaved_WhenTheBuyerLeavesWhileTheProviderCancelsIt(bool anotherIsOpen)
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession("details"));

        using var request = new CancellationTokenSource();
        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var (releaser, attempts, session) = CreateReleaserCore(sessions, locks, cancelSucceeds: true, whenCanceled: request.Cancel);
        var saves = 0;

        if (anotherIsOpen)
        {
            await attempts.CreateAsync(new PaymentAttempt { ItemId = "attempt-2", SessionId = SessionId, ProviderKey = ProviderKey, ObligationId = "recurring", State = PaymentAttemptState.Pending, ProviderReference = "pi_2" }, TestContext.Current.CancellationToken);
        }

        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                saves++;

                return Task.CompletedTask;
            });

        // Act: the edit itself is lost with the request.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => InvokeFilterAsync(sessions, releaser, () => Task.FromResult(Results.Ok()), request));

        // Assert
        Assert.Equal(1, saves);
        Assert.All(await attempts.GetBySessionAsync(SessionId, TestContext.Current.CancellationToken), attempt => Assert.True(attempt.IsSuperseded));
    }

    /// <summary>
    /// The race: a payment begun between the release and the save was made for the old total. While the page applies the
    /// edit, the checkout's lock is held, so a begin can't get in; it is let go once the edit is committed.
    /// </summary>
    [Fact]
    public async Task ThePage_HoldsTheCheckoutsLock_FromTheReleaseUntilTheEditIsCommitted()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession("details"));

        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var (releaser, attempts, _) = CreateReleaser(sessions, locks, cancelSucceeds: true);
        bool? beginGotIn = null;

        var displayManager = new Mock<IDisplayManager<CheckoutFlow>>();
        displayManager
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<CheckoutFlow>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(async () =>
            {
                beginGotIn = await TryBeginAsync(locks);

                return (IShape)null;
            });

        var controller = OnePageCheckoutPaymentReleaseTests.CreateController(sessions, releaser, displayManager.Object, CheckoutLayout.Steps);

        // Act
        await controller.DisplayPost(new CheckoutViewModel { SessionId = SessionId, Step = "details" });

        // Assert
        Assert.False(beginGotIn);
        Assert.True(Assert.Single(await attempts.GetBySessionAsync(SessionId, TestContext.Current.CancellationToken)).IsSuperseded);
        Assert.True(await TryBeginAsync(locks));
    }

    /// <summary>
    /// Issue 1798, item 3, on the page: an edit that failed took with it the only record that the payment was canceled at
    /// its provider. It is committed before the edit is applied, under the lock, and the edit is made on the checkout as it
    /// is read after that commit.
    /// </summary>
    [Fact]
    public async Task ThePage_SavesThePaymentItSetAside_BeforeItAppliesTheEdit()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession("details"));

        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var (releaser, attempts, session) = CreateReleaser(sessions, locks, cancelSucceeds: true);
        var reread = NewSession("details");
        var savedUnderTheLock = false;

        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                savedUnderTheLock = await locks.IsLockAcquiredAsync(CheckoutConstants.SessionLockPrefix + SessionId) &&
                    Assert.Single(await attempts.GetBySessionAsync(SessionId, TestContext.Current.CancellationToken)).IsSuperseded;
                sessions.Seed(reread);
            });

        var displayManager = new Mock<IDisplayManager<CheckoutFlow>>();
        CheckoutFlow edited = null;
        displayManager
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<CheckoutFlow>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback((CheckoutFlow flow, IUpdateModel _, bool _, string _, string _) => edited = flow)
            .ThrowsAsync(new InvalidOperationException("The shipping provider is down."));

        var controller = OnePageCheckoutPaymentReleaseTests.CreateController(sessions, releaser, displayManager.Object, CheckoutLayout.Steps);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.DisplayPost(new CheckoutViewModel { SessionId = SessionId, Step = "details" }));

        // Assert
        Assert.True(savedUnderTheLock);
        Assert.Same(reread, edited.Session);
        Assert.True(await TryBeginAsync(locks));
    }

    /// <summary>
    /// Round 6: the page took the checkout's lock before it knew the checkout was the caller's, so anyone who knew a
    /// checkout's id could keep its lock busy and make the owner's payment wait, then fail. A checkout that isn't the
    /// caller's is refused from a read without the lock now: the lock is never asked for.
    /// </summary>
    [Fact]
    public async Task APostForACheckoutThatIsNotTheCallers_NeverAsksForTheLock()
    {
        // Arrange: the caller owns no such checkout.
        var locks = new Mock<IDistributedLock>();
        var (releaser, _, _) = CreateReleaserCore(new InMemoryCheckoutSessionStore(), locks.Object, cancelSucceeds: true);
        var controller = OnePageCheckoutPaymentReleaseTests.CreateController(new InMemoryCheckoutSessionStore(), releaser, new Mock<IDisplayManager<CheckoutFlow>>().Object, CheckoutLayout.Steps);

        // Act
        var result = await controller.DisplayPost(new CheckoutViewModel { SessionId = SessionId, Step = "details" });

        // Assert
        Assert.IsType<NotFoundResult>(result);
        locks.Verify(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()), Times.Never());
    }

    [Fact]
    public async Task AnApiChangeForACheckoutThatIsNotTheCallers_NeverAsksForTheLock()
    {
        // Arrange
        var locks = new Mock<IDistributedLock>();
        var sessions = new InMemoryCheckoutSessionStore();
        var (releaser, _, _) = CreateReleaserCore(sessions, locks.Object, cancelSucceeds: true);
        var edited = false;

        // Act
        await InvokeFilterAsync(sessions, releaser, () =>
        {
            edited = true;

            return Task.FromResult<IResult>(Results.NotFound());
        });

        // Assert
        Assert.True(edited);
        locks.Verify(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()), Times.Never());
    }

    /// <summary>
    /// Round 5 review: a post that failed validation let go of the lock with the payment it set aside not saved yet, so a
    /// begin in that moment still found it live. It is saved before the lock is let go, on either layout.
    /// </summary>
    [Theory]
    [InlineData(CheckoutLayout.Steps)]
    [InlineData(CheckoutLayout.OnePage)]
    public async Task APostThatFailsValidation_SavesThePaymentItSetAside_BeforeLettingGoOfTheLock(CheckoutLayout layout)
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession("details"));

        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var (releaser, attempts, session) = CreateReleaser(sessions, locks, cancelSucceeds: true);
        bool? lockedAtCommit = null;

        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(async () => lockedAtCommit = await locks.IsLockAcquiredAsync(CheckoutConstants.SessionLockPrefix + SessionId));

        var displayManager = new Mock<IDisplayManager<CheckoutFlow>>();
        displayManager
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<CheckoutFlow>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback((CheckoutFlow _, IUpdateModel updater, bool _, string _, string _) => updater.ModelState.AddModelError("Email", "Enter an email address."))
            .ReturnsAsync((IShape)null);

        var controller = OnePageCheckoutPaymentReleaseTests.CreateController(sessions, releaser, displayManager.Object, layout);

        // Act
        var result = await controller.DisplayPost(new CheckoutViewModel { SessionId = SessionId, Step = "details" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(lockedAtCommit);
        Assert.True(Assert.Single(await attempts.GetBySessionAsync(SessionId, TestContext.Current.CancellationToken)).IsSuperseded);
        Assert.True(await TryBeginAsync(locks));
    }

    [Fact]
    public async Task TheApiFilter_HoldsTheCheckoutsLock_UntilTheEditIsCommitted()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession("details"));

        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var (releaser, attempts, session) = CreateReleaser(sessions, locks, cancelSucceeds: true);
        bool? beginGotIn = null;
        bool? lockedAtCommit = null;

        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(async () => lockedAtCommit = await locks.IsLockAcquiredAsync(CheckoutConstants.SessionLockPrefix + SessionId));

        // Act
        var result = await InvokeFilterAsync(sessions, releaser, async () =>
        {
            beginGotIn = await TryBeginAsync(locks);

            return Results.Ok();
        });

        // Assert
        Assert.False(result is IStatusCodeHttpResult { StatusCode: 409 });
        Assert.False(beginGotIn);
        Assert.True(lockedAtCommit);
        Assert.True(Assert.Single(await attempts.GetBySessionAsync(SessionId, TestContext.Current.CancellationToken)).IsSuperseded);
        Assert.True(await TryBeginAsync(locks));
    }

    /// <summary>
    /// The plan's "an edit while the provider refuses to cancel answers 409", through the real release service.
    /// </summary>
    [Fact]
    public async Task TheApiFilter_WhenTheProviderRefusesToCancel_Answers409_AndSkipsTheEdit()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        sessions.Seed(NewSession("details"));

        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var (releaser, attempts, _) = CreateReleaser(sessions, locks, cancelSucceeds: false);
        var edited = false;

        // Act
        var result = await InvokeFilterAsync(sessions, releaser, () =>
        {
            edited = true;

            return Task.FromResult<IResult>(Results.Ok());
        });

        // Assert
        Assert.False(edited);
        Assert.Equal(409, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.False(Assert.Single(await attempts.GetBySessionAsync(SessionId, TestContext.Current.CancellationToken)).IsSuperseded);
        Assert.True(await TryBeginAsync(locks));
    }

    [Fact]
    public async Task TheApiFilter_ForACheckoutThatIsNotTheCallers_TouchesNothing()
    {
        // Arrange
        var sessions = new InMemoryCheckoutSessionStore();
        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var (releaser, attempts, _) = CreateReleaser(sessions, locks, cancelSucceeds: true);
        var edited = false;

        // Act
        await InvokeFilterAsync(sessions, releaser, () =>
        {
            edited = true;

            return Task.FromResult<IResult>(Results.NotFound());
        });

        // Assert
        Assert.True(edited);
        Assert.False(Assert.Single(await attempts.GetBySessionAsync(SessionId, TestContext.Current.CancellationToken)).IsSuperseded);
        Assert.True(await TryBeginAsync(locks));
    }

    // Tries to take the lock as a payment begin does, without waiting long.
    private static async Task<bool> TryBeginAsync(LocalLock locks)
    {
        var (locker, locked) = await locks.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + SessionId, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(10));

        if (locked)
        {
            await locker.DisposeAsync();
        }

        return locked;
    }

    private static async Task<object> InvokeFilterAsync(InMemoryCheckoutSessionStore sessions, ICheckoutPaymentReleaseService releaser, Func<Task<IResult>> edit, CancellationTokenSource request = null)
    {
        var httpContext = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<ICheckoutSessionStore>(sessions)
                .AddSingleton(releaser)
                .AddSingleton(Mock.Of<ISession>())
                .BuildServiceProvider(),
            RequestAborted = request?.Token ?? CancellationToken.None,
        };
        httpContext.Request.RouteValues[ReleaseLivePaymentEndpointFilter.RouteValueName] = SessionId;

        return await new ReleaseLivePaymentEndpointFilter().InvokeAsync(
            new DefaultEndpointFilterInvocationContext(httpContext),
            async _ => await edit());
    }

    private static (CheckoutPaymentReleaseService Releaser, InMemoryPaymentAttemptStore Attempts, Mock<ISession> Session) CreateReleaser(InMemoryCheckoutSessionStore sessions, LocalLock locks, bool cancelSucceeds)
        => CreateReleaserCore(sessions, locks, cancelSucceeds);

    private static (CheckoutPaymentReleaseService Releaser, InMemoryPaymentAttemptStore Attempts, Mock<ISession> Session) CreateReleaserCore(InMemoryCheckoutSessionStore sessions, IDistributedLock locks, bool cancelSucceeds, Action whenCanceled = null)
    {
        var attempts = new InMemoryPaymentAttemptStore();

        attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = "attempt-1",
            SessionId = SessionId,
            ProviderKey = ProviderKey,
            ObligationId = CheckoutObligations.OneTime,
            ExpectedAmount = 30m,
            Currency = "USD",
            State = PaymentAttemptState.Pending,
            ProviderReference = "pi_1",
        }).AsTask().GetAwaiter().GetResult();

        var provider = new Mock<ICheckoutPaymentProvider>();
        provider.SetupGet(value => value.Key).Returns(ProviderKey);
        provider.SetupGet(value => value.Capabilities).Returns(new PaymentProviderCapabilities { SupportsOneTimePayments = true });
        provider.Setup(value => value.VerifyAsync(It.IsAny<VerifyPaymentContext>(), It.IsAny<CancellationToken>()))
            .Returns((VerifyPaymentContext _, CancellationToken cancellationToken) => cancellationToken.IsCancellationRequested
                ? Task.FromCanceled<PaymentVerificationResult>(cancellationToken)
                : Task.FromResult(new PaymentVerificationResult { Status = PaymentStatus.Unknown }));
        provider.Setup(value => value.CancelAsync(It.IsAny<CancelPaymentContext>(), It.IsAny<CancellationToken>()))
            .Callback(() => whenCanceled?.Invoke())
            .ReturnsAsync(cancelSucceeds ? PaymentCancelResult.Success() : PaymentCancelResult.Failure("processing"));

        var resolver = new Mock<ICheckoutPaymentProviderResolver>();
        resolver.Setup(value => value.GetProvider(ProviderKey)).Returns(provider.Object);

        var session = new Mock<ISession>();

        return (new CheckoutPaymentReleaseService(sessions, attempts, resolver.Object, locks, session.Object, new TestClock(DateTime.UtcNow), NullLogger<CheckoutPaymentReleaseService>.Instance), attempts, session);
    }

    // A payment-step section that adds to the total when the step is applied, as a ticked order bump does.
    private static Mock<IDisplayManager<CheckoutFlow>> AddsToTheTotal()
    {
        var displayManager = new Mock<IDisplayManager<CheckoutFlow>>();
        displayManager
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<CheckoutFlow>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback((CheckoutFlow flow, IUpdateModel _, bool _, string _, string _) => flow.Session.Put(new CheckoutInvoice { Currency = "USD", InitialPaymentAmount = 45m }))
            .ReturnsAsync((IShape)null);

        return displayManager;
    }

    private static CheckoutSession NewSession(string currentStep)
    {
        var session = new CheckoutSession { SessionId = SessionId, Status = CheckoutSessionStatus.Pending, Currency = "USD", CurrentStep = currentStep };

        session.Steps.Add(new CheckoutFlowStep { Key = "details", Order = 0, CollectData = true });
        session.Steps.Add(new CheckoutFlowStep { Key = CheckoutConstants.PaymentStepKey, Order = int.MaxValue, CollectData = false });
        session.SavedSteps["details"] = new System.Text.Json.Nodes.JsonObject();
        session.Put(new CheckoutInvoice { Currency = "USD", InitialPaymentAmount = 30m });

        return session;
    }
}
