using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Learning.Programs;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Users;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Programs;

/// <summary>
/// A Learning Programs harness for the AI tools: the programs harness with the tool doubles (caller, people, New York
/// clock), the module's services, protected evidence files kept in memory, a staff tree and a content manager that
/// returns the harness's paths and courses, one by one or together.
/// </summary>
internal sealed class ProgramsToolHarness : IAsyncDisposable
{
    private ProgramsToolHarness(ProgramsHarness programs, LearningPeople people, InMemoryEvidence evidence, Dictionary<string, StaffMember> staff, Dictionary<string, List<StaffMember>> reports)
    {
        Programs = programs;
        People = people;
        Evidence = evidence;
        Staff = staff;
        Reports = reports;
    }

    public ProgramsHarness Programs { get; }

    public LearningPeople People { get; }

    public InMemoryEvidence Evidence { get; }

    public Dictionary<string, StaffMember> Staff { get; }

    public Dictionary<string, List<StaffMember>> Reports { get; }

    /// <summary>
    /// Gets the content items the tools created, as the content manager's CreateAsync stored them.
    /// </summary>
    public List<ContentItem> Created { get; private init; } = [];

    /// <summary>
    /// Gets the ids the tools opened a draft of, which the site stores even when nothing is changed after it.
    /// </summary>
    public List<string> DraftsOpened { get; private init; } = [];

    /// <summary>
    /// Gets the ids the tools published.
    /// </summary>
    public List<string> Published { get; private init; } = [];

    public global::CrestApps.OrchardCore.Tests.Calendars.CalendarTestHarness Harness => Programs.Inner.Harness;

    public static async Task<ProgramsToolHarness> CreateAsync()
    {
        ProgramsHarness programs = null;
        var people = new LearningPeople();
        var evidence = new InMemoryEvidence();
        var staff = new Dictionary<string, StaffMember>(StringComparer.Ordinal);
        var reports = new Dictionary<string, List<StaffMember>>(StringComparer.Ordinal);

        var created = new List<ContentItem>();
        var draftsOpened = new List<string>();
        var published = new List<string>();

        programs = await ProgramsHarness.CreateAsync(services =>
        {
            AddToolServices(services, people);
            services.AddScoped<RequiredLearningAdmin>();
            services.AddScoped<LearningPathAdmin>();
            services.AddScoped<CourseContentSaver>();
            services.AddScoped<MyRequiredLearningReader>();
            services.AddScoped<TeamLearningReader>();
            services.AddSingleton<IProtectedFileStore<RequiredLearningEvidence>>(evidence);
            services.RemoveAll<LearnerUserLookup>();
            services.AddScoped<LearnerUserLookup, NamedLookup>();
            services.RemoveAll<IContentManager>();
            services.AddSingleton(_ => ContentManager(() => programs, created, draftsOpened, published));

            var members = new Mock<IStaffMemberManager>();
            members.Setup(manager => manager.FindByUserIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string userId, CancellationToken _) => staff.TryGetValue(userId ?? string.Empty, out var member) ? member : null);
            services.AddSingleton(members.Object);

            var hierarchy = new Mock<IStaffHierarchy>();
            hierarchy.Setup(tree => tree.GetReportsAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, bool _, CancellationToken _) => reports.TryGetValue(id, out var list) ? list : []);
            services.AddSingleton(hierarchy.Object);
        });

        people.Set("ana", "Ana Ruiz", "ana@contoso.com");
        people.Set("ben", "Ben Cole", "ben@contoso.com");
        people.Set("cid", "Cid Moss", "cid@contoso.com");
        people.Set("boss", "Bo Sanders", "boss@contoso.com");

        return new ProgramsToolHarness(programs, people, evidence, staff, reports) { Created = created, DraftsOpened = draftsOpened, Published = published };
    }

    public ValueTask DisposeAsync()
        => Programs.Inner.DisposeAsync();

    private static IContentManager ContentManager(Func<ProgramsHarness> programs, List<ContentItem> created, List<string> draftsOpened, List<string> published)
    {
        var manager = new Mock<IContentManager>();

        manager.Setup(value => value.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        manager.Setup(value => value.PublishAsync(It.IsAny<ContentItem>()))
            .Callback((ContentItem item) => published.Add(item.ContentItemId))
            .ReturnsAsync(true);
        manager.Setup(value => value.NewAsync(It.IsAny<string>()))
            .ReturnsAsync((string type) => new ContentItem { ContentType = type, ContentItemId = "new" + (created.Count + 1) });
        manager.Setup(value => value.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()))
            .Callback((ContentItem item, VersionOptions options) =>
            {
                item.Published = options.IsPublished;
                item.Latest = true;
                created.Add(item);
            })
            .ReturnsAsync(true);

        manager.Setup(value => value.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions options) =>
            {
                if (options.IsDraftRequired)
                {
                    draftsOpened.Add(id);
                }

                var item = Find(programs(), id);

                // An item with a pending draft keeps its published version apart; one never published has none.
                return options.IsPublished && item is { Published: false }
                    ? Find(programs(), id + "-published")
                    : item;
            });
        manager.Setup(value => value.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((IEnumerable<string> ids, VersionOptions _) => ids.Select(id => Find(programs(), id)).Where(item => item is not null).ToArray());

        return manager.Object;
    }

    private static ContentItem Find(ProgramsHarness programs, string id)
    {
        try
        {
            return programs.Path(id);
        }
        catch (KeyNotFoundException)
        {
        }

        try
        {
            return programs.Inner.Courses.Get(id);
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds a user by user name as the site does: here the user name is the user id.
    /// </summary>
    private sealed class NamedLookup : LearnerUserLookup
    {
        public NamedLookup(IUserSearchService userSearchService, UserManager<IUser> userManager)
            : base(userSearchService, userManager)
        {
        }

        public override Task<string> FindUserIdAsync(string userName)
            => Task.FromResult(userName is "ana" or "ben" or "cid" or "dee" or "boss" ? userName : null);

        public override Task<IDictionary<string, string>> GetUserNamesAsync(IEnumerable<string> userIds)
            => Task.FromResult<IDictionary<string, string>>(userIds.Where(id => id is not null).Distinct(StringComparer.Ordinal).ToDictionary(id => id, id => id, StringComparer.Ordinal));
    }
}

/// <summary>
/// Protected evidence files kept in memory, with what was deleted.
/// </summary>
internal sealed class InMemoryEvidence : IProtectedFileStore<RequiredLearningEvidence>
{
    private int _next;

    public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

    public List<string> Deleted { get; } = [];

    public Task<ProtectedFile> SaveAsync(string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        var id = "file-" + Interlocked.Increment(ref _next);

        Files[id] = fileName;

        return Task.FromResult(new ProtectedFile(id, fileName, content?.Length ?? 0));
    }

    public Task<ProtectedFile> FindAsync(string fileId, CancellationToken cancellationToken = default)
        => Task.FromResult(Files.TryGetValue(fileId, out var name) ? new ProtectedFile(fileId, name, 0) : null);

    public Task<Stream> OpenAsync(string fileId, CancellationToken cancellationToken = default)
        => Task.FromResult<Stream>(new MemoryStream());

    public Task<bool> DeleteAsync(string fileId, CancellationToken cancellationToken = default)
    {
        Deleted.Add(fileId);

        return Task.FromResult(Files.Remove(fileId));
    }
}
