using System.Text;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using QRCoder;

namespace CrestApps.OrchardCore.Surveys.Controllers;

/// <summary>
/// The collectors of a survey: public links and kiosks with their windows, limits, passwords and variables, and their
/// QR codes.
/// </summary>
[Admin]
public sealed class SurveyCollectorsController : Controller
{
    private readonly SurveyCollectorStore _collectorStore;
    private readonly SurveyCollectorManager _collectorManager;
    private readonly SurveyCollectorEditor _collectorEditor;
    private readonly SurveyLinkService _linkService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCollectorsController"/> class.
    /// </summary>
    public SurveyCollectorsController(
        SurveyCollectorStore collectorStore,
        SurveyCollectorManager collectorManager,
        SurveyCollectorEditor collectorEditor,
        SurveyLinkService linkService,
        INotifier notifier,
        IHtmlLocalizer<SurveyCollectorsController> htmlLocalizer)
    {
        _collectorStore = collectorStore;
        _collectorManager = collectorManager;
        _collectorEditor = collectorEditor;
        _linkService = linkService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the collectors of a survey.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/{id}/collectors", "SurveysCollectors")]
    public async Task<IActionResult> Index(string id)
    {
        var survey = await _collectorEditor.FindManagedSurveyAsync(User, id, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        return View(new SurveyCollectorsViewModel
        {
            Survey = survey,
            List = new AdminListContext<SurveyCollector> { Source = await _collectorStore.ListBySurveyAsync(id, HttpContext.RequestAborted) },
        });
    }

    /// <summary>
    /// Shows the new collector form.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/{id}/collectors/create", "SurveysCollectorsCreate")]
    public async Task<IActionResult> Create(string id, string kind = SurveyCollectorKinds.WebLink)
    {
        var survey = await _collectorEditor.FindManagedSurveyAsync(User, id, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        return View("Edit", new SurveyCollectorEditViewModel
        {
            Survey = survey,
            Kind = SurveyCollectorEditor.KindToCreate(kind),
            Name = _collectorEditor.DefaultName(kind),
        });
    }

    /// <summary>
    /// Creates a collector.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <param name="model">The form.</param>
    /// <returns>The page, or a redirect.</returns>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("surveys/{id}/collectors/create", "SurveysCollectorsCreate")]
    public async Task<IActionResult> CreatePost(string id, SurveyCollectorEditViewModel model)
    {
        var survey = await _collectorEditor.FindManagedSurveyAsync(User, id, HttpContext.RequestAborted);

        if (survey is null)
        {
            return Forbid();
        }

        var collector = _collectorManager.New(id, SurveyCollectorEditor.KindToCreate(model.Kind));

        return await SaveAsync(survey, collector, model, isNew: true);
    }

    /// <summary>
    /// Shows a collector.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/collectors/{collectorId}", "SurveysCollectorsEdit")]
    public async Task<IActionResult> Edit(string collectorId)
    {
        var (survey, collector) = await _collectorEditor.FindManagedCollectorAsync(User, collectorId, HttpContext.RequestAborted);

        if (collector is null)
        {
            return Forbid();
        }

        var values = await _collectorEditor.ReadAsync(collector);

        return View(new SurveyCollectorEditViewModel
        {
            Survey = survey,
            Collector = collector,
            CollectorId = collector.ItemId,
            Name = values.Name,
            Kind = collector.Kind,
            Opens = values.Opens,
            Closes = values.Closes,
            MaxResponses = values.MaxResponses,
            Variables = values.Variables,
            Culture = values.Culture,
            KioskResetSeconds = values.KioskResetSeconds,
            HasPassword = !string.IsNullOrEmpty(collector.PasswordHash),
            Link = _linkService.BuildLink(collector.Token),
        });
    }

    /// <summary>
    /// Saves a collector.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <param name="model">The form.</param>
    /// <returns>The page, or a redirect.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("surveys/collectors/{collectorId}", "SurveysCollectorsEdit")]
    public async Task<IActionResult> EditPost(string collectorId, SurveyCollectorEditViewModel model)
    {
        var (survey, collector) = await _collectorEditor.FindManagedCollectorAsync(User, collectorId, HttpContext.RequestAborted);

        if (collector is null)
        {
            return Forbid();
        }

        return await SaveAsync(survey, collector, model, isNew: false);
    }

    /// <summary>
    /// Opens or closes a collector.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <param name="status">The new status.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("surveys/collectors/{collectorId}/status", "SurveysCollectorsStatus")]
    public async Task<IActionResult> Status(string collectorId, CollectorStatus status)
    {
        var (survey, collector) = await _collectorEditor.FindManagedCollectorAsync(User, collectorId, HttpContext.RequestAborted);

        if (collector is null)
        {
            return Forbid();
        }

        await _collectorEditor.SetStatusAsync(collector, status, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(status == CollectorStatus.Open ? H["The collector is open."] : H["The collector is closed."]);

        return RedirectToAction(nameof(Index), new { id = survey.ItemId });
    }

    /// <summary>
    /// Returns the QR code of a collector's link as SVG.
    /// </summary>
    /// <param name="collectorId">The collector.</param>
    /// <returns>The SVG file.</returns>
    [Admin("surveys/collectors/{collectorId}/qr.svg", "SurveysCollectorsQr")]
    public async Task<IActionResult> Qr(string collectorId)
    {
        var (_, collector) = await _collectorEditor.FindManagedCollectorAsync(User, collectorId, HttpContext.RequestAborted);

        if (collector is null)
        {
            return Forbid();
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(_linkService.BuildLink(collector.Token), QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(data).GetGraphic(8);

        return File(Encoding.UTF8.GetBytes(svg), "image/svg+xml", $"survey-{collector.Token}.svg");
    }

    private async Task<IActionResult> SaveAsync(Survey survey, SurveyCollector collector, SurveyCollectorEditViewModel model, bool isNew)
    {
        var changes = new SurveyCollectorChanges
        {
            Name = model.Name,
            Opens = model.Opens,
            Closes = model.Closes,
            MaxResponses = model.MaxResponses,
            Variables = model.Variables,
            Culture = model.Culture,
            KioskResetSeconds = model.KioskResetSeconds,
            Password = model.Password,
            RemovePassword = model.RemovePassword,
        };

        AddErrors(await _collectorEditor.ValidateAsync(changes));

        if (ModelState.IsValid)
        {
            var errors = await _collectorEditor.SaveAsync(collector, changes, isNew, HttpContext.RequestAborted);

            if (errors.Count == 0)
            {
                await _notifier.SuccessAsync(H["The collector has been saved."]);

                return RedirectToAction(nameof(Index), new { id = survey.ItemId });
            }

            AddErrors(errors);
        }

        model.Survey = survey;
        model.Collector = isNew ? null : collector;
        model.HasPassword = !string.IsNullOrEmpty(collector.PasswordHash);
        model.Link = isNew ? null : _linkService.BuildLink(collector.Token);

        return View("Edit", model);
    }

    // A field the form's own validation already refused (a name left empty) shows that message only.
    private void AddErrors(IEnumerable<SurveyFieldError> errors)
    {
        foreach (var error in errors)
        {
            if (ModelState.GetFieldValidationState(error.Field) != ModelValidationState.Invalid)
            {
                ModelState.AddModelError(error.Field, error.Message);
            }
        }
    }
}
