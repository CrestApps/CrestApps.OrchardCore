using System.Globalization;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Services;

internal static class ElectionValues
{
    internal static Dictionary<string, string> Read(IEnumerable<ElectionField> fields, IDictionary<string, string> typed, Action<ElectionField, bool> invalid)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var field in fields)
        {
            var value = typed is not null && typed.TryGetValue(field.Name, out var raw) ? raw?.Trim() : null;

            switch (field.Kind)
            {
                case ElectionFieldKind.Boolean:
                    values[field.Name] = (value is "true" or "on" or "True").ToString(CultureInfo.InvariantCulture).ToLowerInvariant();
                    continue;
                case ElectionFieldKind.Integer when !string.IsNullOrEmpty(value) && !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _):
                case ElectionFieldKind.Amount when !string.IsNullOrEmpty(value) && !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _):
                    invalid(field, false);
                    continue;
                case ElectionFieldKind.Choice when !string.IsNullOrEmpty(value) && field.Choices.All(choice => choice.Value != value):
                    invalid(field, true);
                    continue;
            }

            if (!string.IsNullOrEmpty(value))
            {
                values[field.Name] = value;
            }
        }

        return values;
    }
}
