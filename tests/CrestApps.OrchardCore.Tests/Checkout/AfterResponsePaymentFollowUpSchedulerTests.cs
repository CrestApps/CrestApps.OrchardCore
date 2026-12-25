using System.Reflection;
using CrestApps.OrchardCore.Checkout.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// Round 6 review (C3): a Stripe decline is handled inside an after-response callback of the webhook's request, and the
/// scheduler added another after-response callback there, on a response whose callbacks were already running, which a
/// server may never run. It adds one only while the response hasn't started; otherwise the work is a deferred task of the
/// current scope.
/// </summary>
public sealed class AfterResponsePaymentFollowUpSchedulerTests
{
    [Fact]
    public async Task BeforeTheResponseStarted_TheWorkRunsAfterTheResponse()
    {
        // Arrange
        var response = new RecordingResponseFeature { HasStarted = false };
        var (scheduler, httpContext) = Create(response);

        // Act
        var deferred = await InScopeAsync(() => scheduler.ScheduleAsync([_ => Task.CompletedTask], TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(1, response.CompletedCallbacks);
        Assert.Equal(0, deferred);
        Assert.NotNull(httpContext);
    }

    [Fact]
    public async Task OnceTheResponseStarted_TheWorkIsADeferredTaskOfTheScope()
    {
        // Arrange: the response was sent, and its after-response callbacks are running.
        var response = new RecordingResponseFeature { HasStarted = true };
        var (scheduler, _) = Create(response);

        // Act
        var deferred = await InScopeAsync(() => scheduler.ScheduleAsync([_ => Task.CompletedTask, _ => Task.CompletedTask], TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(0, response.CompletedCallbacks);
        Assert.Equal(2, deferred);
    }

    [Fact]
    public async Task OutsideARequest_TheWorkIsADeferredTaskOfTheScope()
    {
        // Arrange
        var scheduler = new AfterResponsePaymentFollowUpScheduler(new HttpContextAccessor(), Mock.Of<IShellHost>(), new ShellSettings(), NullLogger<AfterResponsePaymentFollowUpScheduler>.Instance);

        // Act
        var deferred = await InScopeAsync(() => scheduler.ScheduleAsync([_ => Task.CompletedTask], TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(1, deferred);
    }

    private static (AfterResponsePaymentFollowUpScheduler Scheduler, HttpContext HttpContext) Create(RecordingResponseFeature response)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(response);

        var scheduler = new AfterResponsePaymentFollowUpScheduler(
            new HttpContextAccessor { HttpContext = httpContext },
            Mock.Of<IShellHost>(),
            new ShellSettings(),
            NullLogger<AfterResponsePaymentFollowUpScheduler>.Instance);

        return (scheduler, httpContext);
    }

    // Runs the action in a shell scope and returns how many deferred tasks it added to it.
    private static async Task<int> InScopeAsync(Func<Task> action)
    {
        var shellScope = new ShellScope(new ShellContext
        {
            Settings = new ShellSettings(),
            ServiceProvider = new ServiceCollection().BuildServiceProvider(),
        });

        var deferred = 0;

        await shellScope.UsingServiceScopeAsync(async _ =>
        {
            await action();

            var tasks = typeof(ShellScope).GetField("_deferredTasks", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(ShellScope.Current) as System.Collections.ICollection;
            deferred = tasks?.Count ?? 0;
        });

        return deferred;
    }

    private sealed class RecordingResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;

        public string ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public Stream Body { get; set; } = Stream.Null;

        public bool HasStarted { get; set; }

        public int CompletedCallbacks { get; private set; }

        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        public void OnCompleted(Func<object, Task> callback, object state)
            => CompletedCallbacks++;
    }
}
