using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Diagnostics;
using ISession = YesSql.ISession;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.BackgroundJobs;
using OrchardCore.Data.Documents;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Saves a note, as a module's writing tool does: through the session of the services it is given, without a commit of its
/// own. The <c>then</c> argument says how the call goes on.
/// </summary>
internal sealed class SaveNoteTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveNote";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
        """
        { "type": "object", "properties": { "text": { "type": "string" }, "then": { "type": "string" } }, "required": ["text"] }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Saves a note.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var text = arguments["text"]?.ToString();
        var then = arguments.TryGetValue("then", out var value) ? value?.ToString() : null;
        var session = services.GetRequiredService<ISession>();

        if (then == "wait for the client to leave")
        {
            await WaitForTheClientToLeaveAsync(services, text);
        }

        // Loaded before anything is saved: a query after that would write the note that can't be stored, before the commit.
        var site = then?.StartsWith("rename the site", StringComparison.Ordinal) == true
            ? await services.GetRequiredService<ISiteService>().LoadSiteSettingsAsync()
            : null;

        if (then is "fail to commit" or "defer and fail its own commit" or "defer a conflict, save and catch it, and throw" or "defer a conflict, read and catch it, save again and throw" or "defer a notice and fail to commit" or "rename the site, release the tenant and fail to commit")
        {
            await session.SaveAsync(await OvertakenNote.LoadAsync(session), checkConcurrency: true, cancellationToken: cancellationToken);
        }

        var caller = AIToolCallerPrincipal.Get(services);

        await session.SaveAsync(new McpNote { Text = text, SavedBy = caller?.Identity?.Name }, cancellationToken: cancellationToken);

        switch (then)
        {
            case "throw":
                throw new InvalidOperationException("The tool failed.");

            case "report a failure":
                AIToolInvocation.ReportFailure();

                return "The note was not saved.";

            case "call another tool and throw":
                await ((AIFunction)services.GetRequiredKeyedService<AITool>(TheName)).InvokeAsync(
                    new AIFunctionArguments { Services = services, ["text"] = $"{text}, inner" },
                    cancellationToken);

                throw new InvalidOperationException("The tool failed after another tool was done.");

            case "cancel the session":
                await session.CancelAsync();

                return "The note could not be saved.";

            case "commit":
                await session.SaveChangesAsync(cancellationToken);

                break;

            case "commit and throw":
                await session.SaveChangesAsync(cancellationToken);

                throw new InvalidOperationException("The tool failed after its own commit.");

            case "rename the site, release the tenant and fail to commit":
                await RenameAsync(services, site, text);
                Assert.True(SpinWait.SpinUntil(() => ShellScope.Context.ActiveScopes == 1, TimeSpan.FromSeconds(30)));
                await services.GetRequiredService<IShellHost>().ReleaseShellContextAsync(services.GetRequiredService<ShellSettings>());

                break;

            case "rename the site, commit and throw":
                await RenameAsync(services, site, text);
                await session.SaveChangesAsync(cancellationToken);

                throw new InvalidOperationException("The tool failed after its own commit.");

            case "save in a child scope":
                await SaveInAChildScopeAsync(text);

                break;

            case "save in a child scope and throw":
                await SaveInAChildScopeAsync(text);

                throw new InvalidOperationException("The tool failed after a scope of its own was done.");

            case "wait in the commit":
                SignalWhenTheScopeEnds(services, text);
                WaitInTheCommit(services, text);

                break;

            case "wait to be canceled":
                SignalWhenTheScopeEnds(services, text);
                services.GetRequiredService<ToolSignals>().Set($"{text}: started");

                await new TaskCompletionSource().Task.WaitAsync(cancellationToken);

                break;

            case "look at the connection of the HTTP request":
                var connection = (DbConnection)services.GetRequiredService<IHttpContextAccessor>().HttpContext.Items[McpSiteFixture.ReadOnArrivalHeader];
                Assert.Equal(ConnectionState.Closed, connection.State);

                break;

            case "defer":
                DeferCount(services, text);

                break;

            case "save nothing, defer and throw":
                // The note above is dropped again, so the commit of the tool has nothing to store.
                await session.ResetAsync();
                DeferCount(services, text);

                // Reading twice makes the session look for changes, in a transaction, and find none.
                await session.Query<McpNote>().ListAsync(cancellationToken);
                await session.Query<McpNote>().ListAsync(cancellationToken);
                await session.SaveChangesAsync(cancellationToken);

                throw new InvalidOperationException("The tool failed after it saved nothing.");

            case "defer and fail its own commit":
                DeferCount(services, text);
                await session.SaveChangesAsync(cancellationToken);

                break;

            case "defer, commit in a service scope and throw":
                DeferCount(services, text);

                await using (var serviceScope = services.CreateAsyncScope())
                {
                    var ownSession = serviceScope.ServiceProvider.GetRequiredService<ISession>();
                    await ownSession.SaveAsync(new McpNote { Text = $"{text}, service scope" }, cancellationToken: cancellationToken);
                    await ownSession.SaveChangesAsync(cancellationToken);
                }

                throw new InvalidOperationException("The tool failed after a service scope of its own was done.");

            case "defer, cancel, save again and throw":
                DeferCount(services, text);
                await session.CancelAsync();
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);
                await session.FlushAsync(cancellationToken);
                await session.SaveChangesAsync(cancellationToken);

                throw new InvalidOperationException("The tool failed after it canceled its session.");

            case "defer a notice and throw":
                DeferCount(services, text);
                DeferNotice(text);

                throw new InvalidOperationException("The tool failed, and someone has to know.");

            case "commit, save more, defer a notice and throw":
                await session.SaveChangesAsync(cancellationToken);
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);
                DeferCount(services, text);
                DeferNotice(text);

                throw new InvalidOperationException("The tool failed after its own commit, and someone has to know.");

            case "defer a conflict, save and catch it, and throw":
                DeferCount(services, text);
                await Assert.ThrowsAsync<ConcurrencyException>(() => session.SaveChangesAsync(cancellationToken));
                await session.SaveChangesAsync(cancellationToken);

                throw new InvalidOperationException("The tool failed after it could not store anything.");

            case "defer a conflict, read and catch it, save again and throw":
                DeferCount(services, text);

                // Reading makes the session write first, and it cancels itself when it can't.
                await Assert.ThrowsAsync<ConcurrencyException>(() => session.Query<McpNote>().ListAsync(cancellationToken));
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);
                await session.Query<McpNote>().ListAsync(cancellationToken);
                await session.SaveChangesAsync(cancellationToken);

                throw new InvalidOperationException("The tool failed after it could not store anything.");

            case "defer a notice and fail to commit":
                DeferCount(services, text);
                DeferNotice(text);

                break;

            case "commit, defer and fail to commit more":
                await session.SaveChangesAsync(cancellationToken);
                DeferCount(services, text);
                await session.SaveAsync(await OvertakenNote.LoadAsync(session), checkConcurrency: true, cancellationToken: cancellationToken);
                DeferCount(services, $"{text}, not committed");

                break;

            case "record an event and throw":
                await RecordEventAsync(services, text);

                throw new InvalidOperationException("The tool failed after it recorded an event.");

            case "commit and record an event":
                await session.SaveChangesAsync(cancellationToken);
                await RecordEventAsync(services, text);

                break;

            case "commit, record an event and commit it":
                await session.SaveChangesAsync(cancellationToken);
                await RecordEventAsync(services, text);
                await session.SaveChangesAsync(cancellationToken);

                // Another request finds it at once.
                await ShellScope.UsingChildScopeAsync(async scope => Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ISession>()
                    .Query<AuditTrailEvent, AuditTrailEventIndex>(index => index.CorrelationId == text, AuditTrailEvent.Collection)
                    .CountAsync(cancellationToken)));

                break;

            case "commit, record an event, save more and throw":
                await session.SaveChangesAsync(cancellationToken);
                await RecordEventAsync(services, text);
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);

                throw new InvalidOperationException("The tool failed after it recorded an event about what it had committed.");

            case "commit, read with a transaction, record an event and throw":
                await session.SaveChangesAsync(cancellationToken);
                await session.BeginTransactionAsync(cancellationToken);
                await RecordEventAsync(services, text);

                throw new InvalidOperationException("The tool failed after it recorded an event about what it had committed.");

            case "commit, save more, record an event and throw":
                await session.SaveChangesAsync(cancellationToken);
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);
                await RecordEventAsync(services, text);

                throw new InvalidOperationException("The tool failed after it recorded an event about what it had not committed.");

            case "commit, read with a transaction, defer and throw":
                await session.SaveChangesAsync(cancellationToken);
                await session.BeginTransactionAsync(cancellationToken);
                DeferCount(services, text);

                throw new InvalidOperationException("The tool failed after it read something.");

            case "commit, save more, defer and throw":
                await session.SaveChangesAsync(cancellationToken);
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);
                DeferCount(services, text);

                throw new InvalidOperationException("The tool failed after it deferred work for what it had not committed.");

            case "commit, defer, save more and throw":
                await session.SaveChangesAsync(cancellationToken);
                DeferCount(services, text);
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);

                throw new InvalidOperationException("The tool failed after it told others what it had committed.");

            case "commit, defer and throw":
                await session.SaveChangesAsync(cancellationToken);
                DeferCount(services, text);

                throw new InvalidOperationException("The tool failed after its own commit.");

            case "defer and throw":
                SignalWhenCommitted(services, text);
                DeferCount(services, text);

                throw new InvalidOperationException("The tool failed after it deferred work.");

            case "release the tenant":
                services.GetRequiredService<ReleasedTenant>().ReleasedBy = text;
                await services.GetRequiredService<IShellHost>().ReleaseShellContextAsync(services.GetRequiredService<ShellSettings>());
                DeferCount(services, text);

                break;

            case "turn the Audit Trail off":
                var features = services.GetRequiredService<IShellFeaturesManager>();
                await features.DisableFeaturesAsync((await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == "OrchardCore.AuditTrail"), force: true);

                break;

            case "release a tenant that can't stop":
                // Modules start work of their own when the tenant is loaded; only the last scope shuts the tenant down.
                Assert.True(SpinWait.SpinUntil(() => ShellScope.Context.ActiveScopes == 1, TimeSpan.FromSeconds(30)));

                services.GetRequiredService<ReleasedTenant>().RefusesToStop = true;
                await services.GetRequiredService<IShellHost>().ReleaseShellContextAsync(services.GetRequiredService<ShellSettings>());

                break;

            case "fail after the commit":
                // What a change of a document that is kept in a file does when the file can't be written.
                services.GetRequiredService<IDocumentStore>().AfterCommitSuccess<McpNote>(() => throw new InvalidOperationException("The file can't be written."));

                break;

            case "defer, commit, save more and throw":
                SignalWhenCommitted(services, text);
                DeferCount(services, text);
                await session.SaveChangesAsync(cancellationToken);
                await session.SaveAsync(new McpNote { Text = $"{text}, not committed" }, cancellationToken: cancellationToken);
                await session.FlushAsync(cancellationToken);

                throw new InvalidOperationException("The tool failed after its own commit.");

            case "defer a failure":
                ShellScope.AddDeferredTask(scope =>
                {
                    scope.RegisterBeforeDispose(_ => throw new InvalidOperationException("The deferred work could not be stored."));

                    return Task.CompletedTask;
                });

                break;
        }

        return JsonSerializer.Serialize(new
        {
            message = "The note was saved.",
            caller = caller?.Identity?.Name,
            signedIn = caller?.Identity?.IsAuthenticated,
            claims = caller?.Claims.Select(claim => claim.Value).Order(StringComparer.Ordinal),
            culture = CultureInfo.CurrentUICulture.Name,
            tenant = services.GetRequiredService<ShellSettings>().Name,
        });
    }

    // What a module does that writes a change to the Audit Trail.
    private static Task RecordEventAsync(IServiceProvider services, string text)
        => services.GetRequiredService<IAuditTrailManager>().RecordEventAsync(new AuditTrailContext<McpNote>(
            McpSiteFixture.NoteSavedEvent, McpSiteFixture.NoteCategory, text, userId: null, userName: null, new McpNote { Text = text }));

    private static Task RenameAsync(IServiceProvider services, ISite site, string name)
    {
        site.SiteName = name;

        return services.GetRequiredService<ISiteService>().UpdateSiteSettingsAsync(site);
    }

    private static Task SaveInAChildScopeAsync(string text)
        => ShellScope.UsingChildScopeAsync(scope => scope.ServiceProvider.GetRequiredService<ISession>().SaveAsync(new McpNote { Text = $"{text}, child scope" }));

    // The tool is done, and the client can't have its answer yet: the scope is about to commit.
    private static void WaitInTheCommit(IServiceProvider services, string text)
    {
        var signals = services.GetRequiredService<ToolSignals>();

        ShellScope.Current.RegisterBeforeDispose(async _ =>
        {
            signals.Set($"{text}: committing");
            await signals.WaitForAsync($"{text}: go on");
        });
    }

    // What a cached document or the routes of a site wait for.
    private static void SignalWhenCommitted(IServiceProvider services, string text)
    {
        var signals = services.GetRequiredService<ToolSignals>();

        services.GetRequiredService<IDocumentStore>().AfterCommitSuccess<McpNote>(() =>
        {
            signals.Set($"{text}: committed");

            return Task.CompletedTask;
        });
    }

    // What tells a person that a payment provider refused the site, or that a bank file has to be checked.
    private static void DeferNotice(string text)
        => DeferredWork.AddEvenWhenUndone("mcp_test_notice", scope => scope.ServiceProvider.GetRequiredService<ISession>().SaveAsync(new McpNote { Text = $"{text}, notice" }));

    // Counts the notes once the client has the answer, as a webhook is sent or an index is updated.
    private static void DeferCount(IServiceProvider services, string text)
    {
        var signals = services.GetRequiredService<ToolSignals>();

        ShellScope.AddDeferredTask(async scope =>
        {
            await signals.WaitForAsync($"{text}: answered");

            var session = scope.ServiceProvider.GetRequiredService<ISession>();
            var stored = await session.Query<McpNote>().ListAsync();

            await session.SaveAsync(new McpNote
            {
                Text = $"{text}, found {stored.Count(note => note.Text == text)} time",
                SavedBy = AIToolCallerPrincipal.Get(scope.ServiceProvider)?.Identity?.Name,
            });
        });
    }

    private static async Task WaitForTheClientToLeaveAsync(IServiceProvider services, string text)
    {
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var signals = services.GetRequiredService<ToolSignals>();
        var left = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var registration = accessor.HttpContext.RequestAborted.Register(left.SetResult);

        // What a data source sync does: the job starts after the HTTP request, and only when there still is one.
        ShellScope.AddDeferredTask(_ => HttpBackgroundJob.ExecuteAfterEndOfRequestAsync("note", _ =>
        {
            signals.Set($"{text}: job ran");

            return Task.CompletedTask;
        }));
        SignalWhenTheScopeEnds(services, text);
        signals.Set($"{text}: started");

        await left.Task;

        // The server takes a request down right after its connection closed, unless something still needs it.
        _ = SpinWait.SpinUntil(() => accessor.HttpContext is null, TimeSpan.FromSeconds(1));
    }

    // The last thing the scope does for the work itself, once it is stored or undone.
    private static void SignalWhenTheScopeEnds(IServiceProvider services, string text)
    {
        var signals = services.GetRequiredService<ToolSignals>();

        ShellScope.Current.RegisterBeforeDispose(_ => signals.Set($"{text}: ended"), last: true);
    }
}
