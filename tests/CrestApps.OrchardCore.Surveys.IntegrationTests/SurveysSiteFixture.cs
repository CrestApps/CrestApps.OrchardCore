using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Testing;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Surveys.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the Surveys suite: the Default tenant set up blank with Surveys and the features it
/// integrates with, an administrator, and a respondent who may respond to surveys open to signed-in users.
/// </summary>
public class SurveysSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// The password of every account the fixture creates.
    /// </summary>
    public const string Password = TestSiteLogin.Password;

    /// <summary>
    /// The user name of the respondent.
    /// </summary>
    public const string RespondentUserName = "respondent1";

    private static readonly string[] _features =
    [
        "OrchardCore.Recipes",
        "OrchardCore.Deployment",
        "OrchardCore.Workflows",
        "OrchardCore.Notifications",
        "OrchardCore.Themes",
        SurveysConstants.Features.Surveys,
        SurveysConstants.Features.Invitations,
        SurveysConstants.Features.Embedding,
        SurveysConstants.Features.Api,
        CrestApps.OrchardCore.Reports.ReportsConstants.Feature,
        CrestApps.OrchardCore.Users.UsersConstants.Feature.Audiences,
    ];

    private OrchardTestHost _host;

    /// <summary>
    /// Gets the features the fixture turns on after setup.
    /// </summary>
    protected virtual IReadOnlyCollection<string> Features => _features;

    /// <summary>
    /// Gets a value indicating whether the fixture turns on a front-end theme and creates the respondent.
    /// </summary>
    protected virtual bool ConfiguresRespondentSite => true;

    /// <summary>
    /// Gets the shell host.
    /// </summary>
    public IShellHost ShellHost => _host.ShellHost;

    /// <summary>
    /// Gets the address of the host.
    /// </summary>
    public Uri BaseAddress => _host.BaseAddress;

    /// <summary>
    /// Gets the id of the respondent.
    /// </summary>
    public string RespondentUserId { get; private set; }

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SurveysSiteFixture).Assembly,
            Name = "surveys",
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, [.. Features]);

        if (!ConfiguresRespondentSite)
        {
            return;
        }

        await InTenantAsync(services => RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "SurveysTestTheme",
            ["steps"] = new JsonArray(
                // A front-end theme as on a real site: Orchard Core applies no placement without one.
                new JsonObject
                {
                    ["name"] = "feature",
                    ["enable"] = new JsonArray("CrestApps.OrchardCore.StorefrontTheme"),
                },
                new JsonObject
                {
                    ["name"] = "Themes",
                    ["Site"] = "CrestApps.OrchardCore.StorefrontTheme",
                }),
        }));

        RespondentUserId = await InTenantAsync(services => CreateUserAsync(services, RespondentUserName));
    }

    /// <summary>
    /// Runs an operation in a scope of the Default tenant.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>The result.</returns>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Runs an operation in a scope of the Default tenant.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Creates an HTTP client with cookies, signed in when a user name is given.
    /// </summary>
    /// <param name="userName">The user to sign in, or <see langword="null"/> for an anonymous client.</param>
    /// <returns>The client.</returns>
    public Task<HttpClient> CreateClientAsync(string userName = null)
        => _host.CreateClientAsync(userName: userName, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>
    /// Reads the antiforgery token of a page.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <returns>The token.</returns>
    public static string Token(string html)
        => OrchardTestHost.AntiforgeryToken(html);

    /// <summary>
    /// Runs a recipe.
    /// </summary>
    /// <param name="services">The tenant services.</param>
    /// <param name="recipe">The recipe.</param>
    /// <returns>A task.</returns>
    public static Task RunRecipeAsync(IServiceProvider services, JsonObject recipe)
        => OrchardTestHost.RunRecipeAsync(services, recipe);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }

    internal static Task<string> CreateUserAsync(IServiceProvider services, string userName, params string[] roles)
        => OrchardTestHost.CreateUserAsync(services, userName, roles);
}
