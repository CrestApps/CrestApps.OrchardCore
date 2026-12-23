using System.Text;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// The names people see for what an estimate's section can be turned into, such as "Purchase Requisition" for the
/// <c>PurchaseRequisition</c> target: the name of the record kind the target makes, else its name in words.
/// </summary>
internal sealed class EstimateConversionTargetNames
{
    private readonly IServiceProvider _services;
    private readonly IStringLocalizerFactory _localizerFactory;

    public EstimateConversionTargetNames(IServiceProvider services, IStringLocalizerFactory localizerFactory)
    {
        _services = services;
        _localizerFactory = localizerFactory;
    }

    public string NameOf(string target)
    {
        if (string.IsNullOrEmpty(target))
        {
            return target;
        }

        if (_services.GetService<IRecordDirectory>()?.GetSource(target) is { } source)
        {
            var name = _localizerFactory.Localize(source.DisplayName).Value;

            if (!string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }

        return Words(target);
    }

    // "PurchaseRequisition" reads "Purchase Requisition".
    internal static string Words(string name)
    {
        var words = new StringBuilder(name.Length + 4);

        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                words.Append(' ');
            }

            words.Append(name[i]);
        }

        return words.ToString();
    }
}
