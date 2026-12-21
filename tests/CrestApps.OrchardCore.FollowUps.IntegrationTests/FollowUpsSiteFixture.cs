using System.Text.Json.Nodes;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the Follow-ups suite: the Default tenant set up blank with Follow-ups, Workflows and a
/// kind of follow-up only the tests register. The background tasks are off, so a step is sent when a test runs the queue.
/// </summary>
public sealed class FollowUpsSiteFixture : IAsyncLifetime
{
    private OrchardTestHost _host;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(FollowUpsSiteFixture).Assembly,
            Name = "follow-ups",
            RunBackgroundTasks = false,
            ConfigureOrchard = builder => builder.ConfigureServices(services => services.AddFollowUpKind<TestFollowUpHandler>(TestFollowUpHandler.Kind, kind =>
            {
                kind.DisplayName = LocalizationSource.Create<TestFollowUpHandler>("Integration follow-up");
                kind.DefaultOffsets = [TimeSpan.FromDays(1), TimeSpan.FromDays(300)];

                // Always open, or what the tests see would depend on the time of day they run at.
                kind.DefaultSendWindow = new FollowUpSendWindow();
            })),
        });

        await _host.SetupTenantAsync(
            ShellSettings.DefaultShellName,
            OrchardTestHost.BlankRecipe,
            [
                "OrchardCore.Recipes",
                "OrchardCore.Deployment",
                "OrchardCore.Workflows",
                FollowUpsConstants.Features.FollowUps,
            ]);
    }

    /// <summary>
    /// Schedules a follow-up about a made-up record whose first step has been due for two days.
    /// </summary>
    /// <param name="subjectId">The record's id.</param>
    /// <returns>The follow-up's id.</returns>
    public Task<string> ScheduleAsync(string subjectId)
        => InTenantAsync(async services =>
        {
            var followUp = await services.GetRequiredService<IFollowUpService>().ScheduleAsync(new FollowUpRequest
            {
                Kind = TestFollowUpHandler.Kind,
                Subject = new RecordRef("TestRecord", subjectId),
                AnchorUtc = DateTime.UtcNow.AddDays(-3),
            });

            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return followUp.ItemId;
        });

    /// <summary>
    /// Runs the queue once, as the background task does.
    /// </summary>
    /// <returns>How many follow-ups were run.</returns>
    public Task<int> RunQueueAsync()
        => InTenantAsync(services => services.GetRequiredService<FollowUpProcessor>().RunDueAsync());

    /// <summary>
    /// Puts a follow-up back on the queue as due now, as when a worker's claim is lost and its item is delivered again.
    /// </summary>
    /// <param name="followUpId">The follow-up's id.</param>
    /// <returns>A task.</returns>
    public Task RedeliverAsync(string followUpId)
        => InTenantAsync(services => services.GetRequiredService<ILeasedWorkQueue<FollowUp>>().UpdateAsync(followUpId, followUp =>
        {
            followUp.Status = LeasedWorkItemStatus.Pending;
            followUp.OwnerToken = null;
            followUp.NextAttemptUtc = DateTime.UtcNow.AddMinutes(-1);

            return true;
        }));

    /// <summary>
    /// Reads a follow-up as it is stored.
    /// </summary>
    /// <param name="followUpId">The follow-up's id.</param>
    /// <returns>The follow-up.</returns>
    public Task<FollowUp> LoadAsync(string followUpId)
        => InTenantAsync(services => services.GetRequiredService<IFollowUpService>().FindByIdAsync(followUpId));

    /// <summary>
    /// Runs an operation in a scope of the Default tenant.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>The result.</returns>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Runs a recipe in the Default tenant.
    /// </summary>
    /// <param name="recipe">The recipe.</param>
    /// <returns>A task.</returns>
    public Task RunRecipeAsync(JsonObject recipe)
        => _host.RunRecipeAsync(ShellSettings.DefaultShellName, recipe);

    /// <summary>
    /// Creates a user without a role.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <returns>The user's id.</returns>
    public Task<string> CreateUserAsync(string userName)
        => InTenantAsync(services => OrchardTestHost.CreateUserAsync(services, userName));

    /// <summary>
    /// Creates an HTTP client with cookies, signed in as a user.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <returns>The client.</returns>
    public Task<HttpClient> CreateClientAsync(string userName = TestSiteLogin.UserName)
        => _host.CreateClientAsync(userName: userName, cancellationToken: TestContext.Current.CancellationToken);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}
