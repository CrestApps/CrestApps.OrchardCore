using CrestApps.OrchardCore.Banking.BankDebits.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Banking.BankDebits.ViewModels;

/// <summary>
/// The list of bank debits.
/// </summary>
public class BankDebitsIndexViewModel
{
    /// <summary>
    /// Gets or sets the text to look for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status, or <see cref="NeedsReview"/>.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the bank file.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext<BankDebit> List { get; set; }

    /// <summary>
    /// Gets or sets whether the person may make bank files.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// The filter for debits a person must look at.
    /// </summary>
    public const string NeedsReview = "NeedsReview";
}
