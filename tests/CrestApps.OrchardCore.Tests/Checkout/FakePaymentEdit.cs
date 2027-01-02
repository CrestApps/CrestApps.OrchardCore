using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// An edit of a checkout whose release answers as set, and that counts what the code under test asked of it.
/// </summary>
internal sealed class FakePaymentEdit : ICheckoutPaymentEdit
{
    private readonly CheckoutPaymentReleaseResult _release;

    public FakePaymentEdit(CheckoutPaymentReleaseResult release, CheckoutPaymentReleaseResult result = CheckoutPaymentReleaseResult.Released)
    {
        _release = release;
        Result = result;
    }

    public CheckoutPaymentReleaseResult Result { get; private set; }

    public CheckoutSession Session { get; set; }

    public int ReleaseCalls { get; private set; }

    public int CommitCalls { get; private set; }

    public bool Disposed { get; private set; }

    public Task<CheckoutPaymentReleaseResult> ReleaseAsync(CancellationToken cancellationToken = default)
    {
        ReleaseCalls++;
        Result = _release;

        return Task.FromResult(Result);
    }

    /// <summary>
    /// Gets a value indicating whether a payment was set aside and that was saved on its own, before the edit.
    /// </summary>
    public bool ReleaseSaved { get; private set; }

    public Task<bool> SaveReleaseAsync(CancellationToken cancellationToken = default)
    {
        var saved = ReleaseCalls > 0 && Result == CheckoutPaymentReleaseResult.Released && !ReleaseSaved;
        ReleaseSaved |= saved;

        return Task.FromResult(saved);
    }

    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        CommitCalls++;

        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;

        return ValueTask.CompletedTask;
    }

    public static ICheckoutPaymentReleaseService Releaser(ICheckoutPaymentEdit edit)
    {
        var releaser = new Mock<ICheckoutPaymentReleaseService>();
        releaser.Setup(service => service.BeginEditAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(edit);
        releaser.Setup(service => service.BeginOwnedEditAsync(It.IsAny<string>(), It.IsAny<Func<CancellationToken, Task<CheckoutSession>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, Func<CancellationToken, Task<CheckoutSession>> findOwned, CancellationToken cancellationToken) =>
            {
                if (await findOwned(cancellationToken) is not { } session)
                {
                    return null;
                }

                if (edit is FakePaymentEdit fake)
                {
                    fake.Session = session;
                }

                return edit;
            });

        return releaser.Object;
    }
}
