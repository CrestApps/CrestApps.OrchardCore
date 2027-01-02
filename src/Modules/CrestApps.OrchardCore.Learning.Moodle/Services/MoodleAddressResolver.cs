using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Finds the page here that an old address of Moodle stands for. A visitor who may not see a course gets the same answer
/// as for a course that never was.
/// </summary>
public sealed class MoodleAddressResolver
{
    private readonly MoodleAddressSites _sites;
    private readonly ICourseStructureService _courses;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly MoodleArchiveAccess _archiveAccess;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleAddressResolver"/> class.
    /// </summary>
    /// <param name="sites">The Moodle sites that moved here.</param>
    /// <param name="courses">The courses and their items.</param>
    /// <param name="contentManager">The content manager, for the address of a course.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="archiveAccess">Who may read the archive.</param>
    public MoodleAddressResolver(
        MoodleAddressSites sites,
        ICourseStructureService courses,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        MoodleArchiveAccess archiveAccess)
    {
        _sites = sites;
        _courses = courses;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _archiveAccess = archiveAccess;
    }

    /// <summary>
    /// Finds the page an address stands for.
    /// </summary>
    /// <param name="address">What the address says.</param>
    /// <param name="user">The visitor.</param>
    /// <param name="url">Makes the addresses of this site.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer.</returns>
    public async Task<MoodleAddressAnswer> ResolveAsync(MoodleAddress address, ClaimsPrincipal user, IUrlHelper url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(url);

        return address.Kind switch
        {
            MoodleAddressKind.Course => await FindCourseAsync(address, user, url, cancellationToken),
            MoodleAddressKind.Activity => await FindActivityAsync(await FindEntryAsync(MoodleTables.CourseModules, address, cancellationToken), user, url, cancellationToken),
            MoodleAddressKind.File when address.Id is not null => await FindCourseAsync(address, user, url, cancellationToken),
            MoodleAddressKind.File => await FindFileAsync(address, user, url, cancellationToken),
            MoodleAddressKind.Category => new(url.RouteUrl("LearningCatalog", new { category = (await _sites.FindAsync(MoodleTables.CourseCategories, address.Id, cancellationToken))?.Target.Id })),
            MoodleAddressKind.Person => await FindPersonAsync(address, user, url, cancellationToken),
            MoodleAddressKind.Verification => new(url.Action("Index", "CertificateVerification", new { area = SkillsConstants.Features.Skills, code = address.Id })),
            _ => new(GetPage(address.Kind, url)),
        };
    }

    /// <summary>
    /// Gets the address of a course.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <param name="url">Makes the addresses of this site.</param>
    /// <returns>The address, or <see langword="null"/>.</returns>
    public async Task<string> GetUrlAsync(ContentItem course, IUrlHelper url)
        => (await _contentManager.PopulateAspectAsync<ContentItemMetadata>(course)).DisplayRouteValues is { } values ? url.RouteUrl(values) : null;

    private static string GetPage(MoodleAddressKind kind, IUrlHelper url)
        => kind switch
        {
            MoodleAddressKind.Home => url.Content("~/"),
            MoodleAddressKind.Catalog => url.RouteUrl("LearningCatalog"),
            MoodleAddressKind.Learning => url.RouteUrl("LearningMyLearning"),
            MoodleAddressKind.Results => url.RouteUrl("LearningTranscript"),
            MoodleAddressKind.Account => url.RouteUrl(UsersConstants.Account.HomeRouteName),
            MoodleAddressKind.SignIn => url.Action("Login", "Account", new { area = OrchardCoreFeatureIds.Users }),
            MoodleAddressKind.Register => url.Action("Register", "Registration", new { area = OrchardCoreFeatureIds.Users }),
            MoodleAddressKind.ForgottenPassword => url.Action("ForgotPassword", "ResetPassword", new { area = OrchardCoreFeatureIds.Users }),
            MoodleAddressKind.Certificates => url.Action("Index", "MyCertificates", new { area = SkillsConstants.Features.Skills }),
            _ => null,
        };

    private Task<ImportLedgerEntry> FindEntryAsync(string kind, MoodleAddress address, CancellationToken cancellationToken)
        => address.Alias is null ? _sites.FindAsync(kind, address.Id, cancellationToken) : _sites.FindByAliasAsync(address.Alias, cancellationToken);

    private async Task<MoodleAddressAnswer> FindCourseAsync(MoodleAddress address, ClaimsPrincipal user, IUrlHelper url, CancellationToken cancellationToken)
    {
        var course = await GetCourseAsync(await FindEntryAsync(MoodleTables.Courses, address, cancellationToken), user);

        return course is null ? MoodleAddressAnswer.Unknown : new(await GetUrlAsync(course, url));
    }

    private async Task<MoodleAddressAnswer> FindFileAsync(MoodleAddress address, ClaimsPrincipal user, IUrlHelper url, CancellationToken cancellationToken)
    {
        if (await _sites.FindByAliasAsync(address.Alias, cancellationToken) is not { } entry)
        {
            return MoodleAddressAnswer.Unknown;
        }

        if (entry.SourceKind != MoodleTables.Courses)
        {
            return await FindActivityAsync(entry, user, url, cancellationToken);
        }

        return await GetCourseAsync(entry, user) is { } course ? new(await GetUrlAsync(course, url)) : MoodleAddressAnswer.Unknown;
    }

    private async Task<MoodleAddressAnswer> FindActivityAsync(ImportLedgerEntry entry, ClaimsPrincipal user, IUrlHelper url, CancellationToken cancellationToken)
    {
        if (entry is null || await GetCourseAsync(await _sites.FindAsync(MoodleTables.Courses, entry.GroupId, cancellationToken), user) is not { } course)
        {
            return MoodleAddressAnswer.Unknown;
        }

        if (entry.Target.Id == course.ContentItemId)
        {
            return new(await GetUrlAsync(course, url));
        }

        if (!entry.Target.IsEmpty && (await _courses.GetOutlineAsync(course)).Find(entry.Target.Id) is not null)
        {
            return new(url.RouteUrl("LearningPlayer", new { courseId = course.ContentItemId, itemId = entry.Target.Id }));
        }

        var archived = await _sites.FindAsync(MoodleLedgerKinds.ArchivedActivities, entry.SourceId, cancellationToken);

        return new(
            Url: null,
            course,
            archived is { Target.IsEmpty: false } && await _archiveAccess.CanReadAsync(user, course.ContentItemId) ? archived.Target.Id : null);
    }

    // Whether there is such a person is nobody's business but their own.
    private async Task<MoodleAddressAnswer> FindPersonAsync(MoodleAddress address, ClaimsPrincipal user, IUrlHelper url, CancellationToken cancellationToken)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && (await _sites.FindAsync(MoodleTables.Users, address.Id, cancellationToken))?.Target.Id == userId
                ? new(GetPage(MoodleAddressKind.Account, url))
                : MoodleAddressAnswer.Unknown;

    private async Task<ContentItem> GetCourseAsync(ImportLedgerEntry entry, ClaimsPrincipal user)
        => entry is { Target.IsEmpty: false }
            && await _courses.GetCourseAsync(entry.Target.Id) is { } course
            && await _authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, course)
                ? course
                : null;
}
