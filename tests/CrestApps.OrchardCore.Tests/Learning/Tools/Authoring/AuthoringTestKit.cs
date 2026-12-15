using OrchardCore.ContentManagement.Handlers;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Lists.Indexes;
using OrchardCore.Lists.Models;
using YesSql;
using YesSql.Indexes;
using YesSql.Sql;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Authoring;

/// <summary>
/// Courses and their items for the course authoring tools: the Learning harness with the content item and contained
/// item indexes, the course editors' services, and a content manager double that keeps one version per item, publishes
/// it, and records the drafts saved.
/// </summary>
internal sealed class AuthoringTestKit
{
    /// <summary>
    /// The name of the quiz type <see cref="Definitions"/> adds when asked: a course item type whose kind is answered
    /// through a survey.
    /// </summary>
    public const string QuizType = "QuizLesson";

    /// <summary>
    /// The course item kind of the quiz type.
    /// </summary>
    public const string QuizKind = "Quiz";

    private int _newItems;

    private AuthoringTestKit()
    {
    }

    public CalendarTestHarness Harness { get; private set; }

    public InMemoryCourses Courses { get; private set; }

    public LearningPeople People { get; private set; }

    /// <summary>
    /// Enrolls a person in a course by hand.
    /// </summary>
    public async Task EnrollAsync(string userId, string courseId = "course1")
    {
        var result = await Harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = userId,
            CourseId = courseId,
            Source = LearningConstants.EnrollmentSources.Manual,
            SourceId = "seed-" + userId,
            Actor = "seed",
        }));

        Assert.True(result.Succeeded, result.ErrorCode);
    }

    public Dictionary<string, ContentItem> Items { get; } = new(StringComparer.Ordinal);

    public List<string> PublishedIds { get; } = [];

    public List<string> DraftIds { get; } = [];

    public Mock<IContentManager> Content { get; } = new();

    public static async Task<AuthoringTestKit> CreateAsync(Action<IServiceCollection> configure = null)
    {
        var kit = new AuthoringTestKit();
        LearningPeople people = null;
        var (harness, courses, _) = await LearningTestHarness.CreateAsync(
            services =>
            {
                people = AddToolServices(services);
                services.RemoveAll<IContentManager>();
                services.AddSingleton(kit.ContentManager());
                services.RemoveAll<IContentDefinitionManager>();
                services.AddSingleton(Definitions());
                services.AddScoped<CourseEditorOptions>();
                services.AddScoped<CourseSettingsEditor>();
                services.AddScoped<CourseOutlineEditor>();
                services.AddScoped<CourseItemSettingsEditor>();
                services.AddScoped<CourseContentSaver>();
                configure?.Invoke(services);
            },
            CreateIndexesAsync,
            [new ContentItemIndexProvider(), new ContainedItemIndexProvider()]);

        people.Set("ann", "Ann Lee", "ann@contoso.com");
        people.Set("bob", "Bob Ray", "bob@contoso.com");
        courses.AddCourse("course1", title: "Safety");
        courses.AddItem("course1", "item1");

        kit.Harness = harness;
        kit.Courses = courses;
        kit.People = people;

        // course1 with item1 are stored for the indexes too.
        await kit.StoreAsync(courses.Get("course1"));
        await kit.StoreItemAsync("course1", "item1");

        return kit;
    }

    public async Task<ContentItem> AddCourseAsync(string id, string title, Action<CoursePart> configure = null)
    {
        var course = Courses.AddCourse(id, configure, title);

        await StoreAsync(course);

        return course;
    }

    public async Task<ContentItem> AddItemAsync(string courseId, string id, string sectionId = "s1", Action<CourseItemPart> configure = null)
    {
        Courses.AddItem(courseId, id, sectionId: sectionId, configure: configure);

        return await StoreItemAsync(courseId, id);
    }

    public Task<ContentItem> StoreItemAsync(string courseId, string id)
    {
        var item = Courses.Get(id);

        item.Alter<ContainedPart>(part =>
        {
            part.ListContentItemId = courseId;
            part.ListContentType = LearningConstants.ContentTypes.Course;
        });

        return StoreAsync(item);
    }

    public async Task<ContentItem> StoreAsync(ContentItem item)
    {
        Items[item.ContentItemId] = item;

        await Harness.RunAsync(services => services.GetRequiredService<ISession>().SaveAsync(item));

        return item;
    }

    private IContentManager ContentManager()
    {
        var manager = Content;

        manager
            .Setup(content => content.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions options) =>
            {
                if (id is null || !Items.TryGetValue(id, out var item) || (options.IsPublished && !item.Published))
                {
                    return null;
                }

                // A draft is a copy: it reaches the store only when it is published or saved, as a new version does.
                return options.IsDraftRequired ? Copy(item) : item;
            });
        manager
            .Setup(content => content.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((IEnumerable<string> ids, VersionOptions options) => ids.Where(Items.ContainsKey).Select(id => Items[id]).ToList());
        manager
            .Setup(content => content.NewAsync(It.IsAny<string>()))
            .ReturnsAsync((string type) => new ContentItem { ContentType = type, ContentItemId = "new" + (Items.Count + ++_newItems) });
        manager
            .Setup(content => content.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()))
            .Callback((ContentItem item, VersionOptions options) =>
            {
                item.Published = options.IsPublished;
                item.Latest = true;
                Items[item.ContentItemId] = item;
                (options.IsPublished ? PublishedIds : DraftIds).Add(item.ContentItemId);
            })
            .ReturnsAsync(true);
        manager
            .Setup(content => content.ValidateAsync(It.IsAny<ContentItem>()))
            .ReturnsAsync(new ContentValidateResult());
        manager
            .Setup(content => content.PublishAsync(It.IsAny<ContentItem>()))
            .Callback<ContentItem>(item =>
            {
                item.Published = true;
                Items[item.ContentItemId] = item;
                PublishedIds.Add(item.ContentItemId);
            })
            .ReturnsAsync(true);
        manager
            .Setup(content => content.SaveDraftAsync(It.IsAny<ContentItem>()))
            .Callback<ContentItem>(item =>
            {
                Items[item.ContentItemId] = item;
                DraftIds.Add(item.ContentItemId);
            });

        return manager.Object;
    }

    private static ContentItem Copy(ContentItem item)
        => JsonSerializer.Deserialize<ContentItem>(JsonSerializer.Serialize(item, JOptions.Default), JOptions.Default);

    /// <summary>
    /// The course and page lesson types, and with <paramref name="withQuiz"/> a quiz type whose course item kind is
    /// <see cref="QuizKind"/>.
    /// </summary>
    public static IContentDefinitionManager Definitions(bool withQuiz = false)
    {
        var course = new ContentTypeDefinition(LearningConstants.ContentTypes.Course, "Course", [new ContentTypePartDefinition(nameof(CoursePart), new ContentPartDefinition(nameof(CoursePart)), [])], []);
        var lesson = new ContentTypeDefinition(LearningConstants.ContentTypes.PageLesson, "Page lesson",
        [
            new ContentTypePartDefinition(nameof(CourseItemPart), new ContentPartDefinition(nameof(CourseItemPart)), []),
            new ContentTypePartDefinition("HtmlBodyPart", new ContentPartDefinition("HtmlBodyPart"), []),
        ], []);
        var quiz = new ContentTypeDefinition(QuizType, "Quiz",
        [
            new ContentTypePartDefinition(nameof(CourseItemPart), new ContentPartDefinition(nameof(CourseItemPart)), new JsonObject
            {
                [nameof(CourseItemPartSettings)] = JObject.FromObject(new CourseItemPartSettings { Kind = QuizKind }),
            }),
            new ContentTypePartDefinition("HtmlBodyPart", new ContentPartDefinition("HtmlBodyPart"), []),
        ], []);
        var types = withQuiz ? new[] { course, lesson, quiz } : [course, lesson];
        var definitions = new Mock<IContentDefinitionManager>();

        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync(types);

        foreach (var type in types)
        {
            definitions.Setup(manager => manager.GetTypeDefinitionAsync(type.Name)).ReturnsAsync(type);
        }

        return definitions.Object;
    }

    private static async Task CreateIndexesAsync(ISchemaBuilder schema)
    {
        await schema.CreateMapIndexTableAsync<ContentItemIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentItemVersionId", column => column.WithLength(26))
            .Column<bool>("Latest")
            .Column<bool>("Published")
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<DateTime>("ModifiedUtc", column => column.Nullable())
            .Column<DateTime>("PublishedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc", column => column.Nullable())
            .Column<string>("Owner", column => column.Nullable().WithLength(255))
            .Column<string>("Author", column => column.Nullable().WithLength(255))
            .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));

        await schema.CreateMapIndexTableAsync<ContainedPartIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ListContentItemId", column => column.WithLength(26))
            .Column<string>("ListContentType", column => column.WithLength(255))
            .Column<int>("Order")
            .Column<bool>("Published")
            .Column<bool>("Latest")
            .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));
    }

    // Orchard Core's own provider needs its services; this one writes the same rows for the items the test saves.
    private sealed class ContainedItemIndexProvider : IndexProvider<ContentItem>
    {
        public override void Describe(DescribeContext<ContentItem> context)
            => context.For<ContainedPartIndex>()
                .When(contentItem => contentItem.Has<ContainedPart>())
                .Map(contentItem =>
                {
                    contentItem.TryGet<ContainedPart>(out var part);

                    return new ContainedPartIndex
                    {
                        ContentItemId = contentItem.ContentItemId,
                        ListContentItemId = part.ListContentItemId,
                        ListContentType = part.ListContentType,
                        Order = part.Order,
                        Published = contentItem.Published,
                        Latest = contentItem.Latest,
                        DisplayText = contentItem.DisplayText,
                    };
                });
    }
}
