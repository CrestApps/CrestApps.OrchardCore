using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Surveys.Models;

/// <summary>
/// A response to a survey (an attempt of a quiz), pinned to the version it started on. It stores answers only.
/// </summary>
public sealed class SurveyResponse : CatalogItem
{
    /// <summary>
    /// Gets or sets the id of the survey.
    /// </summary>
    public string SurveyId { get; set; }

    /// <summary>
    /// Gets or sets the id of the version it started on.
    /// </summary>
    public string SurveyVersionId { get; set; }

    /// <summary>
    /// Gets or sets the number of that version.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets the readable number, such as R0001234.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets where the response stands.
    /// </summary>
    public SurveyResponseStatus Status { get; set; }

    /// <summary>
    /// Gets or sets where grading stands.
    /// </summary>
    public GradingStatus Grading { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who responds, or null when anonymous or not signed in.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the party who responds, or null when anonymous.
    /// </summary>
    public PartyRef? Respondent { get; set; }

    /// <summary>
    /// Gets or sets the id of the collector it came through.
    /// </summary>
    public string CollectorId { get; set; }

    /// <summary>
    /// Gets or sets the id of the invitation it came from, or null.
    /// </summary>
    public string InvitationId { get; set; }

    /// <summary>
    /// Gets or sets what the response belongs to, such as an enrollment or a ticket.
    /// </summary>
    public RecordRef? Context { get; set; }

    /// <summary>
    /// Gets or sets the attempt number of the respondent in this context.
    /// </summary>
    public int AttemptNumber { get; set; }

    /// <summary>
    /// Gets or sets the culture it is presented in.
    /// </summary>
    public string Culture { get; set; }

    /// <summary>
    /// Gets or sets whether it is a preview or test response, left out of results and limits.
    /// </summary>
    public bool IsTest { get; set; }

    /// <summary>
    /// Gets or sets when it started, in UTC.
    /// </summary>
    public DateTime StartedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the respondent accepted the survey's statement, in UTC, or <see langword="null"/> when the survey
    /// asked for none (or the response is anonymous, which keeps no time that could name its respondent).
    /// </summary>
    public DateTime? StatementAcceptedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the respondent last saved, in UTC.
    /// </summary>
    public DateTime LastActivityUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ended, in UTC.
    /// </summary>
    public DateTime? CompletedUtc { get; set; }

    /// <summary>
    /// Gets or sets how many times it was completed. A response reopened and submitted again completes once more, so
    /// each completion has its own count.
    /// </summary>
    public int Completions { get; set; }

    /// <summary>
    /// Gets or sets when the response last changed, in UTC, for incremental reads.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets when time runs out, in UTC, or null.
    /// </summary>
    public DateTime? DeadlineUtc { get; set; }

    /// <summary>
    /// Gets or sets whether it was submitted at its deadline.
    /// </summary>
    public bool AutoSubmitted { get; set; }

    /// <summary>
    /// Gets or sets the id of the page the respondent is on.
    /// </summary>
    public string CurrentPageId { get; set; }

    /// <summary>
    /// Gets or sets the ids of the pages visited in order; going back removes the last one.
    /// </summary>
    public List<string> PagePath { get; set; } = [];

    /// <summary>
    /// Gets or sets the screens still ahead on the respondent's path when the response was submitted for them (at its
    /// deadline or once its survey closed), in order. They were never reached, so their questions score 0 but count
    /// toward the most points. Empty for a response the respondent submitted.
    /// </summary>
    public List<string> UnreachedPagePath { get; set; } = [];

    /// <summary>
    /// Gets or sets every page visit, for the funnel and timings.
    /// </summary>
    public List<SurveyPageVisit> PageVisits { get; set; } = [];

    /// <summary>
    /// Gets or sets the order of pages, questions and choices drawn for this response.
    /// </summary>
    public SurveyResponsePlan Plan { get; set; } = new();

    /// <summary>
    /// Gets or sets the answers by question id.
    /// </summary>
    public Dictionary<string, SurveyAnswer> Answers { get; set; } = [];

    /// <summary>
    /// Gets or sets the hidden and calculated variables.
    /// </summary>
    public Dictionary<string, string> Variables { get; set; } = [];

    /// <summary>
    /// Gets or sets the score.
    /// </summary>
    public decimal? Score { get; set; }

    /// <summary>
    /// Gets or sets the total score staff set with <b>Change score</b>, or <see langword="null"/> when the score is the sum
    /// of the points. The scoring engine keeps it as the total (a later grading save doesn't undo it); <b>Score again</b>,
    /// <b>Regrade versions</b> and a reopen drop it, recording that in the score history.
    /// </summary>
    public decimal? ScoreOverride { get; set; }

    /// <summary>
    /// Gets or sets the most points possible.
    /// </summary>
    public decimal? MaxScore { get; set; }

    /// <summary>
    /// Gets or sets the score as a percent.
    /// </summary>
    public decimal? Percent { get; set; }

    /// <summary>
    /// Gets or sets whether the response passed, or null without a pass mark.
    /// </summary>
    public bool? Passed { get; set; }

    /// <summary>
    /// Gets or sets the score of each category by id.
    /// </summary>
    public Dictionary<string, decimal> CategoryScores { get; set; } = [];

    /// <summary>
    /// Gets or sets the id of the score band reached.
    /// </summary>
    public string ScoreBandId { get; set; }

    /// <summary>
    /// Gets or sets the id of the ending used.
    /// </summary>
    public string EndingId { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who graded it.
    /// </summary>
    public string GradedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was graded, in UTC.
    /// </summary>
    public DateTime? GradedUtc { get; set; }

    /// <summary>
    /// Gets or sets the grader's overall feedback.
    /// </summary>
    public string Feedback { get; set; }

    /// <summary>
    /// Gets or sets every change of the score, with who and why.
    /// </summary>
    public List<ScoreChange> ScoreHistory { get; set; } = [];

    /// <summary>
    /// Gets or sets the id of the version whose answer key <b>Regrade versions</b> last scored the response with, or
    /// <see langword="null"/> while it is scored with its own version's key. Grading, Score again and finishing the
    /// response again score with that key too, so they don't undo the regrade.
    /// </summary>
    public string ScoredWithVersionId { get; set; }

    /// <summary>
    /// Gets or sets the IP address, only for identified responses when the survey collects it.
    /// </summary>
    public string IpAddress { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the token that lets a respondent who is not signed in resume.
    /// </summary>
    public string ResumeTokenHash { get; set; }

    /// <summary>
    /// Gets or sets, on an anonymous response started from a personal invitation, an HMAC of the invitation id with the
    /// survey's protected secret, so completing the response can mark the invitation completed without the response
    /// naming it. It is cleared when the response completes.
    /// </summary>
    public string InvitationSeal { get; set; }

    /// <summary>
    /// Gets or sets, while the response is in progress, the key its start was counted under for the survey's
    /// per-person limits (on an anonymous survey, an HMAC with the survey's protected secret, as kept in participation
    /// records). A completion without the respondent's request, such as the deadline task, counts under the same key.
    /// It is cleared when the response completes or is abandoned.
    /// </summary>
    public string RespondentKey { get; set; }

    /// <summary>
    /// Gets or sets, while the response is in progress, what the respondent's accommodation granted it at its start (its
    /// closing date and extra attempts), or <see langword="null"/> without one. A completion with no user to look up
    /// (the deadline task or upkeep on an anonymous response) uses it, so the response finishes under the terms it
    /// started with. It is cleared when the response completes or is abandoned, like <see cref="RespondentKey"/>.
    /// </summary>
    public SurveyResponseAccommodation Accommodation { get; set; }

    /// <summary>
    /// Gets or sets when retention anonymized the response, or <see langword="null"/> when it wasn't. An anonymized
    /// response is not visited by retention again.
    /// </summary>
    public DateTime? AnonymizedUtc { get; set; }

    /// <summary>
    /// Gets or sets how many times in a row background upkeep (abandoning, retention, submitting at the deadline) failed
    /// on the response. Upkeep stops trying a response that failed too often, so it can't block the rest.
    /// </summary>
    public int UpkeepFailures { get; set; }

    /// <summary>
    /// Gets or sets the system the response came from, such as <c>Moodle</c>, or <see langword="null"/> for one given here.
    /// A response that came from another system keeps its score: it is never scored again or reopened.
    /// </summary>
    public string ImportedFrom { get; set; }

    /// <summary>
    /// Gets or sets when the response was brought from the other system, in UTC.
    /// </summary>
    public DateTime? ImportedUtc { get; set; }

    /// <summary>
    /// Gets or sets the questions and answers as readable text, for a response whose answers can't be written as answers
    /// to the questions of this survey. It is shown in their place.
    /// </summary>
    public List<SurveyTranscriptEntry> Transcript { get; set; } = [];
}
