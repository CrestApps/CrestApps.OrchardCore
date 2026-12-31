using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// One real Orchard Core host with the MCP server on, in three tenants: one in the server's default session mode, one with
/// <c>SessionMode</c> set to <c>Stateless</c>, and one without the Audit Trail. The settings key acts as a role that
/// manages customers and inventory.
/// </summary>
public sealed class McpSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// The tenant that keeps a session for each client, as the server does by default.
    /// </summary>
    public const string SessionTenant = ShellSettings.DefaultShellName;

    /// <summary>
    /// The tenant that serves each request on its own.
    /// </summary>
    public const string StatelessTenant = "Stateless";

    /// <summary>
    /// A tenant like <see cref="SessionTenant"/>, but without the Audit Trail.
    /// </summary>
    public const string UnauditedTenant = "Unaudited";

    /// <summary>
    /// The key clients send.
    /// </summary>
    public const string ApiKey = "mcp-site-test-key-0123456789-abcdefghij";

    /// <summary>
    /// The header of a request that waits for a test after it arrived in its tenant.
    /// </summary>
    public const string WaitOnArrivalHeader = "X-Wait-On-Arrival";

    /// <summary>
    /// The header of a request that saves a note of its own, with this text, before the MCP server gets it.
    /// </summary>
    public const string WriteOnArrivalHeader = "X-Write-On-Arrival";

    /// <summary>
    /// The header that makes the site read something for a request before the MCP endpoint. The database connection it does
    /// that with is an item of the HTTP request, with this name.
    /// </summary>
    public const string ReadOnArrivalHeader = "X-Read-On-Arrival";

    /// <summary>
    /// The header of a request whose own note can't be committed.
    /// </summary>
    public const string FailToCommitHeader = "X-Fail-To-Commit";

    /// <summary>
    /// The role the key acts as.
    /// </summary>
    public const string KeyRole = "Shop assistant";

    /// <summary>
    /// The Audit Trail category of the events a tool records itself.
    /// </summary>
    public const string NoteCategory = "Notes";

    /// <summary>
    /// The Audit Trail event a tool records itself for a note, with the text of the note as its correlation ID.
    /// </summary>
    public const string NoteSavedEvent = "NoteSaved";

    // What a token names to be one for the MCP server, whatever the address of the site.
    private const string TokenAudience = "mcp-site-test";

    private static readonly string[] _features =
    [
        "OrchardCore.Recipes",
        "OrchardCore.Localization",
        "OrchardCore.AuditTrail",
        "OrchardCore.OpenId.Management",
        "OrchardCore.OpenId.Server",
        "OrchardCore.OpenId.Validation",
        "OrchardCore.Autoroute",
        "CrestApps.OrchardCore.Accounts",
        "CrestApps.OrchardCore.Customers",
        "CrestApps.OrchardCore.Inventory",
        "CrestApps.OrchardCore.AI.Agent",
        "CrestApps.OrchardCore.AI.Mcp.Server",
    ];

    /// <summary>
    /// Gets the signals between a test and the tool it calls.
    /// </summary>
    internal ToolSignals Signals { get; } = new();

    /// <summary>
    /// Gets what the server warns about.
    /// </summary>
    internal RequestLog Log { get; } = new();

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(McpSiteFixture).Assembly,
            Name = "mcp",
            RunBackgroundTasks = false,
            ConfigureServices = services => services.AddSingleton<ILoggerProvider>(Log),
            ConfigureOrchard = builder => builder
                .ConfigureServices(services => services
                    .AddSingleton(Signals)
                    .AddSingleton<ReleasedTenant>()
                    .AddScoped<IModularTenantEvents, ReleasedTenantEvents>()
                    .Configure<AuditTrailOptions>(audit => audit
                        .For<McpNote>(NoteCategory, S => S["Notes"])
                        .WithEvent(NoteSavedEvent, S => S["Note saved"], S => S["A note was saved."], enableByDefault: true))
                    .AddCoreAITool<SaveNoteTool>(SaveNoteTool.TheName)
                    .WithTitle("Save note")
                    .WithDescription("Saves a note.")
                    .WithCategory("Tests")
                    .AsWrite()
                    .RequirePermission(CustomerPermissions.ManageCustomers)
                    .Selectable())
                .ConfigureServices(services => services
                    .AddCoreAITool<ChangeContentTool>(ChangeContentTool.TheName)
                    .WithTitle("Change content")
                    .WithDescription("Deletes or publishes content.")
                    .WithCategory("Tests")
                    .AsWrite()
                    .RequirePermission(CustomerPermissions.ManageCustomers)
                    .Selectable())
                .ConfigureServices(services => services
                    .Replace(ServiceDescriptor.Scoped<IMcpServerPromptService, NotingPromptService>())
                    .Replace(ServiceDescriptor.Scoped<IMcpServerResourceService, NotingResourceService>()), order: int.MaxValue)
                .Configure((app, _, _) => app.Use(async (context, next) =>
                {
                    if (context.Request.Headers.TryGetValue(WaitOnArrivalHeader, out var name))
                    {
                        Signals.Set($"{name}: arrived");
                        await Signals.WaitForAsync($"{name}: go on");
                    }

                    await next(context);
                }))
                // After the authorization, whose queries would write what the last step leaves for the commit.
                .Configure((app, _, _) => app.Use(async (context, next) =>
                {
                    if (context.Request.Headers.ContainsKey(ReadOnArrivalHeader))
                    {
                        var session = context.RequestServices.GetRequiredService<ISession>();
                        await session.Query<McpNote>().CountAsync();
                        context.Items[ReadOnArrivalHeader] = await session.CreateConnectionAsync();
                    }

                    if (context.Request.Headers.TryGetValue(WriteOnArrivalHeader, out var text))
                    {
                        // What a module that counts or logs requests does: its change is in the database, but not committed.
                        var session = context.RequestServices.GetRequiredService<ISession>();
                        var overtaken = context.Request.Headers.ContainsKey(FailToCommitHeader) ? await OvertakenNote.LoadAsync(session) : null;

                        await session.SaveAsync(new McpNote { Text = text });
                        await session.FlushAsync();

                        if (overtaken is not null)
                        {
                            await session.SaveAsync(overtaken, checkConcurrency: true);
                        }
                    }

                    await next(context);
                }), order: int.MaxValue),
        };

        options.Configuration[$"OrchardCore:{StatelessTenant}:CrestApps:AI:McpServer:SessionMode"] = "Stateless";

        Host = await OrchardTestHost.StartAsync(options);

        await Host.SetupTenantAsync(SessionTenant, OrchardTestHost.BlankRecipe, _features);
        await Host.AddTenantAsync(StatelessTenant, "stateless");
        await Host.SetupTenantAsync(StatelessTenant, OrchardTestHost.BlankRecipe, _features);

        await Host.AddTenantAsync(UnauditedTenant, "unaudited");
        await Host.SetupTenantAsync(UnauditedTenant, OrchardTestHost.BlankRecipe, [.. _features.Where(feature => feature != "OrchardCore.AuditTrail")]);

        foreach (var tenant in new[] { SessionTenant, StatelessTenant, UnauditedTenant })
        {
            await SetKeyRolePermissionsAsync(tenant, "ManageCustomers", "ManageInventory");
            await SetAuthenticationAsync(tenant, "ApiKey");
            await SetUpSignInAsync(tenant);
            await AddPageTypeAsync(tenant);
        }
    }

    /// <summary>
    /// Connects an MCP client to a tenant.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="apiKey">The key the client sends, or <see langword="null"/> for none.</param>
    /// <param name="language">The language the client asks for, or <see langword="null"/>.</param>
    /// <returns>The client.</returns>
    internal Task<McpSession> ConnectAsync(string tenant, string apiKey = ApiKey, string language = null)
        => McpSession.ConnectAsync(GetAddress(tenant), apiKey, language);

    /// <summary>
    /// Signs the site's administrator in as an assistant's app does, and returns the access token.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The token.</returns>
    public async Task<string> GetUserTokenAsync(string tenant)
    {
        using var http = new HttpClient();
        using var response = await http.PostAsync(new Uri(GetAddress(tenant), "connect/token"), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "assistant",
            ["client_secret"] = "assistant-secret-0123456789",
            ["scope"] = "mcp roles",
            ["username"] = TestSiteLogin.UserName,
            ["password"] = TestSiteLogin.Password,
        }));

        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync());

        return answer["access_token"]?.GetValue<string>() ?? throw new InvalidOperationException($"No token: {answer.ToJsonString()}");
    }

    /// <summary>
    /// Sets the permissions of the role the key acts as.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="permissions">The permissions, and no others.</param>
    /// <returns>A task.</returns>
    public Task SetKeyRolePermissionsAsync(string tenant, params string[] permissions)
        => Host.RunRecipeAsync(tenant, new JsonObject
        {
            ["name"] = "McpKeyRole",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Roles",
                ["Roles"] = new JsonArray(new JsonObject
                {
                    ["Name"] = KeyRole,
                    ["PermissionBehavior"] = "Replace",
                    ["Permissions"] = new JsonArray([.. permissions.Select(permission => JsonValue.Create(permission))]),
                }),
            }),
        });

    /// <summary>
    /// Sets how the MCP server lets clients in.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="authenticationType">The name of the authentication type.</param>
    /// <returns>A task.</returns>
    public Task SetAuthenticationAsync(string tenant, string authenticationType)
        => SetAuthenticationAsync(tenant, authenticationType, ApiKey, release: true);

    /// <summary>
    /// Replaces the key clients send, without reloading the tenant, so its sessions go on.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="apiKey">The new key.</param>
    /// <returns>A task.</returns>
    public Task ReplaceKeyAsync(string tenant, string apiKey)
        => SetAuthenticationAsync(tenant, "ApiKey", apiKey, release: false);

    private async Task SetAuthenticationAsync(string tenant, string authenticationType, string apiKey, bool release)
    {
        await Host.RunRecipeAsync(tenant, new JsonObject
        {
            ["name"] = "McpServerSettings",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "settings",
                ["LocalizationSettings"] = new JsonObject
                {
                    ["DefaultCulture"] = "en-US",
                    ["SupportedCultures"] = new JsonArray("en-US", "fr-FR"),
                },
                // The tools left out of a list are recorded only when a site turns that event on.
                ["AuditTrailSettings"] = new JsonObject
                {
                    ["Categories"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "AITools",
                        ["Events"] = new JsonArray(new JsonObject { ["Name"] = "AIToolsNotOffered", ["Category"] = "AITools", ["IsEnabled"] = true }),
                    }),
                },
                ["McpServerSettings"] = new JsonObject
                {
                    ["AuthenticationType"] = authenticationType,
                    ["ApiKey"] = apiKey,
                    ["KeyRoleName"] = KeyRole,
                    ["OpenIdAudience"] = TokenAudience,
                    ["Tools"] = new JsonArray("saveNote", ChangeContentTool.TheName, "saveCustomer", "saveStockLocation"),
                },
            }),
        });

        if (release)
        {
            // The server reads its options once; a recipe does not refresh them.
            await Host.ShellHost.ReleaseShellContextAsync(Host.GetSettings(tenant));
        }
    }

    private Task SetUpSignInAsync(string tenant)
        => Host.RunRecipeAsync(tenant, new JsonObject
        {
            ["name"] = "McpSignIn",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "OpenIdServerSettings",
                    ["AccessTokenFormat"] = "DataProtection",
                    ["EnableTokenEndpoint"] = true,
                    ["AllowPasswordFlow"] = true,
                },
                new JsonObject { ["name"] = "OpenIdValidationSettings", ["Tenant"] = tenant },
                new JsonObject { ["name"] = "OpenIdScope", ["ScopeName"] = "mcp", ["DisplayName"] = "MCP", ["Resources"] = TokenAudience },
                new JsonObject
                {
                    ["name"] = "OpenIdApplication",
                    ["ClientId"] = "assistant",
                    ["DisplayName"] = "Assistant",
                    ["Type"] = "confidential",
                    ["ConsentType"] = "implicit",
                    ["ClientSecret"] = "assistant-secret-0123456789",
                    ["AllowPasswordFlow"] = true,
                    ["ScopeEntries"] = new JsonArray(new JsonObject { ["Name"] = "mcp" }, new JsonObject { ["Name"] = "roles" }),
                }),
        });

    private Task AddPageTypeAsync(string tenant)
        => Host.RunRecipeAsync(tenant, new JsonObject
        {
            ["name"] = "McpPageType",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "ContentDefinition",
                ["ContentTypes"] = new JsonArray(new JsonObject
                {
                    ["Name"] = ChangeContentTool.PageType,
                    ["DisplayName"] = "Page",
                    ["Settings"] = new JsonObject(),
                    ["ContentTypePartDefinitionRecords"] = new JsonArray(new JsonObject
                    {
                        ["PartName"] = "AutoroutePart",
                        ["Name"] = "AutoroutePart",
                        ["Settings"] = new JsonObject { ["AutoroutePartSettings"] = new JsonObject { ["AllowCustomPath"] = true } },
                    }),
                }),
                ["ContentParts"] = new JsonArray(),
            }),
        });

    private Uri GetAddress(string tenant)
        => tenant == SessionTenant ? Host.BaseAddress : new Uri(Host.BaseAddress, $"{tenant.ToLowerInvariant()}/");

    /// <summary>
    /// Releases a tenant and loads it again, as saving a setting of it does.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>A task.</returns>
    public async Task ReloadAsync(string tenant)
    {
        await Host.ShellHost.ReleaseShellContextAsync(Host.GetSettings(tenant));
        await Host.InTenantAsync(tenant, _ => Task.CompletedTask);
    }

    /// <summary>
    /// Turns the Audit Trail of a tenant on, after a tool turned it off.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>A task.</returns>
    public Task TurnTheAuditTrailOnAsync(string tenant)
        => Host.RunRecipeAsync(tenant, new JsonObject
        {
            ["name"] = "McpAuditTrail",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "feature", ["enable"] = new JsonArray("OrchardCore.AuditTrail") }),
        });

    /// <summary>
    /// Reads the stored notes that start with a text, in a scope of its own.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="text">The start of the text.</param>
    /// <returns>The notes.</returns>
    public Task<List<McpNote>> GetNotesAsync(string tenant, string text)
        => Host.InTenantAsync(tenant, async services =>
        {
            var notes = await services.GetRequiredService<ISession>().Query<McpNote>().ListAsync();

            return notes.Where(note => note.Text.StartsWith(text, StringComparison.Ordinal)).ToList();
        });

    /// <summary>
    /// Reads the Audit Trail events of the AI tools category, oldest first.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The name of each event, and its reason when it has one.</returns>
    public Task<List<string>> GetAuditEventsAsync(string tenant)
        => Host.InTenantAsync(tenant, async services =>
        {
            var events = await services.GetRequiredService<ISession>()
                .Query<AuditTrailEvent, AuditTrailEventIndex>(index => index.Category == "AITools", AuditTrailEvent.Collection)
                .OrderBy(index => index.Id)
                .ListAsync();

            return events
                .Select(entry => $"{entry.Name} {entry.Properties["AIToolAuditData"]?["Reason"]}".TrimEnd())
                .ToList();
        });

    /// <summary>
    /// Counts the Audit Trail events that a tool recorded itself for a note.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="text">The text of the note.</param>
    /// <returns>The number of events.</returns>
    public Task<int> CountNoteEventsAsync(string tenant, string text)
        => Host.InTenantAsync(tenant, services => services.GetRequiredService<ISession>()
            .Query<AuditTrailEvent, AuditTrailEventIndex>(index => index.Category == NoteCategory && index.CorrelationId == text, AuditTrailEvent.Collection)
            .CountAsync());

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}
