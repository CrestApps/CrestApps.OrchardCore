---
sidebar_label: Territories and Maps
title: Territories and Maps
description: "Draw the areas you serve on a map or list their postal codes, find which territory a place is in, and set up maps, geocoding and travel times."
technical_manual:
  - modules/geo
---

Territories group the places you serve, so work can go to the people who cover them. Draw a territory on the map, list its postal codes, or both. A place belongs to the smallest territory drawn around it; a place without coordinates goes by its postal code.

Watch the short video, then follow the steps below.

<YouTube video="geo-territories" title="Narrated video of drawing a territory, saying who serves it, finding the territory of a place and setting up maps and providers" />

| | |
| --- | --- |
| **Menu** | **Field Service** → **Territories**; **Settings** → **Maps and Geocoding** |
| **Permission** | Manage service territories; Manage maps and geocoding settings |
| **Feature** | Geo, Maps and Territories |

<AskYourAdmin />

## Add a territory

<YouTube video="geo-territories" title="Video of adding a territory and drawing its area" start={80} end={148} />

The form has four cards: **Details**, **Area**, **Time and Travel** and **Who Serves It**.

1. Go to **Field Service** → **Territories** and select **Add Territory**.
2. In **Details**, enter a name, and choose the larger territory it is part of, if any (**Part of**).
3. Under **Area**, draw it with the tools on the left of the map: a rectangle or a polygon (click each corner, then the first one again). Draw more than one shape if the territory has separate parts. Drag a corner to change a shape, move it, cut a hole in it, or erase it. Other territories show in grey.
4. Under **Postal codes**, list its codes, separated by commas. End a code with `*` to take every code that starts with it, such as `021*`.
5. In **Time and Travel**, choose its time zone, and the average travel speed if it differs from the site's: travel in a dense city is slower than in the countryside.
6. Select **Save**.

To paste a shape from another tool, open **The shape as GeoJSON** and paste a Polygon, MultiPolygon, Feature or FeatureCollection; it loads on the map.

Deleting a territory moves the territories inside it up to its parent.

## Find the territory of a place

<YouTube video="geo-territories" title="Video of finding the territory of a place" start={171} end={219} />

On the **Territories** page, the map shows every territory that has a drawn shape, and there is no map until one has; a territory with only postal codes is in the list only. Under **Find the Territory of a Place**, enter a latitude and longitude, a postal code or both, and select **Find**. The page says which territory covers the place, and whether by its shape or its postal code. When you entered coordinates, it also marks the place on the map; a postal code alone has no marker.

## Set up maps and geocoding

<YouTube video="geo-territories" title="Video of the Maps and Geocoding settings" start={219} end={279} />

Go to **Settings** → **Maps and Geocoding**.

- **Geocoding** finds the coordinates of addresses, such as a team's location or a worker's home base, in the background every minute, and retries for about three hours when the provider fails. Until you choose a provider, addresses wait; the page shows how many are waiting, geocoded and not found, and the latest problem, such as a refused key.
- **Travel times** come from the provider you choose, or from the built-in estimate: the straight-line distance times the **road factor**, at the **average speed**. **Routes on maps** draws routes from a provider, or as straight lines, and **Keep travel times (minutes)** is how long a provider's answers are reused so the same trips aren't asked for again.
- **Maps** use the **tile address** and **attribution** you set. The OpenStreetMap tile server is there for trying things out: a live site must use its own tiles or a commercial tile service. **Maps start at** sets the latitude, longitude and zoom of a map with nothing on it yet.

## Use a map provider

<YouTube video="geo-territories" title="Video of turning on the map providers and choosing OSRM" start={279} end={364} />

Turn on the **Azure Maps**, **Google Maps** or **OSRM** feature under **Tools** → **Features**. Its section appears on **Settings** → **Maps and Geocoding**:

- **Azure Maps:** paste the primary key of your Azure Maps account under **Subscription key**. It geocodes, gives travel times with traffic, and draws routes.
- **Google Maps:** paste an API key (the **API key** field) enabled for the Geocoding, Distance Matrix and Directions APIs, restricted to them. Google bills each request, and its travel times are never kept, as its terms require.
- **OSRM:** enter the address of your own OSRM server and its profile, usually driving. It gives travel times and routes, but doesn't geocode.

Then choose the provider under **Geocoding**, **Travel times** or **Routes on maps**, and select **Save**. Addresses that waited for a geocoding provider are tried at the next run. A saved key is never shown again; enter a new one to replace it, or tick **Remove the key**.

## Who serves a territory

<YouTube video="geo-territories" title="Video of choosing who serves a territory" start={148} end={171} />

With Dispatch on, the last card of the territory's form, **Who Serves It**, lets you choose the **Technicians** and the **Teams** that work in the territory. Dispatch offers them first for its work, and only them when the dispatch settings say so. Leave them empty for anyone.
