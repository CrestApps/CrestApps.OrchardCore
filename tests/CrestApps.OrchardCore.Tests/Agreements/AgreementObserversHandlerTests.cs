using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// An agreement added or saved is told to every agreement observer, so a feature that extends agreements, such as
/// Agreements Billing, keeps in step without registering rules of its own for agreements. An observer that failed is told
/// again later, the others aren't.
/// </summary>
public sealed class AgreementObserversHandlerTests
{
    [Fact]
    public async Task ASavedAgreement_IsToldToEveryObserver_EvenWhenOneFails_AndLaterAgainToThatOne()
    {
        // Arrange: the first observer fails until it is fixed.
        var (failing, listening) = (new Mock<IAgreementObserver>(), new Mock<IAgreementObserver>());
        var broken = true;
        var toldFailing = new List<string>();
        var toldListening = new List<string>();
        failing.Setup(value => value.OnUpdatedAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>()))
            .Returns((Agreement agreement, CancellationToken _) =>
            {
                if (broken)
                {
                    throw new InvalidOperationException("Broken");
                }

                toldFailing.Add(agreement.Notes);

                return Task.CompletedTask;
            });
        listening.Setup(value => value.OnUpdatedAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>()))
            .Returns((Agreement agreement, CancellationToken _) =>
            {
                toldListening.Add(agreement.Notes);

                return Task.CompletedTask;
            });
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(failing.Object).AddSingleton(listening.Object));
        var agreement = await kit.CreateAsync(item => item.Name = "Support");
        await TellDueAsync(kit);

        // Act: saved, told, then told again when the first observer works.
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            stored.Notes = "Changed";
            await manager.UpdateAsync(stored, cancellationToken: TestContext.Current.CancellationToken);
        });
        var first = await TellDueAsync(kit);
        broken = false;
        var tooSoon = await TellDueAsync(kit);
        kit.Now = kit.Now.AddMinutes(10);
        var later = await TellDueAsync(kit);

        // Assert
        Assert.Equal((0, 0, 1), (first, tooSoon, later));
        Assert.Equal(["Changed"], toldListening);
        Assert.Equal(["Changed"], toldFailing);
    }

    [Fact]
    public async Task AnAgreementAddedInForce_IsToldAsAdded()
    {
        // Arrange
        var told = new List<(string Id, AgreementStatus Status)>();
        var observer = new Mock<IAgreementObserver>();
        observer.Setup(value => value.OnCreatedAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement created, CancellationToken _) => told.Add((created.ItemId, created.Status)))
            .Returns(Task.CompletedTask);
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer.Object));

        // Act
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Imported";
            item.Status = AgreementStatus.Active;
        });
        await TellDueAsync(kit);
        await TellDueAsync(kit);

        // Assert
        Assert.Equal([(agreement.ItemId, AgreementStatus.Active)], told);
    }

    private static Task<int> TellDueAsync(AgreementsTests.Kit kit)
        => kit.Harness.RunAsync(services => services.GetRequiredService<AgreementNotices>().TellDueAsync(TestContext.Current.CancellationToken));
}
