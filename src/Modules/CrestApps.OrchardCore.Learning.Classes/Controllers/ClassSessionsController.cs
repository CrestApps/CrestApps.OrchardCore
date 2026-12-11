using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Learning.Classes.Services;
using CrestApps.OrchardCore.Learning.Classes.ViewModels;
using CrestApps.OrchardCore.Scheduling.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Learning.Classes.Controllers;

/// <summary>
/// The admin pages of a class item's dated sessions: the sessions, the session editor, cancelling a session, and the
/// roster with its attendance. Every page loads the class item and checks <see cref="ClassesAdminScope"/> on it, through
/// <see cref="ClassSessionAdmin"/>, which the class AI tools use too.
/// </summary>
[Admin]
public sealed class ClassSessionsController : Controller
{
    private readonly ClassSessionAdmin _admin;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<ClassSessionEditViewModel> _editDisplayManager;
    private readonly IDisplayManager<ClassSessionCancelViewModel> _cancelDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClassSessionsController"/> class.
    /// </summary>
    /// <param name="admin">What the session pages do.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="editDisplayManager">The display manager of the session editor.</param>
    /// <param name="cancelDisplayManager">The display manager of the cancel form.</param>
    /// <param name="updateModelAccessor">The model updater accessor.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ClassSessionsController(
        ClassSessionAdmin admin,
        INotifier notifier,
        IDisplayManager<ClassSessionEditViewModel> editDisplayManager,
        IDisplayManager<ClassSessionCancelViewModel> cancelDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<ClassSessionsController> htmlLocalizer,
        IStringLocalizer<ClassSessionsController> stringLocalizer)
    {
        _admin = admin;
        _notifier = notifier;
        _editDisplayManager = editDisplayManager;
        _cancelDisplayManager = cancelDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the sessions of a class item, soonest first.
    /// </summary>
    /// <param name="classItemId">The class course item.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/classes/{classItemId}/sessions", "LearningClassSessions")]
    public async Task<IActionResult> Index(string classItemId)
    {
        var (classItem, refusal) = await LoadClassAsync(classItemId);

        if (refusal is not null)
        {
            return refusal;
        }

        return View(new ClassSessionsViewModel
        {
            ClassItem = classItem,
            Part = classItem.Get<ClassPart>(nameof(ClassPart)),
            List = new AdminListContext<ClassSessionRow>
            {
                Source = [.. await _admin.ListSessionsAsync(classItemId)],
            },
        });
    }

    /// <summary>
    /// Shows the editor of a new session, filled from the class's defaults.
    /// </summary>
    /// <param name="classItemId">The class course item.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/classes/{classItemId}/sessions/new", "LearningClassSessionsCreate")]
    public async Task<IActionResult> Create(string classItemId)
    {
        var (classItem, refusal) = await LoadClassAsync(classItemId);

        if (refusal is not null)
        {
            return refusal;
        }

        var model = ClassSessionAdmin.NewEditor(classItem);

        Prepare(model, classItem, null);
        model.Editor = await _editDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View("Edit", model);
    }

    /// <summary>
    /// Creates a session of the class item, or adds a meeting row to the editor.
    /// </summary>
    /// <param name="classItemId">The class course item.</param>
    /// <param name="model">The editor.</param>
    /// <param name="addMeeting">Whether the Add a meeting button was used.</param>
    /// <returns>The sessions, or the editor with its errors.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Create))]
    [Admin("learning/classes/{classItemId}/sessions/new", "LearningClassSessionsCreate")]
    public async Task<IActionResult> CreatePost(string classItemId, ClassSessionEditViewModel model, bool addMeeting)
    {
        var (classItem, refusal) = await LoadClassAsync(classItemId);

        if (refusal is not null)
        {
            return refusal;
        }

        return await SaveAsync(classItem, ClassSessionAdmin.NewSession(classItem), model, addMeeting, created: true);
    }

    /// <summary>
    /// Shows the editor of a session.
    /// </summary>
    /// <param name="id">The session.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/class-sessions/{id}/edit", "LearningClassSessionsEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        var (session, classItem, refusal) = await LoadSessionAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        var model = await _admin.EditorForAsync(session);

        Prepare(model, classItem, session);
        model.Editor = await _editDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    /// <summary>
    /// Saves a session, or adds a meeting row to the editor.
    /// </summary>
    /// <param name="id">The session.</param>
    /// <param name="model">The editor.</param>
    /// <param name="addMeeting">Whether the Add a meeting button was used.</param>
    /// <returns>The sessions, or the editor with its errors.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Edit))]
    [Admin("learning/class-sessions/{id}/edit", "LearningClassSessionsEdit")]
    public async Task<IActionResult> EditPost(string id, ClassSessionEditViewModel model, bool addMeeting)
    {
        var (session, classItem, refusal) = await LoadSessionAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        if (session.Status == SchedulingSessionStatus.Cancelled)
        {
            await _notifier.WarningAsync(H["A cancelled session cannot be changed."]);

            return RedirectToAction(nameof(Index), new { classItemId = classItem.ContentItemId });
        }

        return await SaveAsync(classItem, session, model, addMeeting, created: false);
    }

    /// <summary>
    /// Asks why a session is cancelled.
    /// </summary>
    /// <param name="id">The session.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/class-sessions/{id}/cancel", "LearningClassSessionsCancel")]
    public async Task<IActionResult> Cancel(string id)
    {
        var (session, classItem, refusal) = await LoadSessionAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        if (session.Status == SchedulingSessionStatus.Cancelled)
        {
            return RedirectToAction(nameof(Index), new { classItemId = classItem.ContentItemId });
        }

        var model = new ClassSessionCancelViewModel
        {
            Session = session,
            ClassItem = classItem,
            Taken = await _admin.CountTakenAsync(session),
        };

        model.Editor = await _cancelDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    /// <summary>
    /// Cancels a session with every registration and wait of it.
    /// </summary>
    /// <param name="id">The session.</param>
    /// <param name="model">The reason.</param>
    /// <returns>The sessions.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Cancel))]
    [Admin("learning/class-sessions/{id}/cancel", "LearningClassSessionsCancel")]
    public async Task<IActionResult> CancelPost(string id, ClassSessionCancelViewModel model)
    {
        var (session, classItem, refusal) = await LoadSessionAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        model.Editor = await _cancelDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        var outcome = await _admin.CancelAsync(session, model.Reason, CurrentUserId());

        if (outcome == ClassSessionCancelOutcome.ReasonRequired)
        {
            ModelState.AddModelError(nameof(model.Reason), S["Say why the session is cancelled. The learners are told."]);
            model.Session = session;
            model.ClassItem = classItem;
            model.Taken = await _admin.CountTakenAsync(session);

            return View(model);
        }

        if (outcome == ClassSessionCancelOutcome.Cancelled)
        {
            await _notifier.SuccessAsync(H["The session was cancelled, with its registrations and waitlist."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["The session is busy. Try again in a moment."]);
        }

        return RedirectToAction(nameof(Index), new { classItemId = classItem.ContentItemId });
    }

    /// <summary>
    /// Shows the roster of a session with its attendance, and its waitlist.
    /// </summary>
    /// <param name="id">The session.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/class-sessions/{id}/roster", "LearningClassSessionsRoster")]
    public async Task<IActionResult> Roster(string id)
    {
        var (session, classItem, refusal) = await LoadSessionAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        var roster = await _admin.GetRosterAsync(session);

        return View(new ClassRosterViewModel
        {
            Session = session,
            ClassItem = classItem,
            CanMark = roster.Registrations.Any(row => row.CanMark),
            List = new AdminListContext<ClassRosterRow>
            {
                Source = [.. roster.Registrations],
            },
            Waitlist = new AdminListContext<ClassWaitlistRow>
            {
                Source = [.. roster.Waitlist],
            },
        });
    }

    /// <summary>
    /// Marks the attendance of the roster: attended, partly attended with minutes, absent or not marked.
    /// </summary>
    /// <param name="id">The session.</param>
    /// <param name="attendance">The attendance of each registration, by registration id.</param>
    /// <param name="minutes">The minutes of each partial attendance, by registration id.</param>
    /// <returns>The roster.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Roster))]
    [Admin("learning/class-sessions/{id}/roster", "LearningClassSessionsRoster")]
    public async Task<IActionResult> RosterPost(string id, Dictionary<string, AppointmentAttendance> attendance, Dictionary<string, int?> minutes)
    {
        var (session, _, refusal) = await LoadSessionAsync(id);

        if (refusal is not null)
        {
            return refusal;
        }

        if (session.Status == SchedulingSessionStatus.Cancelled)
        {
            await _notifier.WarningAsync(H["A cancelled session has no attendance to mark."]);

            return RedirectToAction(nameof(Roster), new { id });
        }

        var outcome = await _admin.RecordAttendanceAsync(session, attendance, minutes, CurrentUserId());

        if (outcome.MissingMinutes > 0)
        {
            await _notifier.WarningAsync(H.Plural(outcome.MissingMinutes, "One partial attendance was not saved: enter the minutes attended.", "{0} partial attendances were not saved: enter the minutes attended."));
        }

        await _notifier.SuccessAsync(outcome.Changed == 0 ? H["Nothing changed in the attendance."] : H.Plural(outcome.Changed, "The attendance of 1 learner was saved.", "The attendance of {0} learners was saved."));

        return RedirectToAction(nameof(Roster), new { id });
    }

    private async Task<IActionResult> SaveAsync(ContentItem classItem, SchedulingSession session, ClassSessionEditViewModel model, bool addMeeting, bool created)
    {
        model.Meetings ??= [];

        Prepare(model, classItem, created ? null : session);
        model.Editor = await _editDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: created);

        if (addMeeting)
        {
            // Adding a row is a round trip, so no script is needed; nothing is saved.
            ModelState.Clear();
            model.Meetings.Add(new ClassMeetingRow());

            return View("Edit", Prepare(model, classItem, created ? null : session));
        }

        // The editor's checks are shown with any value the form could not read; nothing is saved until all are right.
        var problems = ModelState.IsValid
            ? await _admin.SaveAsync(classItem, session, model, CurrentUserId())
            : await _admin.ValidateAsync(model);

        foreach (var problem in problems)
        {
            ModelState.AddModelError(problem.Key, problem.Message);
        }

        if (!ModelState.IsValid)
        {
            return View("Edit", Prepare(model, classItem, created ? null : session));
        }

        await _notifier.SuccessAsync(created ? H["The session was added."] : H["The session was saved."]);

        return RedirectToAction(nameof(Index), new { classItemId = classItem.ContentItemId });
    }

    private ClassSessionEditViewModel Prepare(ClassSessionEditViewModel model, ContentItem classItem, SchedulingSession session)
    {
        model.SessionId = session?.ItemId;
        model.ClassItem = classItem;
        model.WaitlistModeOptions = ClassesSelectLists.WaitlistModes(S, model.WaitlistMode);

        return model;
    }

    private async Task<(ContentItem ClassItem, IActionResult Refusal)> LoadClassAsync(string classItemId)
    {
        var load = await _admin.LoadClassAsync(User, classItemId);

        return (load.ClassItem, !load.Found ? NotFound() : !load.Allowed ? Forbid() : null);
    }

    private async Task<(SchedulingSession Session, ContentItem ClassItem, IActionResult Refusal)> LoadSessionAsync(string id)
    {
        var load = await _admin.LoadSessionAsync(User, id);

        return (load.Session, load.ClassItem, !load.Found ? NotFound() : !load.Allowed ? Forbid() : null);
    }

    private string CurrentUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier);
}
