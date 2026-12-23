using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The editor of an ACH originator. Amounts and rates are text, so they are read with a period in every culture.
/// </summary>
public class AchOriginatorProfileViewModel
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
    /// Gets or sets the company name.
    /// </summary>
    public string CompanyName { get; set; }

    /// <summary>
    /// Gets or sets the company identification.
    /// </summary>
    public string CompanyIdentification { get; set; }

    /// <summary>
    /// Gets or sets the usual entry description.
    /// </summary>
    public string CompanyEntryDescription { get; set; }

    /// <summary>
    /// Gets or sets the discretionary data.
    /// </summary>
    public string CompanyDiscretionaryData { get; set; }

    /// <summary>
    /// Gets or sets the immediate origin.
    /// </summary>
    public string ImmediateOrigin { get; set; }

    /// <summary>
    /// Gets or sets the immediate origin's name.
    /// </summary>
    public string ImmediateOriginName { get; set; }

    /// <summary>
    /// Gets or sets the immediate destination.
    /// </summary>
    public string ImmediateDestination { get; set; }

    /// <summary>
    /// Gets or sets the immediate destination's name.
    /// </summary>
    public string ImmediateDestinationName { get; set; }

    /// <summary>
    /// Gets or sets the routing number of the originating bank.
    /// </summary>
    public string OriginatingRoutingNumber { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether each batch ends with an offset entry.
    /// </summary>
    public bool IncludeOffset { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether entries may settle the day they are sent.
    /// </summary>
    public bool AllowSameDay { get; set; }

    /// <summary>
    /// Gets or sets the way files are sent.
    /// </summary>
    public string TransportName { get; set; }

    /// <summary>
    /// Gets or sets the most a file may send out.
    /// </summary>
    public decimal? MaxFileCredits { get; set; }

    /// <summary>
    /// Gets or sets the most a day's files may send out.
    /// </summary>
    public decimal? MaxDayCredits { get; set; }

    /// <summary>
    /// Gets or sets the most a file may collect.
    /// </summary>
    public decimal? MaxFileDebits { get; set; }

    /// <summary>
    /// Gets or sets the most a day's files may collect.
    /// </summary>
    public decimal? MaxDayDebits { get; set; }

    /// <summary>
    /// Gets or sets the unauthorized return rate that raises an alert, in percent.
    /// </summary>
    public decimal UnauthorizedReturnRateLimit { get; set; }

    /// <summary>
    /// Gets or sets the administrative return rate that raises an alert, in percent.
    /// </summary>
    public decimal AdministrativeReturnRateLimit { get; set; }

    /// <summary>
    /// Gets or sets the overall return rate that raises an alert, in percent.
    /// </summary>
    public decimal OverallReturnRateLimit { get; set; }

    /// <summary>
    /// Gets or sets the business's bank accounts to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> BankAccountOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the ways to send files to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TransportOptions { get; set; } = [];
}
