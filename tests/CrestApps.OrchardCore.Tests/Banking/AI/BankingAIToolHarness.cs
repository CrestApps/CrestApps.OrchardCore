using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Banking.Checks.Core.Services;
using CrestApps.OrchardCore.Banking.Checks.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Core.SourceAccess;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Banking.AI;

/// <summary>
/// Builds the services of a Banking AI tool call over <see cref="DisbursementsTestContext"/>: the real bank account,
/// check and disbursement services on in-memory stores, the caller published through <see cref="IUserAccessor"/>, the
/// permissions every signed-in person is granted, and no source that limits who sees what.
/// </summary>
internal static class BankingAIToolHarness
{
    /// <summary>
    /// Builds the services of a tool call.
    /// </summary>
    /// <param name="context">The banking services.</param>
    /// <param name="user">The caller, or <see langword="null"/> for nobody.</param>
    /// <param name="grants">The permissions granted to every signed-in person.</param>
    /// <returns>The services.</returns>
    public static ServiceProvider Services(DisbursementsTestContext context, ClaimsPrincipal user, params Permission[] grants)
    {
        var services = new ServiceCollection();

        services.AddSingleton<IUserAccessor>(new Caller(user));
        services.AddSingleton(TestSecurity.Granting(grants));
        services.AddSingleton<ILocalClock>(context.Checks.LocalClock);
        services.AddSingleton<IBankAccountManager>(context.Banking.Manager);
        services.AddSingleton<IBankAccountService>(context.Banking.Service);
        services.AddSingleton<ICheckManager>(context.Checks.Manager);
        services.AddSingleton<ICheckService>(context.Checks.Service);
        services.AddSingleton<ICheckRecordStore>(context.Checks.Store);
        services.AddSingleton<IDisbursementManager>(context.Manager);
        services.AddSingleton<IDisbursementBatchManager>(context.Batches);
        services.AddSingleton<IDisbursementService>(context.Service);
        services.AddSingleton<IDisbursementStore>(context.Store);
        services.AddSingleton<IDisbursementBatchStore>(context.BatchStore);
        services.AddSingleton<ISourceAccessService>(new SourceAccessService([]));

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Builds the services of a bank account tool call over bank accounts alone, such as with verifiers of the test.
    /// </summary>
    /// <param name="banking">The bank account services.</param>
    /// <param name="userName">The caller's user name.</param>
    /// <param name="grants">The permissions.</param>
    /// <returns>The services.</returns>
    public static ServiceProvider ForBanking(BankingTestContext banking, string userName, params Permission[] grants)
    {
        var services = new ServiceCollection();

        services.AddSingleton<IUserAccessor>(new Caller(TestSecurity.User(userName)));
        services.AddSingleton(TestSecurity.Granting(grants));
        services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => banking.Now, TimeSpan.Zero));
        services.AddSingleton<IBankAccountManager>(banking.Manager);
        services.AddSingleton<IBankAccountService>(banking.Service);

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Builds the services of a call by a signed-in person with the given permissions.
    /// </summary>
    /// <param name="context">The banking services.</param>
    /// <param name="userName">The caller's user name; the user id is the name plus "-id".</param>
    /// <param name="grants">The permissions.</param>
    /// <returns>The services.</returns>
    public static ServiceProvider As(DisbursementsTestContext context, string userName, params Permission[] grants)
        => Services(context, TestSecurity.User(userName), grants);

    /// <summary>
    /// Creates a person who is not signed in.
    /// </summary>
    /// <returns>The person.</returns>
    public static ClaimsPrincipal Anonymous()
        => new(new ClaimsIdentity());

    /// <summary>
    /// Calls a tool.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="services">The services of the call.</param>
    /// <param name="arguments">The arguments, as name and value pairs.</param>
    /// <returns>The tool's answer.</returns>
    public static Task<string> InvokeAsync(AIFunction tool, IServiceProvider services, params (string Name, object Value)[] arguments)
        => AgentToolTestContext.InvokeAsync(tool, services, arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    /// <summary>
    /// Reads the JSON a tool answered.
    /// </summary>
    /// <param name="result">The answer.</param>
    /// <returns>The JSON.</returns>
    public static JsonElement Json(string result)
        => AgentToolTestContext.ReadJson(result);

    /// <summary>
    /// Gets the tools and record kinds a startup registers.
    /// </summary>
    /// <param name="startup">The startup.</param>
    /// <returns>The tools by name and the record kinds by name.</returns>
    public static (IReadOnlyDictionary<string, AIToolDefinitionEntry> Tools, IReadOnlyDictionary<string, AIRecordKind> Kinds) Registrations(StartupBase startup)
    {
        var services = new ServiceCollection();

        startup.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return (
            provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools,
            provider.GetService<IOptions<AIRecordKindOptions>>()?.Value.Kinds ?? new Dictionary<string, AIRecordKind>());
    }

    /// <summary>
    /// Creates a localizer that returns each text as written.
    /// </summary>
    /// <typeparam name="T">The localized type.</typeparam>
    /// <returns>The localizer.</returns>
    public static PassThroughStringLocalizer<T> Localizer<T>()
        => new();

    private sealed class Caller : IUserAccessor
    {
        public Caller(ClaimsPrincipal user)
        {
            User = user;
        }

        public ClaimsPrincipal User { get; set; }
    }
}
