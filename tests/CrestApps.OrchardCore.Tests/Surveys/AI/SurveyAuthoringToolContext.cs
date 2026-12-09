using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Drivers;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The services of a Surveys authoring tool call over a real SQLite store: the survey manager, publisher and validator,
/// the real display managers with the designer's and the access page's display drivers, the preview tokens, and a caller
/// whose survey operations and global permissions a test decides.
/// </summary>
internal sealed class SurveyAuthoringToolContext : IAsyncDisposable
{
    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly KeyedDistributedLock _locks = new();

    private SurveyAuthoringToolContext()
    {
    }

    public AuthoringSurveyHarness Harness { get; private set; }

    public ISession Session { get; private set; }

    public AuthoringServices Authoring { get; private set; }

    public bool SignedIn { get; set; } = true;

    public string UserId { get; set; } = "kim";

    /// <summary>
    /// Gets or sets which survey operations the caller may do; all by default.
    /// </summary>
    public Func<Survey, SurveyOperation, bool> Allow { get; set; } = (_, _) => true;

    /// <summary>
    /// Gets or sets which global permissions the caller has; all by default.
    /// </summary>
    public Func<Permission, bool> AllowPermission { get; set; } = _ => true;

    public List<(string Event, SurveyAuditEntry Entry)> Audit { get; } = [];

    public static async Task<SurveyAuthoringToolContext> CreateAsync()
    {
        var context = new SurveyAuthoringToolContext
        {
            Harness = await AuthoringSurveyHarness.CreateAsync(),
        };

        context.Session = context.Harness.Store.CreateSession();
        context.Authoring = context.Harness.CreateServices(context.Session);

        return context;
    }

    /// <summary>
    /// Creates a survey with the two-page test draft and commits it.
    /// </summary>
    public async Task<Survey> CreateSurveyAsync(string title = "Pub", SurveyDefinition definition = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var survey = await Authoring.Manager.CreateSurveyAsync(new SurveyCreateRequest { Title = title, Definition = definition ?? AuthoringDefinitions.TwoPages() }, cancellationToken);

        survey.NoDefaultWebLink = true;
        await Authoring.SurveyStore.UpdateAsync(survey, cancellationToken);

        // Keep the survey attached while the test arranges its draft. ReloadAsync commits before reading in a fresh session.
        await Session.FlushAsync(cancellationToken);

        return survey;
    }

    /// <summary>
    /// Reads a survey again from a new session, as the next request would.
    /// </summary>
    public async Task<Survey> ReloadAsync(string surveyId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Session.SaveChangesAsync(cancellationToken);
        await using var session = Harness.Store.CreateSession();

        return await new SurveyStore(session).FindByIdAsync(surveyId, cancellationToken);
    }

    public ServiceProvider BuildServices()
    {
        var user = SignedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId)], "Test"))
            : new ClaimsPrincipal(new ClaimsIdentity());
        var authorizationService = new Mock<IAuthorizationService>();

        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => AllowPermission(requirement.Permission))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var sanitizer = new Mock<IHtmlSanitizerService>();

        sanitizer.Setup(service => service.Sanitize(It.IsAny<string>())).Returns((string html) => html);

        var clock = new Mock<IClock>();

        clock.Setup(service => service.UtcNow).Returns(() => Harness.Now);

        var services = new ServiceCollection();

        services.AddLocalization();
        services.AddMvcCore().AddDataAnnotations();
        services.AddEditorDisplayManagement();
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } });
        services.AddSingleton(authorizationService.Object);
        services.AddSingleton<ISurveyAuthorizationService>(new DelegatedAuthorization(this));
        services.AddSingleton(sanitizer.Object);
        services.AddSingleton(clock.Object);
        services.AddSingleton<ILocalClock>(new NewYorkClock(() => Harness.Now));
        services.AddSingleton<IDistributedCache>(_cache);
        services.AddSingleton<IDistributedLock>(_locks);
        services.AddSingleton<ISurveyAuditTrail>(new RecordingAuditTrail(Audit));

        services.AddSingleton(Session);
        services.AddSingleton<ISurveyManager>(Authoring.Manager);
        services.AddSingleton(Authoring.Manager);
        services.AddSingleton<ISurveyPublisher>(Authoring.Publisher);
        services.AddSingleton<ISurveyDefinitionValidator>(Authoring.Validator);
        services.AddSingleton(Authoring.Registry);
        services.AddSingleton(Authoring.DraftEditor);
        services.AddSingleton(Authoring.SurveyStore);
        services.AddSingleton(Authoring.VersionStore);
        services.AddSingleton(Authoring.CollectorStore);
        services.AddSingleton(new QuestionBankStore(Session));
        services.AddSingleton(new SurveyResponseStore(Session));
        services.AddSingleton<ISurveyResponseQueries>(new SurveyResponseQueries(Session));
        services.AddSingleton(provider => new SurveyAnonymousGroups(new SurveyResultsQueries(Session), provider));
        services.AddSingleton(new SurveyAnonymitySecrets(new EphemeralDataProtectionProvider(), Authoring.SurveyStore, NullLogger<SurveyAnonymitySecrets>.Instance));

        services.AddScoped<SurveyDesignerContext>();
        services.AddScoped<SurveyDesignerEditors>();
        services.AddScoped<SurveyDraftPageEditor>();
        services.AddScoped<SurveyLogicDescriber>();
        services.AddScoped<SurveyAccessEditor>();
        services.AddScoped<SurveyAnonymitySecretReset>();
        services.AddScoped<SurveyTemplateCatalog>();

        // The designer's question and settings editors, and the access and settings page, as the Surveys module registers them.
        services.AddScoped<IDisplayDriver<SurveyQuestion>, SurveyQuestionCommonDisplayDriver>();
        services.AddScoped<IDisplayDriver<SurveyQuestion>, SurveyChoicesDisplayDriver>();
        services.AddScoped<IDisplayDriver<SurveyQuestion>, SurveyValidationDisplayDriver>();
        services.AddScoped<IDisplayDriver<SurveyQuestion>, SurveyScoringDisplayDriver>();
        services.AddScoped<IDisplayDriver<SurveyDefinition>, SurveyDefinitionGeneralDisplayDriver>();
        services.AddScoped<IDisplayDriver<SurveyDefinition>, SurveyDefinitionScoringDisplayDriver>();
        services.AddScoped<IDisplayDriver<SurveyDefinition>, SurveyDefinitionVariablesDisplayDriver>();
        services.AddScoped<IDisplayDriver<Survey>, SurveyDetailsDisplayDriver>();
        services.AddScoped<IDisplayDriver<Survey>, SurveyAccessDisplayDriver>();

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Runs a tool with JSON arguments, such as <c>{ "survey": "pub" }</c>.
    /// </summary>
    public async Task<string> InvokeAsync(AIFunction tool, string json)
    {
        await using var services = BuildServices();
        var arguments = new AIFunctionArguments { Services = services };

        foreach (var property in JsonElement.Parse(json).EnumerateObject())
        {
            arguments[property.Name] = property.Value.Clone();
        }

        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        return Assert.IsType<string>(result);
    }

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        await Harness.DisposeAsync();
    }

    private sealed class DelegatedAuthorization(SurveyAuthoringToolContext context) : ISurveyAuthorizationService
    {
        public Task<bool> AuthorizeAsync(ClaimsPrincipal user, Survey survey, SurveyOperation operation, CancellationToken cancellationToken = default)
            => Task.FromResult(user?.Identity?.IsAuthenticated == true && context.Allow(survey, operation));
    }

    // The site's time zone is New York; the access page converts its times with it.
    private sealed class NewYorkClock(Func<DateTime> utcNow) : ILocalClock
    {
        private const string ZoneId = "America/New_York";

        private readonly RuntimeTimeZoneLocalClock _clock = new(ZoneId, utcNow);

        public Task<DateTimeOffset> GetLocalNowAsync()
            => _clock.GetLocalNowAsync();

        public Task<ITimeZone> GetLocalTimeZoneAsync()
            => Task.FromResult(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == ZoneId));

        public Task<DateTimeOffset> ConvertToLocalAsync(DateTimeOffset utcDateTime)
            => _clock.ConvertToLocalAsync(utcDateTime);

        public Task<DateTime> ConvertToUtcAsync(DateTime dateTimeLocal)
            => _clock.ConvertToUtcAsync(dateTimeLocal);
    }

    private sealed class RecordingAuditTrail(List<(string Event, SurveyAuditEntry Entry)> entries) : ISurveyAuditTrail
    {
        public Task RecordAsync(string eventName, SurveyAuditEntry entry, CancellationToken cancellationToken = default)
        {
            entries.Add((eventName, entry));

            return Task.CompletedTask;
        }
    }
}
