using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Gathers what the pages of the archive show.
/// </summary>
public sealed class MoodleArchivePages
{
    private readonly IMoodleArchiveStore _store;
    private readonly MoodleArchiveAccess _access;
    private readonly IContentManager _contentManager;
    private readonly IUserSearchService _users;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchivePages"/> class.
    /// </summary>
    /// <param name="store">The archive.</param>
    /// <param name="access">Says who may read it.</param>
    /// <param name="contentManager">Knows the titles of courses.</param>
    /// <param name="users">Knows the names of people.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleArchivePages(
        IMoodleArchiveStore store,
        MoodleArchiveAccess access,
        IContentManager contentManager,
        IUserSearchService users,
        IStringLocalizer<MoodleArchivePages> stringLocalizer)
    {
        _store = store;
        _access = access;
        _contentManager = contentManager;
        _users = users;
        S = stringLocalizer;
    }

    /// <summary>
    /// Fills the list.
    /// </summary>
    /// <param name="model">The model with the filters.</param>
    /// <param name="user">Who looks at it.</param>
    /// <param name="skip">How many items come before the page.</param>
    /// <param name="take">How many items the page has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many items match, or <see langword="null"/> when the person may not open the archive.</returns>
    public async Task<int?> FillAsync(MoodleArchiveViewModel model, ClaimsPrincipal user, int skip, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!await _access.CanOpenAsync(user))
        {
            return null;
        }

        var courseIds = await _access.GetCourseIdsAsync(user);
        var query = new MoodleArchiveQuery { CourseIds = courseIds, CourseId = model.Course, Kind = model.Kind, Text = model.Search };
        var (count, items) = await _store.PageAsync(query, skip, take, cancellationToken);
        var kept = (await _store.GetCoursesAsync(cancellationToken)).Where(pair => courseIds?.Contains(pair.CourseId) != false).ToList();
        var titles = await GetCourseTitlesAsync(kept.Select(pair => pair.CourseId));
        var names = await GetNamesAsync(items.Select(item => item.Posts.FirstOrDefault()?.UserId));

        model.List = new() { Source = [.. items.Select(item => CreateRow(item, titles, names))] };
        model.Courses =
        [
            new SelectListItem(S["All courses"], string.Empty),
            .. titles.OrderBy(pair => pair.Value, StringComparer.CurrentCultureIgnoreCase).Select(pair => new SelectListItem(pair.Value, pair.Key, pair.Key == model.Course)),
        ];
        model.Kinds =
        [
            new SelectListItem(S["All activities"], string.Empty),
            .. kept.Select(pair => pair.Kind).Distinct(StringComparer.Ordinal)
                .Select(kind => new SelectListItem(DescribeKind(kind), kind, kind == model.Kind))
                .OrderBy(option => option.Text, StringComparer.CurrentCultureIgnoreCase),
        ];

        return count;
    }

    /// <summary>
    /// Gathers the page of an item.
    /// </summary>
    /// <param name="id">The item.</param>
    /// <param name="user">Who looks at it.</param>
    /// <param name="getFileUrl">Gets the address of a file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model, or <see langword="null"/> when there is no such item or the person may not read it.</returns>
    public async Task<MoodleArchiveItemViewModel> BuildAsync(string id, ClaimsPrincipal user, Func<MoodleArchiveFile, string> getFileUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(getFileUrl);

        if (string.IsNullOrEmpty(id) || await _store.FindByIdAsync(id, cancellationToken) is not { } item || !await _access.CanReadAsync(user, item.CourseId))
        {
            return null;
        }

        var names = await GetNamesAsync(item.Posts.Select(post => post.UserId));
        var byId = item.Posts.ToDictionary(post => post.Id, StringComparer.Ordinal);

        return new MoodleArchiveItemViewModel
        {
            Row = CreateRow(item, await GetCourseTitlesAsync([item.CourseId]), names),
            Posts =
            [
                .. item.Posts.Select(post => new MoodleArchivePostViewModel
                {
                    Post = post,
                    Author = GetAuthor(post, names),
                    ParentAuthor = post.ParentId is not null && byId.TryGetValue(post.ParentId, out var parent) && parent != item.Posts[0] ? GetAuthor(parent, names) : null,
                    Html = MoodleFiles.Rewrite(post.Html, post.Files.DistinctBy(file => file.Path).ToDictionary(file => file.Path, getFileUrl, StringComparer.Ordinal)),
                    Files = [.. post.Files.Where(file => file.ImageType is null || !MoodleFiles.Names(post.Html, new MoodleFile { FilePath = "/", FileName = file.Path?.TrimStart('/') }))],
                }),
            ],
        };
    }

    /// <summary>
    /// Names a kind of activity.
    /// </summary>
    /// <param name="kind">The kind, as Moodle names it.</param>
    /// <returns>The name.</returns>
    public string DescribeKind(string kind)
        => kind switch
        {
            MoodleArchiveKinds.Forum => S["Forum"],
            MoodleArchiveKinds.Glossary => S["Glossary"],
            MoodleArchiveKinds.Wiki => S["Wiki"],
            MoodleArchiveKinds.Database => S["Database"],
            MoodleArchiveKinds.Book => S["Book"],
            MoodleArchiveKinds.Lesson => S["Lesson"],
            MoodleArchiveKinds.Folder => S["Folder"],
            "workshop" => S["Workshop"],
            "lti" => S["External tool"],
            "chat" => S["Chat"],
            "survey" => S["Survey"],
            "h5pactivity" => "H5P",
            "bigbluebuttonbn" => "BigBlueButton",
            _ => kind,
        };

    private MoodleArchiveRow CreateRow(MoodleArchiveItem item, Dictionary<string, string> titles, Dictionary<string, string> names)
        => new()
        {
            Item = item,
            Title = !string.IsNullOrWhiteSpace(item.Title) ? item.Title
                : item.Posts.FirstOrDefault()?.IsRemoved == true ? S["Removed at the request of its author"]
                : S["No title"],
            KindTitle = DescribeKind(item.Kind),
            CourseTitle = titles.GetValueOrDefault(item.CourseId ?? string.Empty),
            Author = item.Posts.FirstOrDefault() is { } first ? GetAuthor(first, names) : null,
        };

    private string GetAuthor(MoodleArchivePost post, Dictionary<string, string> names)
        => !string.IsNullOrEmpty(post.UserId) ? names.GetValueOrDefault(post.UserId) ?? S["A person who was deleted"]
            : post.IsRemoved ? S["A person who asked to be removed"]
            : post.IsOfPerson ? S["A person who did not come along from Moodle"]
            : null;

    private async Task<Dictionary<string, string>> GetCourseTitlesAsync(IEnumerable<string> courseIds)
    {
        var ids = courseIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();
        var titles = (await _contentManager.GetAsync(ids, VersionOptions.Latest)).ToDictionary(course => course.ContentItemId, course => course.DisplayText, StringComparer.Ordinal);

        foreach (var id in ids)
        {
            titles.TryAdd(id, S["A course that was deleted"]);
        }

        return titles;
    }

    private async Task<Dictionary<string, string>> GetNamesAsync(IEnumerable<string> userIds)
    {
        var ids = userIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        return ids.Length == 0
            ? []
            : (await _users.GetAsync(ids)).ToDictionary(user => user.UserId, user => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName : user.DisplayName, StringComparer.Ordinal);
    }
}
