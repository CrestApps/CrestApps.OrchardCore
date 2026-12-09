using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Learning.Classes.Services;
using CrestApps.OrchardCore.Learning.Classes.ViewModels;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Classes.Drivers;

/// <summary>
/// The class panel on the class item in the learner player: the upcoming sessions with their places and registration
/// window, the learner's place, and the forms to register, accept an offer and give up a place.
/// </summary>
internal sealed class ClassPartLearnerDisplayDriver : ContentPartDisplayDriver<ClassPart>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ClassPanelBuilder _panelBuilder;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClassPartLearnerDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="panelBuilder">Builds what the learner sees of the class.</param>
    public ClassPartLearnerDisplayDriver(IHttpContextAccessor httpContextAccessor, ClassPanelBuilder panelBuilder)
    {
        _httpContextAccessor = httpContextAccessor;
        _panelBuilder = panelBuilder;
    }

    /// <inheritdoc />
    public override IDisplayResult Display(ClassPart part, BuildPartDisplayContext context)
        => Initialize<ClassPanelViewModel>("ClassPart_Learner", async model =>
        {
            var userId = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);

            await _panelBuilder.FillAsync(model, userId, part.ContentItem);
        }).Location("Detail", "Content:5");
}
