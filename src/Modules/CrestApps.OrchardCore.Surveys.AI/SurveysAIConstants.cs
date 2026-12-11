namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// The constants of Surveys AI.
/// </summary>
public static class SurveysAIConstants
{
    /// <summary>
    /// The usage label of AI requests made by Surveys AI.
    /// </summary>
    public const string UsagePurpose = "Surveys";

    /// <summary>
    /// The most text answers a summary reads.
    /// </summary>
    public const int MaxSummarizedAnswers = 200;

    /// <summary>
    /// The names of the AI tools.
    /// </summary>
    public static class Tools
    {
        // Survey authoring (surveys-agent).

        /// <summary>
        /// Lists the surveys the user manages or reads the results of.
        /// </summary>
        public const string ListSurveys = "listSurveys";

        /// <summary>
        /// Reads the results of a survey.
        /// </summary>
        public const string GetSurveyResults = "getSurveyResults";

        /// <summary>
        /// Drafts a new survey from instructions or a template.
        /// </summary>
        public const string CreateSurveyDraft = "createSurveyDraft";

        /// <summary>
        /// Reads one survey: kind, status, versions, access, collectors, counts and logic.
        /// </summary>
        public const string GetSurvey = "getSurvey";

        /// <summary>
        /// Changes a survey's draft through the designer's outline, page, question and settings editors.
        /// </summary>
        public const string EditSurveyDraft = "editSurveyDraft";

        /// <summary>
        /// Shows what publishing a draft would do and returns the token publishing needs.
        /// </summary>
        public const string PreviewSurveyPublish = "previewSurveyPublish";

        /// <summary>
        /// Publishes a survey's draft as a new version.
        /// </summary>
        public const string PublishSurvey = "publishSurvey";

        /// <summary>
        /// Opens, closes, archives or unarchives a survey.
        /// </summary>
        public const string SetSurveyStatus = "setSurveyStatus";

        /// <summary>
        /// Says what changed between two versions, or a version and the draft.
        /// </summary>
        public const string CompareSurveyVersions = "compareSurveyVersions";

        /// <summary>
        /// Deletes a survey that has no responses.
        /// </summary>
        public const string DeleteSurvey = "deleteSurvey";

        /// <summary>
        /// Copies a survey as a new draft.
        /// </summary>
        public const string DuplicateSurvey = "duplicateSurvey";

        /// <summary>
        /// Lists a survey's texts in one culture.
        /// </summary>
        public const string GetSurveyTranslations = "getSurveyTranslations";

        /// <summary>
        /// Lists a survey's published versions.
        /// </summary>
        public const string ListSurveyVersions = "listSurveyVersions";

        /// <summary>
        /// Sets who may respond to a survey and how.
        /// </summary>
        public const string SaveSurveyAccess = "saveSurveyAccess";

        /// <summary>
        /// Saves translated texts of a survey for a culture.
        /// </summary>
        public const string SaveSurveyTranslations = "saveSurveyTranslations";

        /// <summary>
        /// Saves a survey as a reusable template.
        /// </summary>
        public const string CreateSurveyTemplateFromSurvey = "createSurveyTemplateFromSurvey";

        /// <summary>
        /// Throws away the unpublished changes of a draft.
        /// </summary>
        public const string DiscardSurveyDraft = "discardSurveyDraft";

        /// <summary>
        /// Resets the anonymity secret of an anonymous survey that can't be read any more.
        /// </summary>
        public const string ResetSurveyAnonymitySecret = "resetSurveyAnonymitySecret";

        /// <summary>
        /// Copies an old version over the draft.
        /// </summary>
        public const string RestoreSurveyVersion = "restoreSurveyVersion";

        /// <summary>
        /// Summarizes the answers to a written question.
        /// </summary>
        public const string SummarizeSurveyAnswers = "summarizeSurveyAnswers";

        // Responses and grading (survey-responses-agent).

        /// <summary>
        /// Lists a survey's responses.
        /// </summary>
        public const string ListSurveyResponses = "listSurveyResponses";

        /// <summary>
        /// Reads one response.
        /// </summary>
        public const string GetSurveyResponse = "getSurveyResponse";

        /// <summary>
        /// Lists the responses waiting for a person to grade them.
        /// </summary>
        public const string ListSurveyGradingQueue = "listSurveyGradingQueue";

        /// <summary>
        /// Gives points and feedback to the questions of a response that need a person.
        /// </summary>
        public const string GradeSurveyResponse = "gradeSurveyResponse";

        /// <summary>
        /// Changes the score of a graded response.
        /// </summary>
        public const string ChangeSurveyResponseScore = "changeSurveyResponseScore";

        /// <summary>
        /// Scores one response again against the current answer key.
        /// </summary>
        public const string RegradeSurveyResponse = "regradeSurveyResponse";

        /// <summary>
        /// Scores every response of chosen versions again.
        /// </summary>
        public const string RegradeSurveyVersions = "regradeSurveyVersions";

        /// <summary>
        /// Voids responses with a reason.
        /// </summary>
        public const string VoidSurveyResponse = "voidSurveyResponse";

        /// <summary>
        /// Deletes responses for good.
        /// </summary>
        public const string DeleteSurveyResponse = "deleteSurveyResponse";

        /// <summary>
        /// Makes background upkeep try again on the responses it gave up on.
        /// </summary>
        public const string RetrySurveyResponseUpkeep = "retrySurveyResponseUpkeep";

        /// <summary>
        /// Lists a question bank's questions.
        /// </summary>
        public const string ListBankQuestions = "listBankQuestions";

        /// <summary>
        /// Adds a question to a bank, or changes one.
        /// </summary>
        public const string SaveBankQuestion = "saveBankQuestion";

        /// <summary>
        /// Retires, restores or moves chosen bank questions.
        /// </summary>
        public const string ChangeBankQuestions = "changeBankQuestions";

        /// <summary>
        /// Deletes chosen bank questions.
        /// </summary>
        public const string DeleteBankQuestions = "deleteBankQuestions";

        /// <summary>
        /// Imports a QTI file from the media library into a bank.
        /// </summary>
        public const string ImportQuestionBankFile = "importQuestionBankFile";

        /// <summary>
        /// Lists the surveys the signed-in person answered or started.
        /// </summary>
        public const string ListMySurveyResponses = "listMySurveyResponses";

        // Distribution (survey-distribution-agent).

        /// <summary>
        /// Lists a survey's collectors.
        /// </summary>
        public const string ListSurveyCollectors = "listSurveyCollectors";

        /// <summary>
        /// Creates or changes a web link or kiosk collector.
        /// </summary>
        public const string SaveSurveyCollector = "saveSurveyCollector";

        /// <summary>
        /// Opens or closes one collector.
        /// </summary>
        public const string SetSurveyCollectorStatus = "setSurveyCollectorStatus";

        /// <summary>
        /// Returns where to get a collector's QR code.
        /// </summary>
        public const string GetSurveyCollectorQrCode = "getSurveyCollectorQrCode";

        /// <summary>
        /// Creates an invitation list or changes its settings.
        /// </summary>
        public const string SaveSurveyInvitationSettings = "saveSurveyInvitationSettings";

        /// <summary>
        /// Adds people to an invitation list.
        /// </summary>
        public const string InviteToSurvey = "inviteToSurvey";

        /// <summary>
        /// Sends the invitations of a list that are not sent yet.
        /// </summary>
        public const string SendSurveyInvitations = "sendSurveyInvitations";

        /// <summary>
        /// Reminds the invitees who have not answered yet.
        /// </summary>
        public const string SendSurveyReminders = "sendSurveyReminders";

        /// <summary>
        /// Lists the invitees of a list.
        /// </summary>
        public const string ListSurveyInvitations = "listSurveyInvitations";

        /// <summary>
        /// Gives extra time or attempts on a survey.
        /// </summary>
        public const string GrantSurveyAccommodation = "grantSurveyAccommodation";

        /// <summary>
        /// Lists the accommodations given on a survey.
        /// </summary>
        public const string ListSurveyAccommodations = "listSurveyAccommodations";

        /// <summary>
        /// Removes an accommodation.
        /// </summary>
        public const string RevokeSurveyAccommodation = "revokeSurveyAccommodation";
    }

    /// <summary>
    /// The names the first three tools had before 3.0.0. Stored profiles, settings and permissions that name them keep
    /// working through the tools' aliases.
    /// </summary>
    public static class LegacyTools
    {
        /// <summary>
        /// The earlier name of <see cref="Tools.ListSurveys"/>.
        /// </summary>
        public const string ListSurveys = "list_surveys";

        /// <summary>
        /// The earlier name of <see cref="Tools.GetSurveyResults"/>.
        /// </summary>
        public const string GetSurveyResults = "get_survey_results";

        /// <summary>
        /// The earlier name of <see cref="Tools.CreateSurveyDraft"/>.
        /// </summary>
        public const string CreateSurveyDraft = "create_survey_draft";
    }

    /// <summary>
    /// The record kinds the generic record tools list, read, save and delete.
    /// </summary>
    public static class RecordKinds
    {
        /// <summary>
        /// Question banks.
        /// </summary>
        public const string QuestionBank = "questionBank";

        /// <summary>
        /// Survey templates.
        /// </summary>
        public const string SurveyTemplate = "surveyTemplate";
    }

    /// <summary>
    /// The ids of the prompt templates in <c>Templates/Prompts</c>.
    /// </summary>
    public static class Templates
    {
        /// <summary>
        /// Suggests a score and a comment for a written answer.
        /// </summary>
        public const string ScoreAnswer = "surveys-score-answer";

        /// <summary>
        /// Drafts a survey definition.
        /// </summary>
        public const string DraftSurvey = "surveys-draft-survey";

        /// <summary>
        /// Summarizes the answers to a written question.
        /// </summary>
        public const string SummarizeAnswers = "surveys-summarize-answers";

        /// <summary>
        /// Translates the texts of a survey.
        /// </summary>
        public const string Translate = "surveys-translate";
    }
}
