using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.ViewModels;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Learning.Assessments;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Records;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Certifications.Services;

/// <summary>
/// The rules of the "Earned Through Learning" cards of a certification's editor: how a certification is earned and
/// renewed through learning. The editor's display driver and the <c>saveCertificationPath</c> AI tool both apply the
/// cards' values through it, so a path is checked the same way however it is changed.
/// </summary>
public sealed class CertificationPathEditor
{
    private readonly ICertificationPathService _paths;
    private readonly IEnumerable<ICertificationRequirement> _requirements;
    private readonly IEducationCreditService _credits;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificationPathEditor"/> class.
    /// </summary>
    public CertificationPathEditor(
        ICertificationPathService paths,
        IEnumerable<ICertificationRequirement> requirements,
        IEducationCreditService credits,
        ISession session,
        IStringLocalizer<CertificationPathEditor> stringLocalizer)
    {
        _paths = paths;
        _requirements = requirements;
        _credits = credits;
        _session = session;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the requirement kinds the site offers.
    /// </summary>
    public IReadOnlyCollection<string> Kinds => _requirements.Select(kind => kind.Kind).ToArray();

    /// <summary>
    /// Lists what a requirement can target: the courses and the quizzes (latest versions, by title), then the education
    /// credit types.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The targets.</returns>
    public async Task<IReadOnlyList<CertificationPathTarget>> ListTargetsAsync(CancellationToken cancellationToken = default)
    {
        var items = await _session.QueryIndex<ContentItemIndex>(index =>
                (index.ContentType == LearningConstants.ContentTypes.Course || index.ContentType == AssessmentsConstants.ContentTypes.Quiz) && index.Latest)
            .OrderBy(index => index.DisplayText)
            .ListAsync(cancellationToken);

        var targets = items
            .Select(index => new CertificationPathTarget(index.ContentItemId, index.DisplayText, index.ContentType == LearningConstants.ContentTypes.Course ? CertificationPathTargetKind.Course : CertificationPathTargetKind.Quiz))
            .OrderBy(target => target.Kind)
            .ToList();

        targets.AddRange((await _credits.ListTypesAsync(cancellationToken)).Select(type => new CertificationPathTarget(type.ItemId, type.Name, CertificationPathTargetKind.CreditType)));

        return targets;
    }

    /// <summary>
    /// Applies the cards' values to the certification's path: the stored one, or a new one. Turning "earned through
    /// learning" off keeps the path and its people but stops it issuing.
    /// </summary>
    /// <param name="certification">The certification.</param>
    /// <param name="isNew">Whether the certification is being created.</param>
    /// <param name="model">The values of the cards.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The path to save (or <see langword="null"/> when nothing changes) and the problems, by field.</returns>
    public async Task<CertificationPathEdit> ApplyAsync(Certification certification, bool isNew, CertificationPathViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(certification);
        ArgumentNullException.ThrowIfNull(model);

        var edit = new CertificationPathEdit();
        var existing = isNew ? null : await _paths.FindByCertificationAsync(certification.ItemId, cancellationToken);

        if (!model.Earned)
        {
            if (existing is not null && existing.Enabled)
            {
                existing.Enabled = false;
                edit.Path = existing;
            }

            return edit;
        }

        var path = existing ?? new CertificationPath();
        var kinds = _requirements.Select(kind => kind.Kind).ToHashSet(StringComparer.Ordinal);

        path.Enabled = model.Enabled;
        path.Join = model.Join;
        path.InitialRequirements = ToRequirements(model.InitialRequirements, kinds);
        path.RenewalRequirements = ToRequirements(model.RenewalRequirements, kinds);
        path.ReferenceDate = model.ReferenceDate;
        path.FixedMonth = model.FixedMonth;
        path.FixedDay = model.FixedDay;
        path.MinimumIntervalMonths = model.MinimumIntervalMonths;
        path.RenewalWindowDays = model.RenewalWindowDays;
        path.GracePeriodDays = model.GracePeriodDays;
        path.StartsOnFirstRequirement = model.StartsOnFirstRequirement;
        path.EnrollOnRenewal = model.EnrollOnRenewal;

        if (path.Enabled && path.InitialRequirements.Count == 0)
        {
            edit.Errors.Add((nameof(model.InitialRequirements), S["Add at least one requirement, or turn off \"Earned through learning\"."]));
        }

        if (model.RenewalWindowDays < 0 || model.GracePeriodDays < 0 || model.MinimumIntervalMonths < 0)
        {
            edit.Errors.Add((nameof(model.RenewalWindowDays), S["Days and months cannot be negative."]));
        }

        if (model.ReferenceDate == CertificationReferenceDate.FixedDate && (model.FixedMonth is < 1 or > 12 || model.FixedDay is < 1 or > 31))
        {
            edit.Errors.Add((nameof(model.FixedMonth), S["Choose the month and day every certificate expires on."]));
        }

        if (certification.ValidityMonths is null && path.RenewalRequirements.Count > 0)
        {
            edit.Errors.Add((nameof(model.RenewalRequirements), S["A certification that never expires has no renewal. Set how long it is valid for, or remove the renewal requirements."]));
        }

        edit.Path = path;

        return edit;
    }

    /// <summary>
    /// Fills the cards' values from a stored path.
    /// </summary>
    /// <param name="path">The path, or <see langword="null"/> when the certification has none.</param>
    /// <returns>The values.</returns>
    public static CertificationPathViewModel ToModel(CertificationPath path)
    {
        var model = new CertificationPathViewModel();

        if (path is null)
        {
            return model;
        }

        model.Earned = true;
        model.PathId = path.ItemId;
        model.Enabled = path.Enabled;
        model.Join = path.Join;
        model.InitialRequirements = path.InitialRequirements.Select(ToRow).ToList();
        model.RenewalRequirements = path.RenewalRequirements.Select(ToRow).ToList();
        model.ReferenceDate = path.ReferenceDate;
        model.FixedMonth = path.FixedMonth;
        model.FixedDay = path.FixedDay;
        model.MinimumIntervalMonths = path.MinimumIntervalMonths;
        model.RenewalWindowDays = path.RenewalWindowDays;
        model.GracePeriodDays = path.GracePeriodDays;
        model.StartsOnFirstRequirement = path.StartsOnFirstRequirement;
        model.EnrollOnRenewal = path.EnrollOnRenewal;

        return model;
    }

    private static CertificationRequirementRow ToRow(CertificationRequirement requirement)
        => new() { Id = requirement.Id, Kind = requirement.Kind, TargetId = requirement.TargetId, MinimumGrade = requirement.MinimumGrade };

    private static List<CertificationRequirement> ToRequirements(IEnumerable<CertificationRequirementRow> rows, HashSet<string> kinds)
        => (rows ?? [])
            .Where(row => !string.IsNullOrEmpty(row?.TargetId) && kinds.Contains(row.Kind ?? string.Empty))
            .Select(row => new CertificationRequirement
            {
                Id = row.Id,
                Kind = row.Kind,
                TargetId = row.TargetId,
                MinimumGrade = row.MinimumGrade is { } grade ? Math.Clamp(grade, 0, 100) : null,
            })
            .ToList();
}

/// <summary>
/// The path the certification path cards produced, and the problems they found.
/// </summary>
public sealed class CertificationPathEdit
{
    /// <summary>
    /// Gets or sets the path to save, or <see langword="null"/> when nothing changes.
    /// </summary>
    public CertificationPath Path { get; set; }

    /// <summary>
    /// Gets the problems, by the field of the cards they belong to.
    /// </summary>
    public List<(string Field, LocalizedString Message)> Errors { get; } = [];
}

/// <summary>
/// What a certification requirement can target.
/// </summary>
public enum CertificationPathTargetKind
{
    /// <summary>
    /// A course.
    /// </summary>
    Course,

    /// <summary>
    /// A quiz.
    /// </summary>
    Quiz,

    /// <summary>
    /// An education credit type.
    /// </summary>
    CreditType,
}

/// <summary>
/// A course, quiz or credit type a certification requirement can target.
/// </summary>
/// <param name="Id">The content item id or the credit type id.</param>
/// <param name="Title">The title or name.</param>
/// <param name="Kind">What it is.</param>
public sealed record CertificationPathTarget(string Id, string Title, CertificationPathTargetKind Kind);
