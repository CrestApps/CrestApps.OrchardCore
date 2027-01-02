using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.YesSql.Core.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Records;

/// <summary>
/// Typed record links on a real SQLite store: one link per pair and kind in either direction, the inverse kind read
/// from the other record, both records' view checks, registered kinds only, and unlinking from either end.
/// </summary>
public sealed class RecordLinkServiceTests
{
    private static readonly RecordRef _problem = new("Ticket", "t-problem");
    private static readonly RecordRef _incident = new("Ticket", "t-incident");
    private static readonly RecordRef _asset = new("Asset", "a-forklift");
    private static readonly RecordRef _secretAsset = new("Asset", "a-secret");

    [Fact]
    public async Task Link_SameTripleTwice_StoresOnce()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        var first = await harness.RunAsync(services => Links(services).LinkAsync(_incident, _problem, "Problem", User("ana"), TestContext.Current.CancellationToken));
        var again = await harness.RunAsync(services => Links(services).LinkAsync(_incident, _problem, "Problem", User("ana"), TestContext.Current.CancellationToken));
        var inverse = await harness.RunAsync(services => Links(services).LinkAsync(_problem, _incident, "Incident", User("ana"), TestContext.Current.CancellationToken));
        var stored = await harness.RunAsync(services => services.GetRequiredService<IRecordLinkStore>().ListPageAsync(0, 10, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.True(first.Succeeded);
        Assert.True(first.Changed);
        Assert.False(again.Changed);
        Assert.False(inverse.Changed);
        Assert.Equal(first.Link.ItemId, again.Link.ItemId);
        Assert.Equal(first.Link.ItemId, inverse.Link.ItemId);
        Assert.Single(stored);
    }

    [Fact]
    public async Task List_FromTarget_ReturnsInverseKind()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await harness.RunAsync(services => Links(services).LinkAsync(_incident, _problem, "Problem", User("ana"), TestContext.Current.CancellationToken));
        await harness.RunAsync(services => Links(services).LinkAsync(_incident, _asset, "Related", User("ana"), TestContext.Current.CancellationToken));

        // Act
        var fromProblem = await harness.RunAsync(services => Links(services).GetLinksAsync(_problem, User("ana"), TestContext.Current.CancellationToken), commit: false);
        var fromIncident = await harness.RunAsync(services => Links(services).GetLinksAsync(_incident, User("ana"), TestContext.Current.CancellationToken), commit: false);
        var fromAsset = await harness.RunAsync(services => Links(services).GetLinksAsync(_asset, User("ana"), TestContext.Current.CancellationToken), commit: false);

        // Assert
        var problemView = Assert.Single(fromProblem);
        Assert.Equal("Incident", problemView.Kind);
        Assert.Equal(_incident, problemView.Record);
        Assert.True(problemView.IsInverse);
        Assert.Equal(["Problem", "Related"], fromIncident.Select(view => view.Kind).Order(StringComparer.Ordinal));
        Assert.All(fromIncident, view => Assert.False(view.IsInverse));
        Assert.Equal("Related", Assert.Single(fromAsset).Kind);
    }

    [Fact]
    public async Task Link_WithoutViewPermissionOnTarget_IsRefused()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        var refused = await harness.RunAsync(services => Links(services).LinkAsync(_incident, _secretAsset, "Related", User("ana"), TestContext.Current.CancellationToken));
        var allowed = await harness.RunAsync(services => Links(services).LinkAsync(_incident, _secretAsset, "Related", User("boss"), TestContext.Current.CancellationToken));
        var listedForAna = await harness.RunAsync(services => Links(services).GetLinksAsync(_incident, User("ana"), TestContext.Current.CancellationToken), commit: false);
        var unlinkByAna = await harness.RunAsync(services => Links(services).UnlinkAsync(_incident, _secretAsset, "Related", User("ana"), TestContext.Current.CancellationToken));
        var anonymous = await harness.RunAsync(services => Links(services).LinkAsync(_incident, _asset, "Related", new ClaimsPrincipal(new ClaimsIdentity()), TestContext.Current.CancellationToken));

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Null(refused.Link);
        Assert.True(allowed.Succeeded);
        Assert.Empty(listedForAna);
        Assert.False(unlinkByAna.Succeeded);
        Assert.False(anonymous.Succeeded);
    }

    [Fact]
    public async Task Link_UnknownKind_IsRefused()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        var unknown = await harness.RunAsync(services => Links(services).LinkAsync(_incident, _asset, "Sibling", User("ana"), TestContext.Current.CancellationToken));
        var self = await harness.RunAsync(services => Links(services).LinkAsync(_incident, _incident, "Related", User("ana"), TestContext.Current.CancellationToken));
        var unknownSource = await harness.RunAsync(services => Links(services).LinkAsync(_incident, new RecordRef("Invoice", "i-1"), "Related", User("ana"), TestContext.Current.CancellationToken));
        var stored = await harness.RunAsync(services => services.GetRequiredService<IRecordLinkStore>().ListPageAsync(0, 10, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.False(unknown.Succeeded);
        Assert.False(self.Succeeded);
        Assert.False(unknownSource.Succeeded);
        Assert.Empty(stored);
    }

    [Fact]
    public async Task Unlink_RemovesBothDirections()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await harness.RunAsync(services => Links(services).LinkAsync(_incident, _problem, "Problem", User("ana"), TestContext.Current.CancellationToken));

        // Act
        var removed = await harness.RunAsync(services => Links(services).UnlinkAsync(_problem, _incident, "Incident", User("ana"), TestContext.Current.CancellationToken));
        var fromProblem = await harness.RunAsync(services => Links(services).GetLinksAsync(_problem, User("ana"), TestContext.Current.CancellationToken), commit: false);
        var fromIncident = await harness.RunAsync(services => Links(services).GetLinksAsync(_incident, User("ana"), TestContext.Current.CancellationToken), commit: false);
        var exists = await harness.RunAsync(services => Links(services).ExistsAsync(_incident, _problem, "Problem", TestContext.Current.CancellationToken), commit: false);
        var observer = harness.Services.GetRequiredService<RecordingLinkObserver>();

        // Assert
        Assert.True(removed.Succeeded);
        Assert.True(removed.Changed);
        Assert.Empty(fromProblem);
        Assert.Empty(fromIncident);
        Assert.False(exists);
        Assert.Equal(["Linked", "Unlinked"], observer.Changes);
    }

    [Fact]
    public void AddRecordLinkKind_RegistersTheInverse_AndKeepsTheFirstRegistration()
    {
        // Arrange
        var services = new ServiceCollection();

        services.AddRecordLinkKind("Parent", "Child", new LocalizationSource("Parent"), new LocalizationSource("Child"));
        services.AddRecordLinkKind("Parent", "Other", new LocalizationSource("Again"));
        services.AddRecordLinkKind("Child", "Parent", new LocalizationSource("Part of"));

        // Act
        var options = services.BuildServiceProvider().GetRequiredService<Microsoft.Extensions.Options.IOptions<RecordLinkOptions>>().Value;

        // Assert
        Assert.Equal("Child", options.InverseOf("parent"));
        Assert.Equal("Parent", options.InverseOf("Child"));
        Assert.Equal("Part of", options.Find("Child").DisplayName.Value);
        Assert.Equal("Unknown", options.InverseOf("Unknown"));
    }

    private static IRecordLinkService Links(IServiceProvider services)
        => services.GetRequiredService<IRecordLinkService>();

    private static ClaimsPrincipal User(string name)
        => CalendarTestHarness.User(name);

    private static Task<CalendarTestHarness> CreateAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddRecordLinks();
                services.AddRecordLinkKind("Related", "Related", new LocalizationSource("Related"));
                services.AddRecordLinkKind("Problem", "Incident", new LocalizationSource("Its problem"), new LocalizationSource("Incident"));
                services.AddSingleton<IRecordSource>(new FakeSource("Ticket", ["t-problem", "t-incident"]));
                services.AddSingleton<IRecordSource>(new FakeSource("Asset", ["a-forklift"], hiddenFromAllButBoss: ["a-secret"]));
                services.AddSingleton<RecordingLinkObserver>();
                services.AddScoped<IRecordLinkObserver>(provider => provider.GetRequiredService<RecordingLinkObserver>());
            },
            RecordLinkIndexSchema.CreateAsync,
            [new RecordLinkIndexProvider()],
            [RecordLinkConstants.CollectionName]);

    private sealed class FakeSource : IRecordSource
    {
        private readonly HashSet<string> _ids;
        private readonly HashSet<string> _bossOnly;

        public FakeSource(string kind, string[] ids, string[] hiddenFromAllButBoss = null)
        {
            Kind = kind;
            _ids = [.. ids];
            _bossOnly = [.. hiddenFromAllButBoss ?? []];
        }

        public string Kind { get; }

        [JsonIgnore]
        public LocalizationSource DisplayName => new(Kind);

        public Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult(user is not null);

        public Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RecordSummary>>([]);

        public Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, RecordSummary>>(ids.Where(id => _ids.Contains(id) || _bossOnly.Contains(id)).ToDictionary(id => id, id => new RecordSummary { Id = id, Title = id }));

        public Task<bool> CanViewAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
            => Task.FromResult(user?.Identity?.IsAuthenticated == true && (_ids.Contains(id) || (_bossOnly.Contains(id) && user.Identity.Name == "boss")));
    }

    private sealed class RecordingLinkObserver : IRecordLinkObserver
    {
        public List<string> Changes { get; } = [];

        public Task LinkedAsync(RecordLink link, CancellationToken cancellationToken = default)
        {
            Changes.Add("Linked");

            return Task.CompletedTask;
        }

        public Task UnlinkedAsync(RecordLink link, CancellationToken cancellationToken = default)
        {
            Changes.Add("Unlinked");

            return Task.CompletedTask;
        }
    }
}
