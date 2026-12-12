using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Rates.ViewModels;

public class StaffWorkRoleViewModel
{
    public string DefaultWorkRoleId { get; set; }

    [BindNever]
    public IList<SelectListItem> WorkRoles { get; set; } = [];
}
