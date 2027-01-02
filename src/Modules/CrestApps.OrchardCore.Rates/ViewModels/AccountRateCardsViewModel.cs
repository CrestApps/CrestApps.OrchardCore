using CrestApps.OrchardCore.Rates.Models;

namespace CrestApps.OrchardCore.Rates.ViewModels;

public class AccountRateCardsViewModel
{
    public string AccountId { get; set; }

    public bool CanManage { get; set; }

    public IList<RateCard> Cards { get; set; } = [];
}
