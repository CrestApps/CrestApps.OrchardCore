using CrestApps.Core;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Calendars.Drivers;

/// <summary>
/// The Details card of office calendars.
/// </summary>
internal sealed class OfficeCalendarSettingsDisplayDriver : DisplayDriver<Calendar>
{
    private static readonly LocalizationSource _detailsSource = LocalizationSource.Create<OfficeCalendarSettingsDisplayDriver>("Details");

    internal readonly IStringLocalizer S;

    public OfficeCalendarSettingsDisplayDriver(IStringLocalizer<OfficeCalendarSettingsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Calendar calendar, BuildEditorContext context)
    {
        if (!string.Equals(calendar.Type, CalendarsConstants.Types.Office, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var settings = calendar.GetOrCreate<OfficeCalendarSettings>();

        return Initialize<OfficeCalendarSettingsViewModel>("OfficeCalendarSettings_Edit", model =>
        {
            model.Address = settings.Address;
            model.Contact = settings.Contact;
        }).Location(l => l.Zone("Content", "3").Card(_detailsSource, "6"));
    }

    public override async Task<IDisplayResult> UpdateAsync(Calendar calendar, UpdateEditorContext context)
    {
        if (!string.Equals(calendar.Type, CalendarsConstants.Types.Office, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var model = new OfficeCalendarSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        calendar.Put(new OfficeCalendarSettings
        {
            Address = string.IsNullOrWhiteSpace(model.Address) ? null : model.Address.Trim(),
            Contact = string.IsNullOrWhiteSpace(model.Contact) ? null : model.Contact.Trim(),
        });

        return Edit(calendar, context);
    }
}
