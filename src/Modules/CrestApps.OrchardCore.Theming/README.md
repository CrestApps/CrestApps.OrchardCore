# Theming

Color schemes, a logo and a site name that a site sets up for its front-end theme, without code.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Theming | `CrestApps.OrchardCore.Theming` | Color schemes with a light and a dark mode, a scheme picker for visitors, and an uploaded logo and the site name in the header. |

The feature is turned on by a theme that depends on it, such as the **CrestApps Theme** (`CrestApps.OrchardCore.CrestAppsTheme`). It can't be turned on by itself.

## Dependencies

Enabling the feature enables the features it depends on:

- `CrestApps.OrchardCore.Resources`
- `OrchardCore.Media`
- `OrchardCore.Recipes.Core`
- `OrchardCore.Themes`

## Configuration

- **Design → Themes → Schemes**, on the card of the theme: add, change, order and delete the schemes, and pick the default.
- **Design → Themes → Settings**, on the card of the theme: upload the logo, and another one for dark mode, and choose what the header shows. Other modules and themes can add their settings to this page.

Both need the **Manage the site's color schemes and logo** permission.

## Documentation

See [CrestApps Theme and Theming](../../CrestApps.Docs/docs/modules/theming.md) in the technical manual.
