using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.ViewComponents;

/// <summary>
/// The e-filing card of a document: what was submitted and the agency's answers, and the form that files it. The module
/// that owns the document invokes it by name (<c>EFiling</c>) on the document's page, with the document's kind and id. It
/// renders nothing for a document no provider finds.
/// </summary>
[Feature(TaxationConstants.Feature.EFiling)]
public sealed class EFilingViewComponent : ViewComponent
{
    private readonly IEFilingService _eFiling;
    private readonly IEFileSubmissionManager _submissions;
    private readonly IEnumerable<IEFileTargetProvider> _targets;
    private readonly IDisplayManager<EFileSubmissionRequest> _requestDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="EFilingViewComponent"/> class.
    /// </summary>
    /// <param name="eFiling">Files documents.</param>
    /// <param name="submissions">The submissions.</param>
    /// <param name="targets">The kinds of documents, for who may file one.</param>
    /// <param name="requestDisplayManager">Builds the submit form.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="localizerFactory">Localizes the names of the channels.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    public EFilingViewComponent(
        IEFilingService eFiling,
        IEFileSubmissionManager submissions,
        IEnumerable<IEFileTargetProvider> targets,
        IDisplayManager<EFileSubmissionRequest> requestDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IStringLocalizerFactory localizerFactory,
        ILocalClock localClock)
    {
        _eFiling = eFiling;
        _submissions = submissions;
        _targets = targets;
        _requestDisplayManager = requestDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _localizerFactory = localizerFactory;
        _localClock = localClock;
    }

    /// <summary>
    /// Renders the card.
    /// </summary>
    /// <param name="targetType">The kind of document.</param>
    /// <param name="targetId">The document's id.</param>
    /// <returns>The view, or nothing.</returns>
    public async Task<IViewComponentResult> InvokeAsync(string targetType, string targetId)
    {
        if (await _eFiling.FindTargetAsync(targetType, targetId, HttpContext.RequestAborted) is not { } target)
        {
            return Content(string.Empty);
        }

        var options = _eFiling.GetOptions(target);
        var canFile = _targets.FirstOrDefault(provider => provider.TargetType == target.Type) is { } provider && await provider.CanFileAsync(UserClaimsPrincipal, target);

        var request = new EFileSubmissionRequest { Target = target };

        EFilingChoices.Restore(TempData, request);

        return View(new EFilingViewModel
        {
            Target = target,
            Submissions = await _submissions.ListAsync(targetType, targetId, HttpContext.RequestAborted),
            TransportNames = options
                .Select(option => option.Transport)
                .DistinctBy(transport => transport.Name)
                .ToDictionary(transport => transport.Name, transport => _localizerFactory.Localize(transport.DisplayName).Value),
            Today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime),
            CanFile = canFile,
            CanSend = options.Any(option => !option.Transport.IsManual),

            // The submit form is built from drivers, so a pack adds the choices its format or channel needs.
            SubmitEditor = canFile && string.IsNullOrEmpty(target.NotFileableReason) && options.Count > 0
                ? await _requestDisplayManager.BuildEditorAsync(request, _updateModelAccessor.ModelUpdater, isNew: true)
                : null,
        });
    }
}
