using System.Globalization;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The form of a starter design: a card for each group of its parameters, and one for the sections of the home page.
/// </summary>
internal sealed class ThemeStarterDesignDisplayDriver : DisplayDriver<ThemeStarterDesignViewModel>
{
    private static readonly LocalizationSource _profileSource = LocalizationSource.Create<ThemeStarterDesignDisplayDriver>("Profile");

    private static readonly LocalizationSource _sectionsSource = LocalizationSource.Create<ThemeStarterDesignDisplayDriver>("Sections of the home page");

    public override IDisplayResult Edit(ThemeStarterDesignViewModel model, BuildEditorContext context)
    {
        var results = new List<IDisplayResult>
        {
            Place("ThemeStarterDesignProfile_Edit", model, l => l.Zone("Content", "1").Card(_profileSource, "1")),
        };
        var position = 1;

        foreach (var group in model.Design.Parameters.GroupBy(parameter => parameter.Group))
        {
            var cardPosition = (++position).ToString(CultureInfo.InvariantCulture);

            results.Add(Initialize<ThemeStarterDesignGroupViewModel>("ThemeStarterDesignGroup_Edit", part =>
            {
                part.Parameters = group.ToArray();
                part.Form = model;
            })
            .Location(l =>
            {
                l.Zone("Content", "1");

                // The files of a design name its groups.
                if (string.IsNullOrEmpty(group.Key))
                {
                    l.Card(CommonLocalizationSources.Settings, cardPosition);
                }
                else
                {
                    l.Card(group.Key, cardPosition).AsDataOwned();
                }
            })
            .Differentiator(cardPosition));
        }

        results.Add(Place("ThemeStarterDesignSections_Edit", model, l => l.Zone("Content", "1").Card(_sectionsSource, (position + 1).ToString(CultureInfo.InvariantCulture))));

        return Combine(results);
    }

    // The names of the fields are the ones of the form.
    protected override void BuildPrefix(ThemeStarterDesignViewModel model, string htmlFieldPrefix)
        => Prefix = string.Empty;

    private ShapeResult Place(string type, ThemeStarterDesignViewModel model, Action<PlacementLocationBuilder> location)
        => Dynamic(type, shape => { shape.Form = model; }).Location(location);
}
