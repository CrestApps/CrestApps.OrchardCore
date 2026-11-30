using Castle.DynamicProxy;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Surveys.Runtime;

/// <summary>
/// A save that another save beat cancels the request's session, so the response service refuses every later write on it
/// instead of reporting a change it never saved.
/// </summary>
public sealed class SurveyResponseSpentSessionTests
{
    [Fact]
    public async Task AfterARefusedSave_ALaterDeleteOnTheSameSession_IsBusy_AndChangesNothing()
    {
        // Arrange: two completed responses; another save changes the first one while it is being voided.
        var race = new SaveRace();
        var observer = new RemovalObserver();
        await using var harness = await RuntimeTestHarness.CreateAsync(services =>
        {
            services.RemoveAll<ISession>();
            services.AddScoped(provider => race.Wrap(provider.GetRequiredService<IStore>().CreateSession()));
            services.AddSingleton<ISurveyResponseObserver>(observer);
        });
        var survey = await harness.PublishAsync(RuntimeSurveys.Definition(RuntimeSurveys.Page("p1", RuntimeSurveys.Text("q1"))));
        var first = (await harness.StartAsync(survey, "u1")).Response;
        var second = (await harness.StartAsync(survey, "u2")).Response;

        await harness.PostAsync(first, new SurveyRespondentIdentity { UserId = "u1" }, SurveyPageDirection.Finish, ("q1", "a"));
        await harness.PostAsync(second, new SurveyRespondentIdentity { UserId = "u2" }, SurveyPageDirection.Finish, ("q1", "b"));

        race.Arm(() => harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<SurveyResponseStore>();
            var other = await store.FindByIdAsync(first.ItemId);

            other.Feedback = "Changed elsewhere";
            await store.UpdateAsync(other);

            return true;
        }));

        // Act: a bulk action on one request: void the first response, then delete the second.
        var (voided, deleted) = await harness.RunAsync(async services =>
        {
            var responses = services.GetRequiredService<ISurveyResponseService>();
            var voidResult = await responses.VoidAsync(first.ItemId, "staff", "Duplicate");
            var deleteResult = await responses.DeleteAsync(second.ItemId, "staff");

            return (voidResult, deleteResult);
        });

        // Assert: the first save lost the race; the delete after it on the spent session says so and touches nothing.
        Assert.Equal(SurveyErrorCode.Busy, voided.Error);
        Assert.Equal(SurveyErrorCode.Busy, deleted.Error);
        Assert.NotNull(await harness.FindAsync(second.ItemId));
        Assert.Empty(observer.Removed);
    }

    // Runs a competing save, once, the moment the request's session first saves.
    private sealed class SaveRace : IInterceptor
    {
        private static readonly ProxyGenerator _generator = new();
        private Func<Task> _competingSave;

        public ISession Wrap(ISession session)
            => _generator.CreateInterfaceProxyWithTarget(session, this);

        public void Arm(Func<Task> competingSave)
            => _competingSave = competingSave;

        public void Intercept(IInvocation invocation)
        {
            if (invocation.Method.Name == nameof(ISession.SaveChangesAsync) && Interlocked.Exchange(ref _competingSave, null) is { } competingSave)
            {
                // The interceptor is synchronous; the save runs on the thread pool so it never waits on the test's
                // synchronization context.
                Task.Run(competingSave).GetAwaiter().GetResult();
            }

            invocation.Proceed();
        }
    }

    private sealed class RemovalObserver : ISurveyResponseObserver
    {
        public List<string> Removed { get; } = [];

        public Task VoidedAsync(SurveyResponseEventContext context)
        {
            Removed.Add("voided:" + context.Response.ItemId);

            return Task.CompletedTask;
        }

        public Task DeletedAsync(SurveyResponseEventContext context)
        {
            Removed.Add("deleted:" + context.Response.ItemId);

            return Task.CompletedTask;
        }
    }
}
