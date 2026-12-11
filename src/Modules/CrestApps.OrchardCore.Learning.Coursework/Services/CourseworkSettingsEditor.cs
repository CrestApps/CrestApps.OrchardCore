using System.Globalization;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.ViewModels;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// The rules of a coursework item's settings, as its editor (the Coursework card) and the saveCourseworkSettings AI tool
/// apply them: the due date in the user's time zone, the late penalty and closing, what may be handed in and how much,
/// resubmission, and the rubric or points the work is graded with.
/// </summary>
public sealed class CourseworkSettingsEditor
{
    private readonly ILocalClock _localClock;
    private readonly ISession _session;
    private readonly CourseworkOptions _options;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseworkSettingsEditor"/> class.
    /// </summary>
    public CourseworkSettingsEditor(ILocalClock localClock, ISession session, IOptions<CourseworkOptions> options, IStringLocalizer<CourseworkSettingsEditor> stringLocalizer)
    {
        _localClock = localClock;
        _session = session;
        _options = options.Value;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the largest file size the site allows, in MB.
    /// </summary>
    public int MaxFileSizeMbLimit => Math.Max(_options.MaxFileSizeMb, 1);

    /// <summary>
    /// Gets the most files the site allows a submission.
    /// </summary>
    public int MaxFilesLimit => Math.Max(_options.MaxFilesPerSubmission, 1);

    /// <summary>
    /// Fills the editor's fields from the settings, the due date in the user's time zone.
    /// </summary>
    /// <param name="model">The editor's fields.</param>
    /// <param name="part">The settings.</param>
    /// <returns>A task that completes when the fields are filled.</returns>
    public async Task FillAsync(CourseworkPartViewModel model, CourseworkPart part)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(part);

        model.Due = part.DueUtc is { } due ? (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(due, DateTimeKind.Utc)))).DateTime : null;
        model.LatePenaltyPercentPerDay = part.LatePenaltyPercentPerDay;
        model.MaxLatePenaltyPercent = part.MaxLatePenaltyPercent;
        model.CloseAfterDays = part.CloseAfterDays;
        model.SubmissionType = part.SubmissionType;
        model.AllowedExtensions = string.Join(", ", part.AllowedExtensions ?? []);
        model.MaxFileSizeMb = part.MaxFileSizeMb;
        model.MaxFiles = part.MaxFiles;
        model.AllowResubmission = part.AllowResubmission;
        model.RubricId = part.RubricId;
        model.MaxPoints = part.MaxPoints;
        model.MaxFilesLimit = MaxFilesLimit;
        model.MaxFileSizeMbLimit = MaxFileSizeMbLimit;
    }

    /// <summary>
    /// Checks the editor's fields and puts them on the settings, kept within their limits.
    /// </summary>
    /// <param name="part">The settings to change.</param>
    /// <param name="model">The editor's fields.</param>
    /// <returns>The problems, each with the name of its field; none when the settings can be saved.</returns>
    public async Task<IReadOnlyList<(string Field, LocalizedString Message)>> ApplyAsync(CourseworkPart part, CourseworkPartViewModel model)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(model);

        var problems = new List<(string, LocalizedString)>();

        if (model.MaxFileSizeMb < 1 || model.MaxFileSizeMb > MaxFileSizeMbLimit)
        {
            problems.Add((nameof(model.MaxFileSizeMb), S["The largest file must be between 1 and {0} MB.", MaxFileSizeMbLimit]));
        }

        if (model.MaxFiles < 1 || model.MaxFiles > MaxFilesLimit)
        {
            problems.Add((nameof(model.MaxFiles), S["The most files must be between 1 and {0}.", MaxFilesLimit]));
        }

        if (string.IsNullOrEmpty(model.RubricId) && model.MaxPoints <= 0)
        {
            problems.Add((nameof(model.MaxPoints), S["Grade the work out of more than zero points, or choose a rubric."]));
        }

        if (!string.IsNullOrEmpty(model.RubricId) && !await IsPublishedRubricAsync(model.RubricId))
        {
            problems.Add((nameof(model.RubricId), S["Choose a published rubric."]));
        }

        if (model.LatePenaltyPercentPerDay is < 0 or > 100)
        {
            problems.Add((nameof(model.LatePenaltyPercentPerDay), S["The late penalty a day is a percentage from 0 to 100."]));
        }

        if (model.MaxLatePenaltyPercent is < 0 or > 100)
        {
            problems.Add((nameof(model.MaxLatePenaltyPercent), S["The largest late penalty is a percentage from 0 to 100."]));
        }

        if (model.CloseAfterDays is < 0)
        {
            problems.Add((nameof(model.CloseAfterDays), S["Close the coursework zero or more days after the due date, or leave it empty."]));
        }

        part.DueUtc = model.Due is { } due ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(due, DateTimeKind.Unspecified)) : null;
        part.LatePenaltyPercentPerDay = Math.Clamp(model.LatePenaltyPercentPerDay, 0, 100);
        part.MaxLatePenaltyPercent = Math.Clamp(model.MaxLatePenaltyPercent, 0, 100);
        part.CloseAfterDays = model.CloseAfterDays is >= 0 ? model.CloseAfterDays : null;
        part.SubmissionType = model.SubmissionType;
        part.AllowedExtensions = ParseExtensions(model.AllowedExtensions);
        part.MaxFileSizeMb = Math.Clamp(model.MaxFileSizeMb, 1, MaxFileSizeMbLimit);
        part.MaxFiles = Math.Clamp(model.MaxFiles, 1, MaxFilesLimit);
        part.AllowResubmission = model.AllowResubmission;
        part.RubricId = string.IsNullOrEmpty(model.RubricId) ? null : model.RubricId;
        part.MaxPoints = model.MaxPoints;

        return problems;
    }

    /// <summary>
    /// Reads the file extensions a person typed, separated by commas, semicolons or spaces, as ".ext" in lower case.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The extensions.</returns>
    public static List<string> ParseExtensions(string text)
        => (text ?? string.Empty)
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(extension => "." + extension.TrimStart('.').ToLower(CultureInfo.InvariantCulture))
            .Where(extension => extension.Length > 1)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private async Task<bool> IsPublishedRubricAsync(string rubricId)
        => await _session.QueryIndex<ContentItemIndex>(index => index.ContentItemId == rubricId && index.ContentType == CourseworkConstants.ContentTypes.Rubric && index.Published)
            .CountAsync() > 0;
}
