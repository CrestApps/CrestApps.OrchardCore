# Census Address Lookup

Finds the county, municipality, township and school district an address in the United States lies in, with the geocoder of the U.S. Census Bureau. The city of a mailing address often isn't the municipality the place is in.

## Features

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.Geo.Census` | Census Address Lookup | None |

It implements `IAddressAreaProvider` (`CrestApps.OrchardCore.Geo.Abstractions`) and has no page, settings or key of its own.

**Privacy.** The street, city, state and ZIP code of each address looked up are sent to `geocoding.geo.census.gov`. A name, a company and the second address line aren't. Addresses are never logged.

## Installation

Reference the module (it is in `CrestApps.OrchardCore.Cms.Core.Targets`) and enable **Census Address Lookup**, or a feature that needs it, under **Tools > Features**.

## Usage

```csharp
var matches = await areaProvider.FindAsync(address, cancellationToken);
var municipality = matches is [var match] ? match.Find(AddressAreaKind.Municipality) : null;
```

No match gives an empty list, several matches are all given, and a geocoder that can't be reached throws `GeoProviderException`.
