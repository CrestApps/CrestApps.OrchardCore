using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The list of an agreement's money fields, checked against every number the classes of an agreement hold.
/// </summary>
public sealed class AgreementMoneyFieldsTests
{
    // Every number of an agreement that isn't money. A new decimal property fails the test below until
    // AgreementMoneyFields takes it out, or it is added here because it isn't money.
    private static readonly string[] _notMoney =
    [
        "ClosedPeriods.Allowance",
        "ClosedPeriods.CarriedIn",
        "ClosedPeriods.CarriedOut",
        "ClosedPeriods.Carried.Amount",
        "ClosedPeriods.CountedLater",
        "ClosedPeriods.Counted.Amount",
        "ClosedPeriods.Expired",
        "ClosedPeriods.FromAllowance",
        "ClosedPeriods.FromCarried",
        "ClosedPeriods.FromPurchases",
        "ClosedPeriods.LateUsage.Amount",
        "ClosedPeriods.Left",
        "ClosedPeriods.Overage",
        "ClosedPeriods.PurchasesUsed.key",
        "ClosedPeriods.Used",
        "Entitlements.Amount",
        "Entitlements.Purchases.Amount",
        "Entitlements.TopUp.Amount",
        "Hours.Hours",
        "LateAdjustments.Amount",
        "LateAdjustments.Counted.Amount",
        "LateAdjustments.Covered",
        "LateAdjustments.Overage",
        "RenewalPolicy.UpliftPercent",
    ];

    [Fact]
    public void Remove_FromAnAgreementWithEveryNumberFilled_LeavesOnlyTheOnesThatAreNotMoney()
    {
        // Arrange
        var agreement = Filled(typeof(Agreement), []).AsObject();

        // Act
        AgreementMoneyFields.Remove(agreement);

        // Assert
        Assert.Equal(_notMoney.Order(StringComparer.Ordinal), Numbers(agreement, null).Order(StringComparer.Ordinal));
    }

    // The JSON of a value of the type with each decimal set: one item in each list and dictionary, at every depth.
    private static JsonNode Filled(Type type, HashSet<Type> path)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (type == typeof(decimal) || type == typeof(double) || type == typeof(float))
        {
            return JsonValue.Create(1);
        }

        if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type))
        {
            var dictionary = type.GetInterfaces().Append(type)
                .FirstOrDefault(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IDictionary<,>));

            if (dictionary is not null)
            {
                return Filled(dictionary.GetGenericArguments()[1], path) is { } value ? new JsonObject { ["key"] = value } : null;
            }

            var element = type.IsArray ? type.GetElementType() : type.GetGenericArguments().FirstOrDefault();

            return element is not null && Filled(element, path) is { } item ? new JsonArray(item) : null;
        }

        if (type.IsEnum || type.Namespace?.StartsWith("CrestApps", StringComparison.Ordinal) != true || !path.Add(type))
        {
            return null;
        }

        var result = new JsonObject();

        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.GetIndexParameters().Length == 0 && Filled(property.PropertyType, path) is { } value)
            {
                result[property.Name] = value;
            }
        }

        path.Remove(type);

        return result;
    }

    // The names of the numbers left in the JSON, the items of a list named by the list.
    private static IEnumerable<string> Numbers(JsonNode node, string name)
        => node switch
        {
            JsonObject item => item.SelectMany(property => Numbers(property.Value, name is null ? property.Key : $"{name}.{property.Key}")),
            JsonArray items => items.SelectMany(item => Numbers(item, name)),
            _ => [name],
        };
}
