using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.ViewModels;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Certifications.Services;

/// <summary>
/// Builds what the learner's own pages show: My certifications, My credits and My competencies. The pages and the
/// learner's AI tools read the same models, always for the signed-in learner only.
/// </summary>
public sealed class LearnerCertificationPages
{
    private readonly ICertificationPathService _paths;
    private readonly ICertificationRecordService _records;
    private readonly ICertificationManager _certifications;
    private readonly IContentManager _contentManager;
    private readonly IEducationCreditService _credits;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerCertificationPages"/> class.
    /// </summary>
    public LearnerCertificationPages(
        ICertificationPathService paths,
        ICertificationRecordService records,
        ICertificationManager certifications,
        IContentManager contentManager,
        IEducationCreditService credits,
        ILocalClock localClock)
    {
        _paths = paths;
        _records = records;
        _certifications = certifications;
        _contentManager = contentManager;
        _credits = credits;
        _localClock = localClock;
    }

    /// <summary>
    /// The learner's certifications earned through learning, with their state, number, issue date and, when renewal is
    /// open, the courses that renew them.
    /// </summary>
    /// <param name="userId">The learner.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The model of My certifications.</returns>
    public async Task<MyCertificationsViewModel> BuildCertificationsAsync(string userId, CancellationToken cancellationToken = default)
    {
        var model = new MyCertificationsViewModel();

        if (string.IsNullOrEmpty(userId))
        {
            return model;
        }

        foreach (var progress in await _paths.ListProgressForUserAsync(userId, cancellationToken))
        {
            var certification = await _certifications.FindByIdAsync(progress.CertificationId, cancellationToken);
            var record = string.IsNullOrEmpty(progress.CurrentRecordId) ? null : await _records.FindByIdAsync(progress.CurrentRecordId, cancellationToken);
            var entry = new MyCertificationEntry
            {
                Progress = progress,
                CertificationName = certification?.Name,
                Number = record?.Number,
                VerificationCode = record?.Status == CertificationStatus.Revoked ? null : CertificateVerificationCodes.Format(record?.VerificationCode),
                IssuedOn = record?.IssuedOn,
            };

            if (progress.State == CertificationPathState.RenewalOpen)
            {
                var path = await _paths.FindByIdAsync(progress.PathId, cancellationToken);

                foreach (var requirement in path?.RequirementsFor(renewal: true) ?? [])
                {
                    var target = await _contentManager.GetAsync(requirement.TargetId);

                    if (target is not null && target.ContentType == LearningConstants.ContentTypes.Course)
                    {
                        entry.RenewalCourses.Add(new MyCertificationCourse { CourseId = target.ContentItemId, Title = target.DisplayText });
                    }
                }
            }

            model.Entries.Add(entry);
        }

        return model;
    }

    /// <summary>
    /// The learner's credit balances by type (as of today in their time zone), their credit entries, and the external
    /// learning they recorded with its review state.
    /// </summary>
    /// <param name="userId">The learner.</param>
    /// <param name="form">The form of new external learning the page shows, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The model of My credits.</returns>
    public async Task<MyCreditsViewModel> BuildCreditsAsync(string userId, MyExternalLearningForm form = null, CancellationToken cancellationToken = default)
    {
        form ??= new MyExternalLearningForm();

        var types = (await _credits.ListTypesAsync(cancellationToken)).ToDictionary(type => type.ItemId, StringComparer.Ordinal);
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var balances = await _credits.GetBalancesAsync(userId, today, cancellationToken);
        var entries = new List<MyCreditEntry>();

        foreach (var entry in await _credits.ListEntriesAsync(userId, cancellationToken))
        {
            entries.Add(new MyCreditEntry
            {
                Entry = entry,
                TypeName = types.TryGetValue(entry.Bucket, out var type) ? type.Name : entry.Bucket,
                Earned = entry.EffectiveDate.ToString("d"),
                Expires = entry.ExpiresOn?.ToString("d"),
            });
        }

        return new MyCreditsViewModel
        {
            Balances = balances
                .Where(balance => types.ContainsKey(balance.Key))
                .Select(balance => new MyCreditBalance { Name = types[balance.Key].Name, Unit = types[balance.Key].Unit, Amount = balance.Value })
                .OrderBy(balance => balance.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray(),
            Entries = entries,
            Submissions = (await _credits.ListExternalForUserAsync(userId, cancellationToken))
                .Select(submission => new MyExternalLearning
                {
                    Submission = submission,
                    TypeName = types.TryGetValue(submission.CreditTypeId ?? string.Empty, out var type) ? type.Name : submission.CreditTypeId,
                    Completed = submission.CompletedOn.ToString("d"),
                })
                .ToArray(),
            ExternalTypes = types.Values.Where(type => type.AllowExternalLearning).Select(type => new SelectListItem(type.Name, type.ItemId, type.ItemId == form.CreditTypeId)).ToList(),
            Form = form,
        };
    }
}

/// <summary>
/// Builds the learner's My competencies page: the skills they hold today, by framework (the skill category), with the
/// level and the days they count. Skills given by hand, by a workflow or by completing learning all show.
/// </summary>
public sealed class LearnerCompetenciesPage
{
    private readonly ISkillAssignmentService _assignments;
    private readonly ISkillManager _skillManager;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerCompetenciesPage"/> class.
    /// </summary>
    public LearnerCompetenciesPage(
        ISkillAssignmentService assignments,
        ISkillManager skillManager,
        ILocalClock localClock,
        IStringLocalizer<LearnerCompetenciesPage> stringLocalizer)
    {
        _assignments = assignments;
        _skillManager = skillManager;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Builds the learner's competencies.
    /// </summary>
    /// <param name="userId">The learner.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The model of My competencies.</returns>
    public async Task<MyCompetenciesViewModel> BuildAsync(string userId, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var skills = (await _skillManager.GetAllAsync(cancellationToken)).ToDictionary(skill => skill.ItemId, StringComparer.Ordinal);
        var held = await _assignments.GetEffectiveAsync(SkillSubject.User(userId), today, cancellationToken);
        var noFramework = S["Other competencies"].Value;

        var frameworks = held
            .Where(assignment => skills.ContainsKey(assignment.SkillId))
            .Select(assignment => (Skill: skills[assignment.SkillId], Assignment: assignment))
            .GroupBy(item => string.IsNullOrEmpty(item.Skill.Category) ? noFramework : item.Skill.Category, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(group => group.Key == noFramework ? 1 : 0)
            .ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new MyCompetencyFramework
            {
                Name = group.Key,
                Competencies = group
                    .OrderBy(item => item.Skill.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(item => new MyCompetency
                    {
                        Name = item.Skill.Name,
                        Description = item.Skill.Description,
                        Proficiency = item.Assignment.Proficiency,
                        Since = item.Assignment.EffectiveFrom,
                        Until = item.Assignment.EffectiveTo,
                    })
                    .ToArray(),
            })
            .ToArray();

        return new MyCompetenciesViewModel { Frameworks = frameworks };
    }
}
