using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Title.Models;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.StoreSetup;

/// <summary>
/// The setup guide's first course: started empty, or from a file a module reads, such as a learning package, which makes
/// the course, its item and its outline in one action. It is done once a course is published.
/// </summary>
internal sealed class FirstCourseSetupStep : IStoreSetupStep
{
    private const string TitleField = "title";
    private const string FileField = "file";

    private readonly CourseStarter _starter;
    private readonly CourseLookup _courses;
    private readonly ICourseFileImporter _importer;
    private readonly ISession _session;
    private readonly IAuthorizationService _authorizationService;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public FirstCourseSetupStep(
        CourseStarter starter,
        CourseLookup courses,
        IEnumerable<ICourseFileImporter> importers,
        ISession session,
        IAuthorizationService authorizationService,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<FirstCourseSetupStep> stringLocalizer)
    {
        _starter = starter;
        _courses = courses;
        _importer = importers.FirstOrDefault();
        _session = session;
        _authorizationService = authorizationService;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public string Name
        => "first-course";

    public int Order
        => 51;

    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var types = (await _courses.ListCourseTypesAsync()).ToArray();
        var published = types.Length == 0
            ? 0
            : await _session.QueryIndex<ContentItemIndex>(index => index.ContentType.IsIn(types) && index.Published).CountAsync(cancellationToken);

        if (published > 0)
        {
            return new StoreSetupStepDescription
            {
                Title = S["Add your first course"],
                Description = S["Your courses are in the catalog and on your home page. Add lessons, quizzes and more courses whenever you like."],
                IsDone = true,
                Status = S.Plural(published, "1 course is published.", "{0} courses are published."),
                Url = GetPath(new { area = "OrchardCore.Contents", controller = "Admin", action = "List", contentTypeId = LearningConstants.ContentTypes.Course }),
                UrlText = S["Courses"],
            };
        }

        if (await _courses.ListCoursesAsync(1, cancellationToken) is [var draft, ..])
        {
            return new StoreSetupStepDescription
            {
                Title = S["Add your first course"],
                Description = S["'{0}' is a draft, so only you see it. Add what people learn to its outline, then publish it.", draft.DisplayText],
                IsDone = false,
                Url = GetPath(new { area = "OrchardCore.Contents", controller = "Admin", action = "Edit", contentItemId = draft.ContentItemId }),
                UrlText = S["Open the course"],
            };
        }

        List<StoreSetupField> fields =
        [
            new StoreSetupField
            {
                Name = TitleField,
                Label = _importer is null ? S["Course title"] : S["Course title (optional)"],
                Required = _importer is null,
                Hint = _importer is null ? null : S["Leave it empty to use the title in the file."],
            },
        ];

        if (_importer is not null)
        {
            fields.Insert(0, new StoreSetupField { Name = FileField, Label = _importer.Label, Type = "file", Accept = _importer.AcceptedExtensions, Hint = _importer.Hint });
        }

        return new StoreSetupStepDescription
        {
            Title = S["Add your first course"],
            Description = _importer is null
                ? S["Name the course to start it as a draft, then add its lessons and publish it."]
                : S["Have a course from an authoring tool? Choose its file, and the course is ready to take. Starting from nothing? Enter only a title, then add the lessons and publish it."],
            IsDone = false,
            ActionText = S["Add the course"],
            Fields = fields,
        };
    }

    public async Task<StoreSetupActionResult> RunAsync(StoreSetupActionContext context, CancellationToken cancellationToken = default)
    {
        if (!await _authorizationService.AuthorizeAsync(context.User, LearningPermissions.ManageCourses))
        {
            return StoreSetupActionResult.Failure(S["You need the 'Manage courses' permission to add a course."]);
        }

        var title = context.GetValue(TitleField);

        if (title?.Length > TitleLength)
        {
            return StoreSetupActionResult.Failure(S["The title can be at most {0} characters.", TitleLength]);
        }

        if (_importer is not null && context.GetFile(FileField) is { } file)
        {
            return await ImportAsync(file, title, context, cancellationToken);
        }

        if (title is null)
        {
            return StoreSetupActionResult.Failure(_importer is null ? S["Enter the course's title."] : S["Choose a file, or enter a title to start an empty course."]);
        }

        await _starter.StartAsync(title, S["Getting started"]);

        return StoreSetupActionResult.Success(S["'{0}' was added as a draft. Open it to add its lessons, then publish it.", title]);
    }

    // The length of a content item's title in the index.
    private const int TitleLength = ContentItemIndex.MaxDisplayTextSize;

    private async Task<StoreSetupActionResult> ImportAsync(StoreSetupFile file, string title, StoreSetupActionContext context, CancellationToken cancellationToken)
    {
        if (!await _importer.CanImportAsync(context.User, cancellationToken))
        {
            return StoreSetupActionResult.Failure(S["You don't have permission to import this kind of file."]);
        }

        CourseFileImport import;

        await using (var content = file.OpenReadStream())
        {
            import = await _importer.ImportAsync(file.FileName, content, context.User, cancellationToken);
        }

        if (import.Error is not null)
        {
            return StoreSetupActionResult.Failure(import.Error);
        }

        title ??= string.IsNullOrWhiteSpace(import.Item.DisplayText) ? Path.GetFileNameWithoutExtension(file.FileName) : import.Item.DisplayText;
        title = title.Length > TitleLength ? title[..TitleLength] : title;

        if (string.IsNullOrWhiteSpace(import.Item.DisplayText))
        {
            import.Item.DisplayText = title;
            import.Item.Alter<TitlePart>(part => part.Title = title);
        }

        await _starter.StartAsync(title, S["Course content"], import.Item);

        return StoreSetupActionResult.Success(import.Warning is null
            ? S["'{0}' is published and ready to take.", title]
            : S["'{0}' is published. {1}", title, import.Warning.Value]);
    }

    private string GetPath(object values)
        => _linkGenerator.GetPathByRouteValues(_httpContextAccessor.HttpContext, routeName: null, values);
}
