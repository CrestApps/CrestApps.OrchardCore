using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Programs.Core.Targets;

/// <summary>
/// Requires a course: the person is enrolled with the due date, and completes it by completing the course.
/// </summary>
public sealed class CourseRequiredLearningTarget : IRequiredLearningTarget
{
    private const int MaxOptions = 500;

    private readonly CourseLookup _courses;
    private readonly IContentManager _contentManager;
    private readonly IEnrollmentStore _enrollments;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public CourseRequiredLearningTarget(CourseLookup courses, IContentManager contentManager, IEnrollmentStore enrollments, IServiceProvider services, IStringLocalizer<CourseRequiredLearningTarget> stringLocalizer)
    {
        _courses = courses;
        _contentManager = contentManager;
        _enrollments = enrollments;
        _services = services;
        S = stringLocalizer;
    }

    public string Kind => ProgramsConstants.TargetKinds.Course;

    public string DisplayName => S["Course"];

    public async Task<IReadOnlyList<RequiredLearningTargetOption>> GetOptionsAsync(CancellationToken cancellationToken = default)
        => (await _courses.ListCoursesAsync(MaxOptions, cancellationToken)).Select(course => new RequiredLearningTargetOption(course.ContentItemId, course.DisplayText)).ToArray();

    public async Task<string> GetDisplayTextAsync(string targetId, CancellationToken cancellationToken = default)
    {
        var item = await _contentManager.GetAsync(targetId, VersionOptions.Latest);

        return item is not null && item.Has<CoursePart>() ? item.DisplayText ?? targetId : null;
    }

    public async Task<RequiredLearningStartResult> StartAsync(string targetId, string userId, DateTime? dueUtc, string sourceId, string actor, CancellationToken cancellationToken = default)
    {
        var result = await _services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = userId,
            CourseId = targetId,
            Source = ProgramsConstants.RequirementSource,
            SourceId = sourceId,
            DueUtc = dueUtc,
            Actor = actor,
        }, cancellationToken);

        return result.Succeeded ? RequiredLearningStartResult.Success : new RequiredLearningStartResult(false, result.ErrorCode);
    }

    public async Task<RequiredLearningTargetStatus> GetStatusAsync(string targetId, string userId, CancellationToken cancellationToken = default)
    {
        var enrollments = await _enrollments.ListByCourseForUserAsync(userId, targetId, cancellationToken);
        var completed = enrollments.Where(enrollment => enrollment.Status == EnrollmentStatus.Completed).Max(enrollment => enrollment.CompletedUtc);

        return new RequiredLearningTargetStatus(
            enrollments.Any(enrollment => enrollment.StartedUtc is not null || enrollment.Status == EnrollmentStatus.Completed),
            completed,
            enrollments.Any(enrollment => enrollment.Status is EnrollmentStatus.Pending or EnrollmentStatus.Active or EnrollmentStatus.Suspended or EnrollmentStatus.Completed));
    }
}

/// <summary>
/// Requires a learning path: the person is started on it with the due date, and completes it by completing the path.
/// </summary>
public sealed class LearningPathRequiredLearningTarget : IRequiredLearningTarget
{
    private const int MaxOptions = 500;

    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public LearningPathRequiredLearningTarget(ISession session, IContentManager contentManager, IServiceProvider services, IStringLocalizer<LearningPathRequiredLearningTarget> stringLocalizer)
    {
        _session = session;
        _contentManager = contentManager;
        _services = services;
        S = stringLocalizer;
    }

    public string Kind => ProgramsConstants.TargetKinds.LearningPath;

    public string DisplayName => S["Learning path"];

    public async Task<IReadOnlyList<RequiredLearningTargetOption>> GetOptionsAsync(CancellationToken cancellationToken = default)
        => (await _session.Query<ContentItem, ContentItemIndex>(index => index.ContentType == ProgramsConstants.LearningPathContentType && index.Published)
                .OrderBy(index => index.DisplayText)
                .Take(MaxOptions)
                .ListAsync(cancellationToken))
            .Select(path => new RequiredLearningTargetOption(path.ContentItemId, path.DisplayText))
            .ToArray();

    public async Task<string> GetDisplayTextAsync(string targetId, CancellationToken cancellationToken = default)
    {
        var item = await _contentManager.GetAsync(targetId, VersionOptions.Latest);

        return item is not null && item.Has<LearningPathPart>() ? item.DisplayText ?? targetId : null;
    }

    public async Task<RequiredLearningStartResult> StartAsync(string targetId, string userId, DateTime? dueUtc, string sourceId, string actor, CancellationToken cancellationToken = default)
    {
        var result = await _services.GetRequiredService<ILearningPathService>().StartAsync(new LearningPathStartRequest
        {
            PathId = targetId,
            UserId = userId,
            Source = ProgramsConstants.RequirementSource,
            SourceId = sourceId,
            DueUtc = dueUtc,
            Actor = actor,
        }, cancellationToken);

        return result.Progress is not null ? RequiredLearningStartResult.Success : new RequiredLearningStartResult(false, result.Error);
    }

    public async Task<RequiredLearningTargetStatus> GetStatusAsync(string targetId, string userId, CancellationToken cancellationToken = default)
    {
        var progress = await _services.GetRequiredService<ILearningPathService>().FindProgressAsync(targetId, userId, cancellationToken);

        return new RequiredLearningTargetStatus(
            progress is not null && (progress.CompletedCourseIds.Count > 0 || progress.State == LearningPathState.Completed),
            progress?.State == LearningPathState.Completed ? progress.CompletedUtc : null,
            progress is not null);
    }
}

/// <summary>
/// Requires a certification path: the person is started on it, and completes it by holding the certificate.
/// </summary>
public sealed class CertificationPathRequiredLearningTarget : IRequiredLearningTarget
{
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public CertificationPathRequiredLearningTarget(IServiceProvider services, IStringLocalizer<CertificationPathRequiredLearningTarget> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    public string Kind => ProgramsConstants.TargetKinds.CertificationPath;

    public string DisplayName => S["Certification path"];

    /// <inheritdoc/>
    public bool CanLapse => true;

    public async Task<IReadOnlyList<RequiredLearningTargetOption>> GetOptionsAsync(CancellationToken cancellationToken = default)
    {
        var options = new List<RequiredLearningTargetOption>();

        foreach (var path in await Paths.ListAsync(cancellationToken))
        {
            options.Add(new RequiredLearningTargetOption(path.ItemId, await NameAsync(path, cancellationToken)));
        }

        return options.OrderBy(option => option.DisplayText, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public async Task<string> GetDisplayTextAsync(string targetId, CancellationToken cancellationToken = default)
    {
        var path = await Paths.FindByIdAsync(targetId, cancellationToken);

        return path is null ? null : await NameAsync(path, cancellationToken);
    }

    public async Task<RequiredLearningStartResult> StartAsync(string targetId, string userId, DateTime? dueUtc, string sourceId, string actor, CancellationToken cancellationToken = default)
    {
        var result = await Paths.StartAsync(targetId, userId, actor, cancellationToken);

        return result.Succeeded ? RequiredLearningStartResult.Success : new RequiredLearningStartResult(false, string.Join(" ", result.Errors));
    }

    public async Task<RequiredLearningTargetStatus> GetStatusAsync(string targetId, string userId, CancellationToken cancellationToken = default)
    {
        var progress = await Paths.FindProgressAsync(targetId, userId, cancellationToken);
        var certified = progress?.State is CertificationPathState.Certified or CertificationPathState.RenewalOpen;

        var issued = progress?.Cycles.Where(cycle => cycle.CompletedUtc is not null).Max(cycle => cycle.CompletedUtc);

        return new RequiredLearningTargetStatus(progress is not null, certified ? issued ?? progress.ModifiedUtc ?? progress.CreatedUtc : null, progress is not null && progress.State != CertificationPathState.Revoked);
    }

    private ICertificationPathService Paths => _services.GetRequiredService<ICertificationPathService>();

    private async Task<string> NameAsync(CertificationPath path, CancellationToken cancellationToken)
    {
        var certifications = _services.GetService<ICertificationManager>();
        var certification = certifications is null ? null : await certifications.FindByIdAsync(path.CertificationId, cancellationToken);

        return certification?.Name ?? path.CertificationId;
    }
}

/// <summary>
/// Requires a certification of Skills to be held: nothing is started, the person gets the certificate the way the site
/// allows (it is issued, recorded by an administrator, or added by the person and checked), and the requirement is
/// completed once they hold a valid certificate. A certificate waiting for a check counts as started.
/// </summary>
public sealed class CertificationHeldRequiredLearningTarget : IRequiredLearningTarget
{
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public CertificationHeldRequiredLearningTarget(IServiceProvider services, IStringLocalizer<CertificationHeldRequiredLearningTarget> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    public string Kind => ProgramsConstants.TargetKinds.CertificationHeld;

    public string DisplayName => S["Certification held"];

    /// <inheritdoc/>
    public bool CanLapse => true;

    public async Task<IReadOnlyList<RequiredLearningTargetOption>> GetOptionsAsync(CancellationToken cancellationToken = default)
        => _services.GetService<ICertificationManager>() is { } certifications
            ? (await certifications.GetEnabledAsync(cancellationToken))
                .Select(certification => new RequiredLearningTargetOption(certification.ItemId, certification.Name))
                .OrderBy(option => option.DisplayText, StringComparer.CurrentCultureIgnoreCase)
                .ToArray()
            : [];

    public async Task<string> GetDisplayTextAsync(string targetId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(targetId) || _services.GetService<ICertificationManager>() is not { } certifications)
        {
            return null;
        }

        var certification = await certifications.FindByIdAsync(targetId, cancellationToken);

        return certification?.Name;
    }

    // There is nothing to enroll in: the person is told the certification is required, and the status follows their
    // certificates.
    public Task<RequiredLearningStartResult> StartAsync(string targetId, string userId, DateTime? dueUtc, string sourceId, string actor, CancellationToken cancellationToken = default)
        => Task.FromResult(RequiredLearningStartResult.Success);

    public async Task<RequiredLearningTargetStatus> GetStatusAsync(string targetId, string userId, CancellationToken cancellationToken = default)
    {
        if (_services.GetService<ICertificationComplianceService>() is not { } compliance)
        {
            return new RequiredLearningTargetStatus(false, null);
        }

        var holding = await compliance.GetHoldingAsync(userId, targetId, cancellationToken);

        if (holding.ValidRecord is { } valid)
        {
            var completed = valid.VerifiedUtc
                ?? (valid.IssuedOn is { } issuedOn ? issuedOn.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : valid.CreatedUtc);

            return new RequiredLearningTargetStatus(true, completed);
        }

        return new RequiredLearningTargetStatus(holding.PendingRecord is not null, null);
    }
}
