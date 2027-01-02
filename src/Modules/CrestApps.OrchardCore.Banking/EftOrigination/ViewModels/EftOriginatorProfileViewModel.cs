using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;

/// <summary>
/// The editor of an EFT originator.
/// </summary>
public class EftOriginatorProfileViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether files are sent with it.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the bank account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the name of the file format.
    /// </summary>
    public string Format { get; set; }

    /// <summary>
    /// Gets or sets the most a file may send.
    /// </summary>
    public decimal? MaxFileCredits { get; set; }

    /// <summary>
    /// Gets or sets the bank accounts to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> BankAccountOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the file formats to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> FormatOptions { get; set; } = [];
}
