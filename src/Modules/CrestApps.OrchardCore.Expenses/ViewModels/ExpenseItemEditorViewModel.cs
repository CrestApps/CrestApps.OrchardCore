using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>The editor of one expense on a report.</summary>
public class ExpenseItemEditorViewModel
{
    public string Id { get; set; }

    public DateOnly Date { get; set; }

    public string CategoryId { get; set; }

    public string Description { get; set; }

    public string Merchant { get; set; }

    public decimal? Quantity { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; }

    public ExpensePaymentMethod PaymentMethod { get; set; }

    public string AccountId { get; set; }

    public string AgreementId { get; set; }

    public string ProjectId { get; set; }

    public bool Billable { get; set; }

    public string Justification { get; set; }

    public IFormFile Receipt { get; set; }
}
