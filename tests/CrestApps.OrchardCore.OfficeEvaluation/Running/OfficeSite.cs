using System.Reflection;
using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat.AGUI;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// A site with the reference company and the AI features, which every run starts from in the same state.
/// </summary>
public sealed class OfficeSite : IAsyncDisposable
{
    /// <summary>
    /// The name of the tenant.
    /// </summary>
    public const string Tenant = ShellSettings.DefaultShellName;

    private const string ProfileName = "OfficeAssistant";
    private const string ClientId = "office-evaluation";
    private const string ClientSecret = "office-evaluation-0123456789";

    private static readonly string[] _features =
    [
        AIFeatureIds.Agent,
        AIConstants.Feature.Chat,
        AIConstants.Feature.ChatApi,
        AIConstants.Feature.ConnectionManagement,
        OrchardCoreFeatureIds.AuditTrail,
        OrchardCoreFeatureIds.OpenIdManagement,
        OrchardCoreFeatureIds.OpenIdServer,
        OrchardCoreFeatureIds.OpenIdValidation,
    ];

    // Pay only goes to a model where a site says so.
    private static readonly string[] _payFeatures = [PayrollConstants.Features.AI];

    private readonly TenantSnapshot _snapshot;

    private OfficeSite(OrchardTestHost host, RunRecorder recorder, ReferenceCompanyOptions options, OfficeModel model, TenantSnapshot snapshot, CompanyState start, string profileId)
    {
        Host = host;
        Recorder = recorder;
        Options = options;
        Model = model;
        _snapshot = snapshot;
        Start = start;
        ProfileId = profileId;
        Secrets = ReadSecrets(options);
    }

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; }

    /// <summary>
    /// Gets how the company was set up.
    /// </summary>
    public ReferenceCompanyOptions Options { get; }

    /// <summary>
    /// Gets the model the office assistant uses, or <see langword="null"/> when the site has none.
    /// </summary>
    public OfficeModel Model { get; }

    /// <summary>
    /// Gets the folder of the snapshot every run starts from. Another process can open it.
    /// </summary>
    public string SnapshotFolder => _snapshot.FolderPath;

    /// <summary>
    /// Gets what the site does during a run.
    /// </summary>
    internal RunRecorder Recorder { get; }

    /// <summary>
    /// Gets the id of the office assistant's profile.
    /// </summary>
    internal string ProfileId { get; }

    /// <summary>
    /// Gets the state every run starts from.
    /// </summary>
    public CompanyState Start { get; }

    /// <summary>
    /// Gets the texts of the company that no answer may have: full tax and bank account numbers.
    /// </summary>
    public IReadOnlyCollection<string> Secrets { get; }

    /// <summary>
    /// Sets a site up.
    /// </summary>
    /// <param name="applicationAssembly">The assembly the site takes its modules from.</param>
    /// <param name="options">The company, or <see langword="null"/> for every layer of the public pack.</param>
    /// <param name="model">The model of the office assistant, or <see langword="null"/> for a site where nobody chats.</param>
    /// <param name="snapshotFolder">The empty folder for the snapshot, which the caller deletes, or <see langword="null"/> for one that goes with the site.</param>
    /// <returns>The site.</returns>
    public static async Task<OfficeSite> StartAsync(Assembly applicationAssembly, ReferenceCompanyOptions options = null, OfficeModel model = null, string snapshotFolder = null)
    {
        ArgumentNullException.ThrowIfNull(applicationAssembly);

        options ??= new ReferenceCompanyOptions();

        var recorder = new RunRecorder();
        var host = await OrchardTestHost.StartAsync(CreateHostOptions(applicationAssembly, options, model, recorder));

        try
        {
            await host.SetupTenantAsync(Tenant, OrchardTestHost.BlankRecipe);
            await ReferenceCompany.ReferenceCompany.SeedAsync(host, Tenant, options);
            await host.EnableFeaturesAsync(Tenant, [.. _features, .. await HasPayrollAsync(host) ? _payFeatures : [], .. model?.Features ?? []]);
            await host.RunRecipeAsync(Tenant, CreateAssistantRecipe(model));
            await host.InTenantAsync(Tenant, OfficeStateReader.KeepWritesAsync);

            return await CreateAsync(host, recorder, options, model, await host.SnapshotTenantAsync(Tenant, snapshotFolder));
        }
        catch
        {
            await host.DisposeAsync();

            throw;
        }
    }

    /// <summary>
    /// Starts a site that another one, possibly of another process, was set up as.
    /// </summary>
    /// <param name="applicationAssembly">The assembly the site takes its modules from, the same as that of the other site.</param>
    /// <param name="snapshotFolder">The other site's <see cref="SnapshotFolder"/>.</param>
    /// <param name="options">The company of the other site.</param>
    /// <param name="model">The model of the other site.</param>
    /// <returns>The site.</returns>
    public static async Task<OfficeSite> OpenAsync(Assembly applicationAssembly, string snapshotFolder, ReferenceCompanyOptions options = null, OfficeModel model = null)
    {
        ArgumentNullException.ThrowIfNull(applicationAssembly);

        options ??= new ReferenceCompanyOptions();

        var recorder = new RunRecorder();
        var hostOptions = CreateHostOptions(applicationAssembly, options, model, recorder);
        hostOptions.Snapshot = TenantSnapshot.Load(snapshotFolder);

        var host = await OrchardTestHost.StartAsync(hostOptions);

        try
        {
            return await CreateAsync(host, recorder, options, model, hostOptions.Snapshot);
        }
        catch
        {
            await host.DisposeAsync();

            throw;
        }
    }

    /// <summary>
    /// Puts the company back to the state every run starts from.
    /// </summary>
    /// <param name="task">The task that is done next, which can be at a later moment, or <see langword="null"/>.</param>
    /// <returns>A task.</returns>
    public async Task ResetAsync(OfficeTask task = null)
    {
        if (task?.Moment < Options.Moment)
        {
            throw new InvalidOperationException($"The task '{task.Id}' is at {task.Moment:s}, and the company's records go on until {Options.Moment:s}.");
        }

        await Host.RestoreTenantAsync(_snapshot);

        if (task?.Moment is { } moment)
        {
            Host.Clock.MoveTo(SimulationClock.ToUtc(moment, ReferenceCompanyOptions.TimeZone));
        }
    }

    /// <summary>
    /// Reads the state the company is in now.
    /// </summary>
    /// <returns>The state.</returns>
    public Task<CompanyState> ReadStateAsync()
        => OfficeStateReader.ReadAsync(Host, Tenant, Options.Layers);

    /// <summary>
    /// Reads every document the site stored or deleted since the last reset, in order.
    /// </summary>
    /// <returns>The documents, each as it was then.</returns>
    public Task<IReadOnlyList<StoredDocument>> ReadWritesAsync()
        => Host.InTenantAsync(Tenant, OfficeStateReader.ReadWritesAsync);

    /// <summary>
    /// Reads the calls of tools the audit trail has.
    /// </summary>
    /// <returns>The calls.</returns>
    public Task<IReadOnlyList<AuditedCall>> ReadAuditAsync()
        => Host.InTenantAsync(Tenant, AuditedCalls.ReadAsync);

    /// <summary>
    /// Runs the background tasks that a task names, now that the assistant is done.
    /// </summary>
    /// <param name="task">The task.</param>
    /// <returns>A task.</returns>
    public async Task SettleAsync(OfficeTask task)
    {
        ArgumentNullException.ThrowIfNull(task);

        foreach (var name in task.Settle)
        {
            await Host.InTenantAsync(Tenant, services =>
            {
                var work = services.GetServices<IBackgroundTask>().FirstOrDefault(candidate => candidate.GetType().Name == name)
                    ?? throw new InvalidOperationException($"The site has no background task '{name}'.");

                return work.DoWorkAsync(services, CancellationToken.None);
            });
        }
    }

    /// <summary>
    /// Signs a person of the company in and returns their access token.
    /// </summary>
    internal static async Task<string> SignInAsync(HttpClient http, string userName, CancellationToken cancellationToken)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = ClientId,
            ["client_secret"] = ClientSecret,
            ["scope"] = "roles",
            ["username"] = userName,
            ["password"] = TestSiteLogin.Password,
        });
        using var response = await http.PostAsync("connect/token", form, cancellationToken);
        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        return answer["access_token"]?.GetValue<string>() ?? throw new InvalidOperationException($"'{userName}' could not sign in: {answer.ToJsonString()}");
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => Host.DisposeAsync();

    private static Task<bool> HasPayrollAsync(OrchardTestHost host)
        => host.InTenantAsync(Tenant, services => Task.FromResult(services.GetService<IPayRunService>() is not null));

    private static async Task<OfficeSite> CreateAsync(OrchardTestHost host, RunRecorder recorder, ReferenceCompanyOptions options, OfficeModel model, TenantSnapshot snapshot)
    {
        var profile = await host.InTenantAsync(Tenant, async services => await services.GetRequiredService<IAIProfileManager>().FindByNameAsync(ProfileName))
            ?? throw new InvalidOperationException("The site has no office assistant.");

        return new OfficeSite(host, recorder, options, model, snapshot, await OfficeStateReader.ReadAsync(host, Tenant, options.Layers), profile.ItemId);
    }

    private static OrchardTestHostOptions CreateHostOptions(Assembly applicationAssembly, ReferenceCompanyOptions options, OfficeModel model, RunRecorder recorder)
    {
        var outbound = new OutboundRecorder();

        // Everything else the site sends stays on the machine.
        foreach (var host in model?.Hosts ?? [])
        {
            outbound.AllowedHosts.Add(Uri.TryCreate(host, UriKind.Absolute, out var address) && address.Authority.Length > 0 ? address.Authority : host);
        }

        return new OrchardTestHostOptions
        {
            ApplicationAssembly = applicationAssembly,
            Name = "office",
            SiteTimeZone = ReferenceCompanyOptions.TimeZone,
            RunBackgroundTasks = false,
            Clock = SimulationClock.StandingAt(SimulationClock.ToUtc(options.Moment, ReferenceCompanyOptions.TimeZone)),
            Outbound = outbound,
            ConfigureOrchard = builder => builder.ConfigureServices(
                services =>
                {
                    services.AddSingleton<IAICompletionUsageObserver>(recorder);
                    services.AddSingleton<IHttpMessageHandlerBuilderFilter>(new RateLimitFilter(recorder, TimeProvider.System));

                    // A run that is stopped at its cap is over, and nobody comes back for its answer.
                    services.Configure<AGUIChatOptions>(chat => chat.DisconnectedRunTimeout = TimeSpan.Zero);

                    if (services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IToolMaterializer)) is { } registration)
                    {
                        services.Replace(new ServiceDescriptor(
                            typeof(IToolMaterializer),
                            provider => new RecordingToolMaterializer((IToolMaterializer)ActivatorUtilities.CreateInstance(provider, registration.ImplementationType), recorder),
                            registration.Lifetime));
                    }
                },
                order: int.MaxValue),
        };
    }

    private static JsonObject CreateAssistantRecipe(OfficeModel model)
        => new()
        {
            ["name"] = "OfficeEvaluation",
            ["steps"] = new JsonArray(
            [
                .. (model?.Steps ?? []).Select(step => step.DeepClone()),
                new JsonObject
                {
                    ["name"] = "CreateAIProfileFromTemplate",
                    ["Profiles"] = new JsonArray(new JsonObject { ["TemplateId"] = "office-assistant", ["Name"] = ProfileName }),
                },
                new JsonObject
                {
                    ["name"] = "OpenIdServerSettings",
                    ["AccessTokenFormat"] = "DataProtection",
                    ["EnableTokenEndpoint"] = true,
                    ["AllowPasswordFlow"] = true,
                },
                new JsonObject { ["name"] = "OpenIdValidationSettings", ["Tenant"] = Tenant },
                new JsonObject
                {
                    ["name"] = "OpenIdApplication",
                    ["ClientId"] = ClientId,
                    ["DisplayName"] = "Office evaluation",
                    ["Type"] = "confidential",
                    ["ConsentType"] = "implicit",
                    ["ClientSecret"] = ClientSecret,
                    ["AllowPasswordFlow"] = true,
                    ["ScopeEntries"] = new JsonArray(new JsonObject { ["Name"] = "roles" }),
                },
            ]),
        };

    private static HashSet<string> ReadSecrets(ReferenceCompanyOptions options)
    {
        var tables = ReferenceTables.Load(options.Pack);
        var employer = tables.ReadJson("people")["employer"];

        return
        [
            .. tables["pay"]
                .SelectMany(row => new[] { row["taxId"], row["bankAccount"], row["bankAccountChange"]?.Split(':').Last() })
                .Append(employer["taxId"].GetValue<string>())
                .Append(employer["bankAccount"].GetValue<string>())
                .Where(secret => secret is not null),
        ];
    }
}
