using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The Surveys runtime harness with the services the survey distribution tools use: the collector editor, the
/// invitation list manager with a recording sender and an opt-out list, and the accommodation editor. The signed-in user
/// may do the survey operations a test grants, and the site's time zone is New York.
/// </summary>
internal sealed class SurveyDistributionToolHarness : IAsyncDisposable
{
    public const string UserId = "kim-id";
    public const string TimeZoneId = "America/New_York";

    private SurveyDistributionToolHarness(RuntimeTestHarness runtime)
    {
        Runtime = runtime;
    }

    public RuntimeTestHarness Runtime { get; }

    /// <summary>
    /// Gets the operations the signed-in user may do on every survey.
    /// </summary>
    public HashSet<SurveyOperation> Operations { get; } = [];

    /// <summary>
    /// Gets the site-wide permissions the signed-in user has, by name.
    /// </summary>
    public HashSet<string> Permissions { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the users of the site: user name to id.
    /// </summary>
    public Dictionary<string, string> Users { get; } = new(StringComparer.OrdinalIgnoreCase) { ["kim"] = UserId, ["lee"] = "lee-id", ["ana"] = "ana-id" };

    /// <summary>
    /// Gets the members of each user audience.
    /// </summary>
    public Dictionary<string, string[]> Audiences { get; } = new(StringComparer.Ordinal) { ["staff"] = ["lee-id", "ana-id"] };

    public RecordingInvitationSender Sender { get; } = new();

    public List<(string EventName, SurveyAuditEntry Entry)> AuditEntries { get; } = [];

    public static async Task<SurveyDistributionToolHarness> StartAsync()
    {
        var state = new State();
        var runtime = await RuntimeTestHarness.CreateAsync(state.Configure);
        var harness = new SurveyDistributionToolHarness(runtime);

        state.Harness = harness;

        return harness;
    }

    /// <summary>
    /// Runs a tool as the signed-in user, in its own scope, and saves the scope's session.
    /// </summary>
    public Task<string> InvokeAsync(AIFunction tool, params (string Name, object Value)[] arguments)
        => InvokeAsAsync(tool, User(UserId), arguments);

    /// <summary>
    /// Runs a tool as a principal, in its own scope, and saves the scope's session.
    /// </summary>
    public Task<string> InvokeAsAsync(AIFunction tool, ClaimsPrincipal principal, params (string Name, object Value)[] arguments)
        => Runtime.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = principal, RequestServices = services };

            var values = new AIFunctionArguments { Services = services };

            foreach (var (name, value) in arguments)
            {
                values[name] = value is null ? null : JsonSerializer.SerializeToElement(value);
            }

            var result = await tool.InvokeAsync(values, TestContext.Current.CancellationToken);

            return Assert.IsType<string>(result);
        });

    public static ClaimsPrincipal User(string userId)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, userId)], "Test"));

    public static ClaimsPrincipal Anonymous()
        => new(new ClaimsIdentity());

    public Task<Survey> PublishAsync(Action<Survey> configure = null)
        => Runtime.PublishAsync(RuntimeSurveys.Definition(RuntimeSurveys.Page("p1", RuntimeSurveys.Text("q1"))), configure);

    public Task<SurveyCollector> AddCollectorAsync(Survey survey, string kind, Action<SurveyCollector> configure = null)
        => Runtime.RunAsync(async services =>
        {
            var collector = new SurveyCollector
            {
                ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                SurveyId = survey.ItemId,
                Kind = kind,
                Name = kind,
                Token = "tok" + Guid.NewGuid().ToString("N"),
                Status = CollectorStatus.Open,
            };

            configure?.Invoke(collector);
            await services.GetRequiredService<SurveyCollectorStore>().CreateAsync(collector, TestContext.Current.CancellationToken);

            return collector;
        });

    public Task<T> ReadAsync<T>(Func<IServiceProvider, Task<T>> read)
        => Runtime.RunAsync(read);

    public ValueTask DisposeAsync()
        => Runtime.DisposeAsync();

    private sealed class State
    {
        public SurveyDistributionToolHarness Harness { get; set; }

        public void Configure(IServiceCollection services)
        {
            var site = new SiteSettings { TimeZoneId = TimeZoneId };
            site.Put(new SurveySettings { InvitationEmailsPerDay = 1000 });
            var siteService = new Mock<ISiteService>();
            siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

            services.RemoveAll<ISiteService>();
            services.AddSingleton(siteService.Object);
            services.RemoveAll<ILocalClock>();
            services.AddSingleton<ILocalClock>(provider => new NewYorkLocalClock(() => provider.GetRequiredService<IClock>().UtcNow));

            services.AddSurveysInvitations();
            services.AddSingleton<ISurveyInvitationSender>(_ => Harness.Sender);
            services.AddSurveyInvitationRecipientPolicy<OptOutPolicy>();

            services.TryAddScoped<SurveyCollectorManager>();
            services.TryAddScoped<SurveyCollectorEditor>();
            services.TryAddScoped<SurveyLinkService>();
            services.TryAddScoped<ISurveyOverrideService, SurveyOverrideService>();
            services.TryAddScoped<SurveyOverrideEditor>();
            services.AddSingleton(Mock.Of<ISurveyScoringEventDispatcher>());
            services.TryAddScoped<SurveyResultsQueries>();
            services.TryAddScoped<SurveyAnonymousGroups>();

            services.AddScoped<ISurveyManager>(provider =>
            {
                var store = provider.GetRequiredService<SurveyStore>();
                var manager = new Mock<ISurveyManager>();
                manager.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .Returns((string id, CancellationToken cancellationToken) => store.FindByIdAsync(id, cancellationToken));
                manager.Setup(value => value.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .Returns((string name, CancellationToken cancellationToken) => store.FindByNameAsync(name, cancellationToken));

                return manager.Object;
            });

            services.AddSingleton<ISurveyAuthorizationService>(_ => new GrantedOperations(Harness));
            services.AddSingleton<IAuthorizationService>(_ => new GrantedPermissions(Harness));
            services.AddScoped(_ => UserManagerOf(Harness));
            services.AddSingleton<IUserAudienceService>(_ => AudienceServiceOf(Harness));
            services.AddSingleton<ISurveyAuditTrail>(_ => new RecordingAuditTrail(Harness));
            services.AddSingleton<IUserSearchService>(_ => UserSearchOf(Harness));
        }
    }

    private static UserManager<IUser> UserManagerOf(SurveyDistributionToolHarness harness)
    {
        var manager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        manager.Setup(value => value.FindByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => harness.Users.ContainsKey(name) ? new TestUser { UserName = name } : null);
        manager.Setup(value => value.GetUserIdAsync(It.IsAny<IUser>()))
            .ReturnsAsync((IUser user) => harness.Users[user.UserName]);

        return manager.Object;
    }

    private static IUserAudienceService AudienceServiceOf(SurveyDistributionToolHarness harness)
    {
        var audiences = new Mock<IUserAudienceService>();

        audiences.Setup(value => value.ListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => harness.Audiences.Keys.Select(name => new UserAudienceSummary(name, name, true)).ToList());
        audiences.Setup(value => value.GetMembersAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, int skip, int take, CancellationToken _) =>
            {
                var members = harness.Audiences.GetValueOrDefault(name) ?? [];

                return ((int, IReadOnlyList<string>))(members.Length, members.Skip(skip).Take(take).ToList());
            });

        return audiences.Object;
    }

    private static IUserSearchService UserSearchOf(SurveyDistributionToolHarness harness)
    {
        var search = new Mock<IUserSearchService>();

        search.Setup(value => value.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => harness.Users
                .Where(user => ids.Contains(user.Value))
                .Select(user => new UserSearchResult { UserId = user.Value, UserName = user.Key })
                .ToList());

        return search.Object;
    }

    private sealed class TestUser : IUser
    {
        public string UserName { get; set; }
    }

    private sealed class GrantedOperations : ISurveyAuthorizationService
    {
        private readonly SurveyDistributionToolHarness _harness;

        public GrantedOperations(SurveyDistributionToolHarness harness)
        {
            _harness = harness;
        }

        public Task<bool> AuthorizeAsync(ClaimsPrincipal user, Survey survey, SurveyOperation operation, CancellationToken cancellationToken = default)
            => Task.FromResult(user?.Identity?.IsAuthenticated == true && survey is not null && _harness.Operations.Contains(operation));
    }

    private sealed class GrantedPermissions : IAuthorizationService
    {
        private readonly SurveyDistributionToolHarness _harness;

        public GrantedPermissions(SurveyDistributionToolHarness harness)
        {
            _harness = harness;
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(requirements.OfType<PermissionRequirement>().All(requirement => _harness.Permissions.Contains(requirement.Permission.Name))
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());
    }

    private sealed class RecordingAuditTrail : ISurveyAuditTrail
    {
        private readonly SurveyDistributionToolHarness _harness;

        public RecordingAuditTrail(SurveyDistributionToolHarness harness)
        {
            _harness = harness;
        }

        public Task RecordAsync(string eventName, SurveyAuditEntry entry, CancellationToken cancellationToken = default)
        {
            _harness.AuditEntries.Add((eventName, entry));

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Refuses every address that starts with "optout", as an unsubscribe list does.
    /// </summary>
    private sealed class OptOutPolicy : ISurveyInvitationRecipientPolicy
    {
        public Task<bool?> HasOptedOutAsync(Survey survey, SurveyInvitation invitation, CancellationToken cancellationToken = default)
            => Task.FromResult<bool?>(invitation.Email?.StartsWith("optout", StringComparison.OrdinalIgnoreCase) == true);
    }

    /// <summary>
    /// A local clock in New York, whose time zone the lenient conversion reads.
    /// </summary>
    private sealed class NewYorkLocalClock : ILocalClock
    {
        private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        private readonly Func<DateTime> _utcNow;

        public NewYorkLocalClock(Func<DateTime> utcNow)
        {
            _utcNow = utcNow;
        }

        public Task<DateTimeOffset> GetLocalNowAsync()
            => ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(_utcNow(), DateTimeKind.Utc)));

        public Task<ITimeZone> GetLocalTimeZoneAsync()
            => Task.FromResult(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == TimeZoneId));

        public Task<DateTimeOffset> ConvertToLocalAsync(DateTimeOffset utcDateTime)
            => Task.FromResult(TimeZoneInfo.ConvertTime(utcDateTime, _zone));

        public Task<DateTime> ConvertToUtcAsync(DateTime dateTimeLocal)
            => Task.FromResult(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dateTimeLocal, DateTimeKind.Unspecified), _zone));
    }
}

/// <summary>
/// An invitation sender that can e-mail and records every e-mail it sends.
/// </summary>
internal sealed class RecordingInvitationSender : ISurveyInvitationSender
{
    public List<(string Email, string UserId, bool IsReminder)> Sent { get; } = [];

    public bool CanSendEmail { get; set; } = true;

    public Task<SurveyInvitationDelivery> SendAsync(Survey survey, SurveyCollector collector, SurveyInvitation invitation, string link, bool isReminder, CancellationToken cancellationToken = default)
    {
        lock (Sent)
        {
            Sent.Add((invitation.Email, invitation.UserId, isReminder));
        }

        return Task.FromResult(SurveyInvitationDelivery.Delivered);
    }
}
