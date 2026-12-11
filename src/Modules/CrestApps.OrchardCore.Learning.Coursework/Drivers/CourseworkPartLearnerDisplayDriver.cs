using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Coursework.ViewModels;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Coursework.Drivers;

/// <summary>
/// The coursework panel on the coursework item in the learner player: the due date, the learner's latest submission
/// with its grade and feedback, and the form to hand work in, or in again once it is returned. Only the signed-in
/// learner's own enrollment and submissions are read.
/// </summary>
internal sealed class CourseworkPartLearnerDisplayDriver : ContentPartDisplayDriver<CourseworkPart>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly CourseworkLearnerPanel _panel;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseworkPartLearnerDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="panel">Builds the learner's coursework panel.</param>
    public CourseworkPartLearnerDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        CourseworkLearnerPanel panel)
    {
        _httpContextAccessor = httpContextAccessor;
        _panel = panel;
    }

    /// <inheritdoc />
    public override IDisplayResult Display(CourseworkPart part, BuildPartDisplayContext context)
        => Initialize<CourseworkPanelViewModel>("CourseworkPart_Learner", async model =>
        {
            var userId = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);

            await _panel.FillAsync(model, userId, part.ContentItem);
        }).Location("Detail", "Content:5");
}
