using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Controllers;

/// <summary>
/// A request waiting for the portal administrator's approval.
/// </summary>
/// <param name="Id">The request.</param>
/// <param name="Number">Its number.</param>
/// <param name="Subject">Its subject.</param>
/// <param name="RequesterName">Who asked.</param>
/// <param name="StepName">The step waited for.</param>
/// <param name="CreatedUtc">When it was asked, in UTC; shown in the site's time zone.</param>
public sealed record ProfessionalServicesPortalApprovalItem(string Id, string Number, string Subject, string RequesterName, string StepName, DateTime? CreatedUtc);
