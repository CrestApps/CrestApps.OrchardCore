using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The fields of a withholding certificate.
/// </summary>
public class IncomeTaxCertificateViewModel
{
    public string Jurisdiction { get; set; }

    public string Name { get; set; }

    public int? ExemptionEndsMonth { get; set; }

    public int? ExemptionEndsDay { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    public IList<IncomeTaxCertificateFieldViewModel> Fields { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Kinds { get; set; } = [];
}
