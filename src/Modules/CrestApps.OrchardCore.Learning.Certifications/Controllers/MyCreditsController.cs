using System.Security.Claims;
using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Certifications.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Learning.Certifications.Controllers;

/// <summary>
/// The learner's education credits, and recording external learning with evidence.
/// </summary>
[Authorize]
public sealed class MyCreditsController : Controller
{
    private const long MaxEvidenceBytes = 10 * 1024 * 1024;

    private readonly IEducationCreditService _credits;
    private readonly LearnerCertificationPages _pages;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public MyCreditsController(IEducationCreditService credits, LearnerCertificationPages pages, INotifier notifier, IHtmlLocalizer<MyCreditsController> htmlLocalizer, IStringLocalizer<MyCreditsController> stringLocalizer)
    {
        _credits = credits;
        _pages = pages;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [HttpGet]
    [Route("learning/credits")]
    public async Task<IActionResult> Index()
        => View(await BuildAsync(new MyExternalLearningForm()));

    [HttpPost]
    [Route("learning/credits")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit([Bind(Prefix = "Form")] MyExternalLearningForm form, IFormFile evidence, [FromServices] IProtectedFileStore<ExternalLearningEvidence> files)
    {
        if (evidence is { Length: > MaxEvidenceBytes })
        {
            ModelState.AddModelError(string.Empty, S["The evidence file is larger than 10 MB."]);
        }

        if (form.CompletedOn is null)
        {
            ModelState.AddModelError("Form.CompletedOn", S["Say when you completed it."]);
        }

        var submission = new ExternalLearningSubmission
        {
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Title = form.Title,
            Provider = form.Provider,
            CompletedOn = form.CompletedOn ?? default,
            CreditTypeId = form.CreditTypeId,
            Amount = form.Amount ?? 0,
        };

        if (ModelState.IsValid && evidence is { Length: > 0 })
        {
            await using var stream = evidence.OpenReadStream();
            var saved = await files.SaveAsync(evidence.FileName, stream, HttpContext.RequestAborted);

            submission.EvidenceFileId = saved.FileId;
            submission.EvidenceFileName = saved.FileName;
        }

        if (ModelState.IsValid)
        {
            var errors = await _credits.SubmitExternalAsync(submission, HttpContext.RequestAborted);

            foreach (var error in errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            if (errors.Count == 0)
            {
                await _notifier.SuccessAsync(H["Recorded. Your credits are added once the learning is accepted."]);

                return RedirectToAction(nameof(Index));
            }

            if (submission.EvidenceFileId is not null)
            {
                await files.DeleteAsync(submission.EvidenceFileId, HttpContext.RequestAborted);
            }
        }

        return View(nameof(Index), await BuildAsync(form));
    }

    private Task<MyCreditsViewModel> BuildAsync(MyExternalLearningForm form)
        => _pages.BuildCreditsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), form, HttpContext.RequestAborted);
}
