using CrestApps.OrchardCore.ContentTransfer.Ledger;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// Says what happened to many records at once, and what a person does about it. The ledger has the sentence of each
/// record, with its own names and numbers.
/// </summary>
public sealed class MoodleReportText
{
    private readonly MoodleLedgerText _text;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReportText"/> class.
    /// </summary>
    /// <param name="text">The sentences of single records.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleReportText(
        MoodleLedgerText text,
        IStringLocalizer<MoodleReportText> stringLocalizer)
    {
        _text = text;
        S = stringLocalizer;
    }

    /// <summary>
    /// Names a kind of records.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public string DescribeKind(string kind)
        => _text.DescribeKind(kind)?.Value ?? kind;

    /// <summary>
    /// Says why the records with a reason ended as they did.
    /// </summary>
    /// <param name="kind">The kind of records.</param>
    /// <param name="code">The code of the reason.</param>
    /// <returns>The sentence.</returns>
    public string DescribeReason(string kind, string code)
        => code switch
        {
            MoodleReasons.Error => S["Something went wrong with them."],
            MoodleReasons.UserRefused => S["The site refused the user."],
            MoodleReasons.FeatureOff => S["The feature they need is off."],
            MoodleReasons.Refused => S["The site refused them."],
            MoodleReasons.PublishRefused => S["This site refused to publish them, so they are drafts here. Its plan may have no room for more published courses."],
            MoodleReasons.PartsMissing => S["Parts of them did not come along, so they are drafts here."],
            MoodleReasons.RoleMissing => S["The chosen role is not on this site any more, or is not one that can be given."],
            MoodleReasons.RoleNotAllowed => S["The person who started the run may not give the chosen role."],
            MoodleReasons.StartsLater => S["The enrollment begins later. It is suspended until then."],
            MoodleReasons.GradesDiffer => S["Some people would get another course grade from the same scores here."],
            MoodleReasons.GradeMedian => S["Moodle takes the median of some grades. Here it is the mean."],
            MoodleReasons.GradeLowest => S["Moodle takes the lowest of some grades. Here it is the mean."],
            MoodleReasons.GradeHighest => S["Moodle takes the highest of some grades. Here it is the mean."],
            MoodleReasons.GradeMode => S["Moodle takes the most frequent of some grades. Here it is the mean."],
            MoodleReasons.GradeDropped => S["Moodle leaves the lowest grades of a group out. Here they all count."],
            MoodleReasons.GradeExtraCredit => S["Extra credit of Moodle adds nothing here."],
            MoodleReasons.GradeFormula => S["A formula of Moodle works out a grade. Here it is worked out from the scores."],
            MoodleReasons.GradeItemMissing => S["Something that counts in Moodle did not come along, so it does not count here."],
            MoodleReasons.GradeMissing => S["People have no score yet for something that counts. Here it counts as 0."],
            MoodleReasons.GradeOverridden => S["A teacher set the course grade of some people by hand."],
            MoodleReasons.GradeNotReleased => S["Their grade was not released in Moodle, so they wait for a grader here."],
            MoodleReasons.FilesMissing => S["Some of their files are not in the backup."],
            MoodleReasons.CertificationMissing => S["The certification chosen for them is not there any more."],
            MoodleReasons.CompetencyNested => S["They are part of other competencies in Moodle. Here each stands on its own."],
            MoodleReasons.CompetencyUnnamed => S["A course backup names competencies by their number alone."],
            MoodleReasons.PlanCompetenciesLeft => S["Some of their competencies have no course that came along, so the path doesn't ask for them."],
            MoodleReasons.PlanOfCohort => S["Moodle gives a learning plan to every member of a cohort."],
            MoodleReasons.InArchiveWithoutFiles => S["They are kept in the Moodle archive without some of their files."],
            MoodleReasons.ExtensionNotBrought => S["A person had longer to hand in. The due date here is the same for everyone."],
            MoodleReasons.GoneInMoodle => S["They were deleted in Moodle since an earlier run, and are still here."],
            MoodleReasons.NotImported => S["This site has nothing of that kind."],
            MoodleReasons.NeedsAttention => S["Something in them could not be taken over as it was."],
            _ => _text.DescribeReason(new ImportReason(code, kind))?.Value ?? code,
        };

    /// <summary>
    /// Says what a person does about the records with a reason.
    /// </summary>
    /// <param name="code">The code of the reason.</param>
    /// <returns>The advice, or <see langword="null"/> when there is nothing to do.</returns>
    public string Advise(string code)
        => code switch
        {
            MoodleReasons.Error => S["Do the run again. If they fail again, look in the log of the site for the number each record has."],
            MoodleReasons.DeletedHere => S["Check that they were deleted on purpose. If not, restore them here."],
            MoodleReasons.GoneInMoodle => S["Look at each one, and delete it here if nobody needs it."],
            MoodleReasons.ChangedHere => S["Compare each with Moodle, and change it here if Moodle is right."],
            MoodleReasons.Unanswered => S["Answer the question, then do the run again."],
            MoodleReasons.NoEmail => S["Give these people an email in Moodle and take a new backup, or make users for them here."],
            MoodleReasons.SharedEmail => S["If it is another person, give them their own email in Moodle and take a new backup."],
            MoodleReasons.ExistsHereUnconfirmed => S["Confirm the email of each user who is the same person, then do the run again."],
            MoodleReasons.SeveralHere => S["Leave one user with each email, then do the run again."],
            MoodleReasons.EmailTakenHere => S["Find out which user is the right one, and correct the other one's email."],
            MoodleReasons.UserRefused => S["Read why the site refused each one, correct it in Moodle, and take a new backup."],
            MoodleReasons.FeatureOff => S["Enable the feature, then do the run again."],
            MoodleReasons.Refused => S["Read why the site refused each one, correct it, then do the run again."],
            MoodleReasons.CourseNotFinished => S["Do the run again."],
            MoodleReasons.HiddenInMoodle => S["Publish those that people should see."],
            MoodleReasons.PublishRefused => S["Make room in the plan of this site, or unpublish another course, then publish it."],
            MoodleReasons.PartsMissing => S["Look at each one, add what is missing, then publish it."],
            MoodleReasons.NotImported => S["Decide what takes its place in the course, such as a page or a link, and add it."],
            MoodleReasons.NeedsAttention => S["Look at each one, and correct it where it matters."],
            MoodleReasons.RoleMissing => S["Answer the question about the role again, then do the run again."],
            MoodleReasons.RoleNotAllowed => S["Ask somebody who may give the role to give it, or to do the run again."],
            MoodleReasons.StartsLater => S["Resume each enrollment on the day it begins."],
            MoodleReasons.GradedHere => S["Check that the weights here are the ones you want."],
            MoodleReasons.GradesDiffer => S["Look at the grades of the course, and decide whether its weights are right for you."],
            MoodleReasons.GradeMedian or
            MoodleReasons.GradeLowest or
            MoodleReasons.GradeHighest or
            MoodleReasons.GradeMode or
            MoodleReasons.GradeDropped or
            MoodleReasons.GradeExtraCredit or
            MoodleReasons.GradeFormula or
            MoodleReasons.GradeItemMissing => S["Look at the grading of the course, and change the weights if the difference matters."],
            MoodleReasons.DraftNotHandedIn => S["Ask these people to hand their work in, in Moodle before the move or here after it."],
            MoodleReasons.GradeNotReleased => S["Grade each of them here, with the points the record names."],
            MoodleReasons.FilesMissing => S["Take a new backup of the course, then do the run again. If they are still missing, Moodle has lost them."],
            MoodleReasons.CertificationMissing => S["Choose another certification, then do the run again."],
            MoodleReasons.CompetencyUnnamed => S["Move a package of the whole site, or choose the skills on each course yourself."],
            MoodleReasons.PlanWithoutCourses => S["Make a path by hand if people still need it."],
            MoodleReasons.PlanCompetenciesLeft => S["Look at each path, and add what is missing."],
            MoodleReasons.PlanOfCohort => S["Make a required learning with the path for each cohort."],
            MoodleReasons.PlanOfOnePerson => S["Ask the person who made it whether it is still needed."],
            MoodleReasons.PathStartedHere => S["Check that the progress here is the right one."],
            MoodleReasons.InArchiveWithoutFiles => S["Take a new backup of the course, then do the run again. If files are still missing, Moodle has lost them or this site refuses them."],
            MoodleReasons.ExtensionNotBrought => S["Move the due date of the coursework, or tell the grader not to mind that the work of this person is late."],
            MoodleReasons.GradeMissing => S["Grade what is still open, or tell people that it counts as 0 until then."],
            _ => null,
        };
}
