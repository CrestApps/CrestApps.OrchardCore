using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// The general fields of an agreement's editor.
/// </summary>
public class AgreementViewModel
{
    /// <summary>
    /// Gets or sets the number, shown once it has one.
    /// </summary>
    [BindNever]
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets which terms the form was opened with. It is posted back, and a save is refused when they changed since.
    /// </summary>
    public string EditVersion { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets where it stands. It is shown, not posted: the Lifecycle card moves it.
    /// </summary>
    [BindNever]
    public AgreementStatus Status { get; set; }

    /// <summary>
    /// Gets or sets whether the agreement is saved, so its Lifecycle card can move its status.
    /// </summary>
    [BindNever]
    public bool StatusMoves { get; set; }

    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the account's name.
    /// </summary>
    [BindNever]
    public string AccountName { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly StartDate { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// Gets or sets the time zone.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the notice before the end, in days.
    /// </summary>
    public int ExpiringNoticeDays { get; set; }

    /// <summary>
    /// Gets or sets the notes.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets the agreement kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the currency of its amounts.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets whether the saved agreement has amounts of money and no currency, as one made before it was asked.
    /// </summary>
    [BindNever]
    public bool CurrencyIsMissing { get; set; }

    /// <summary>
    /// Gets or sets whether the currency can't be changed here, because the person may not view the prices it is of.
    /// </summary>
    [BindNever]
    public bool CurrencyIsKept { get; set; }

    /// <summary>
    /// Gets or sets the kinds to pick from.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IEnumerable<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the time zones to choose from.
    /// </summary>
    [BindNever]
    public IEnumerable<SelectListItem> TimeZones { get; set; } = [];
}
