using System.Net;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Telemetry;

/// <summary>
/// Notices about a failure are deferred as work that runs also when the failure makes the request undo what it changed.
/// </summary>
public sealed class DeferredWorkEvenWhenUndoneTests
{
    [Fact]
    public async Task AddEvenWhenUndone_QueuesWorkThatSaysSo_AndAddDoesNot()
    {
        // Arrange
        var runs = new List<string>();

        // Act
        var tasks = await DeferAsync(() =>
        {
            DeferredWork.Add("ordinary", _ => RunAsync("ordinary"));
            DeferredWork.AddEvenWhenUndone("notice", _ => RunAsync("notice"));

            return Task.CompletedTask;
        });

        foreach (var task in tasks)
        {
            await task(null);
        }

        // Assert
        Assert.Equal([false, true], tasks.Select(DeferredWork.RunsEvenWhenUndone));
        Assert.Equal(["ordinary", "notice"], runs);

        Task RunAsync(string name)
        {
            runs.Add(name);

            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task AFailedStripeRequest_QueuesItsEvent_ForAnUndoneRequestToo()
    {
        // Arrange
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var handler = new StripeApiFailureHandler(cache, new ShellSettings { Name = "Default" }) { InnerHandler = new RefusingHandler() };
        using var client = new HttpClient(handler);

        // Act
        var tasks = await DeferAsync(() => client.GetAsync("https://stripe.example.com/", TestContext.Current.CancellationToken));

        // Assert
        Assert.True(DeferredWork.RunsEvenWhenUndone(Assert.Single(tasks)));
    }

    [Fact]
    public async Task AnUnconfirmedBankFile_QueuesItsNotice_ForAnUndoneRequestToo()
    {
        // Arrange
        var notifier = new UnconfirmedAchFileNotifier(NullLogger<UnconfirmedAchFileNotifier>.Instance, new StringLocalizer<UnconfirmedAchFileNotifier>(Mock.Of<IStringLocalizerFactory>(factory => factory.Create(It.IsAny<Type>()) == Mock.Of<IStringLocalizer>())));

        // Act
        var tasks = await DeferAsync(() =>
        {
            notifier.Report("file-1", "payments.ach", "Payroll", "user-1", "The record could not be saved.");
            notifier.ReportNotDelivered("file-2", "payments.ach", "Payroll", "user-1");

            return Task.CompletedTask;
        });

        // Assert
        Assert.Equal([true, true], tasks.Select(DeferredWork.RunsEvenWhenUndone));
    }

    [Fact]
    public async Task AnUploadedVoiceClip_QueuesTheCleanupOfItsCopies_ForAnUndoneRequestToo()
    {
        // Arrange
        var provisioning = new Mock<IVoiceMediaProvisioningService>();
        provisioning.SetupGet(service => service.CanUpload).Returns(true);
        provisioning.Setup(service => service.StoreAsync(It.IsAny<IVoiceMediaAsset>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VoiceMediaStoreResult { MasterStored = true, ProviderName = "Telnyx", ProviderReference = "new-reference" });

        // Act
        var tasks = await DeferAsync(() => VoiceMediaAudioUpload.UploadAsync(provisioning.Object, new VoiceMediaItem { ItemId = "clip-1" }, new MemoryStream(new byte[16]), 16, "audio/mpeg", "mp3", TestContext.Current.CancellationToken));

        // Assert
        Assert.True(DeferredWork.RunsEvenWhenUndone(Assert.Single(tasks)));
    }

    [Fact]
    public async Task ACallThatEnded_QueuesItsNotice_ForAnUndoneRequestToo()
    {
        // Arrange: the store changes a call in a session of its own, so the change stays when the request is undone.
        var store = new DefaultTelephonyInteractionStore(Mock.Of<ISession>(), Mock.Of<IStore>(), new ProviderIdentityResolver([]), [], NullLogger<DefaultTelephonyInteractionStore>.Instance);

        // Act
        var tasks = await DeferAsync(() => store.CreateAsync(new TelephonyInteraction { InteractionId = "call-1" }, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(DeferredWork.RunsEvenWhenUndone(Assert.Single(tasks)));
    }

    private static async Task<List<Func<ShellScope, Task>>> DeferAsync(Func<Task> work)
    {
        var tasks = new List<Func<ShellScope, Task>>();

        await new ShellScope(new ShellContext
        {
            ServiceProvider = new ServiceCollection().BuildServiceProvider(),
        }).UsingServiceScopeAsync(async scope =>
        {
            await work();
            tasks.AddRange(GetDeferredTasks(scope));
        });

        return tasks;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_deferredTasks")]
    private static extern ref List<Func<ShellScope, Task>> GetDeferredTasks(ShellScope scope);

    private sealed class RefusingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
    }
}
