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
    /// Gets or sets the originator's id.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the data centre that receives the files.
    /// </summary>
    public string DestinationDataCentre { get; set; }

    /// <summary>
    /// Gets or sets the short name.
    /// </summary>
    public string ShortName { get; set; }

    /// <summary>
    /// Gets or sets the full name.
    /// </summary>
    public string LongName { get; set; }

    /// <summary>
    /// Gets or sets the user id at the bank that clears the payments.
    /// </summary>
    public string DirectClearerUserId { get; set; }

    /// <summary>
    /// Gets or sets the transaction code of payments that are not pay.
    /// </summary>
    public string TransactionCode { get; set; }

    /// <summary>
    /// Gets or sets the number of the first file.
    /// </summary>
    public int FirstFileCreationNumber { get; set; }

    /// <summary>
    /// Gets or sets the most a file may send.
    /// </summary>
    public decimal? MaxFileCredits { get; set; }

    /// <summary>
    /// Gets or sets the business's Canadian bank accounts to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> BankAccountOptions { get; set; } = [];
}
