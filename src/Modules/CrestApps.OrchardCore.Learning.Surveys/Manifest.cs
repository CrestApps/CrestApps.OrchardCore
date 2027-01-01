using CrestApps.OrchardCore;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Surveys;
using CrestApps.OrchardCore.Surveys;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Learning Surveys",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = LearningSurveysConstants.Feature,
    Name = "Learning Surveys",
    Description = "The feedback survey and choice course items. Each item owns a survey of the Surveys module, designed with every question type, logic and anonymity, and learners answer it through their enrollment. The item completes when the learner answers; the totals come from the Surveys reports.",
    Category = "Learning",
    Dependencies =
    [
        LearningConstants.Features.Learning,
        SurveysConstants.Features.Surveys,
    ]
)]

[assembly: Feature(
    Id = LearningSurveysConstants.EvaluationsFeature,
    Name = "Training Evaluation",
    Description = "Asks how a completed course worked out: rules invite the learner, or the manager on the learner's staff record, to a survey some days after the completion. The invitations, opt-outs and reminders are those of Survey Invitations.",
    Category = "Learning",
    Dependencies =
    [
        LearningSurveysConstants.Feature,
        FollowUpsConstants.Features.FollowUps,
        SurveysConstants.Features.Invitations,
    ]
)]
