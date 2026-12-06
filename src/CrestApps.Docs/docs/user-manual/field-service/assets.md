---
sidebar_label: Assets
title: Assets
description: "Keep the equipment, vehicles, tools and customer units you service or use, with their types, parts, warranty and meter readings, and book vehicles and equipment so they can't be double-booked."
technical_manual:
  - modules/assets
---

Assets are the things you service or use: your own vans, equipment and tools, and the units installed at your customers. Each asset has a type, which says what it records and which meters are read on it.

Watch the short video of adding an asset type and an asset, then follow the steps below.

<YouTube video="field-service-assets" title="Narrated video of adding an asset type, an asset, its owner and a meter reading" />

| | |
| --- | --- |
| **Menu** | **Assets** → **Assets**, Asset Types |
| **Permission** | Manage assets; View assets to see them |
| **Feature** | Assets; Fleet to book vehicles and equipment and keep van stock |

<AskYourAdmin />

## Add an asset type

<YouTube video="field-service-assets" title="Video of adding an asset type with attributes and meters" start={84} end={137} />

1. Go to **Assets** → **Asset Types** and select **Add Asset Type**.
2. Enter a name, such as *Boiler* or *Service van*, and choose its category.
3. Under **Attributes**, list the values every asset of this type records, such as *Refrigerant* (text) or *Output kW* (a number).
4. Under **Meters**, list the readings taken on it, such as *Hours run* or *Odometer*, with the unit. Leave **Only goes up** ticked for a meter that only counts up; a lower reading is then refused.
5. Select **Save**.

## Add an asset

<YouTube video="field-service-assets" title="Video of adding an asset" start={137} end={223} />

1. Go to **Assets** → **Assets**, select **Add Asset** and choose its type.
2. Enter its name, and its serial number, manufacturer and model. Leave the asset number empty for the next one.
3. Under **Owner and place**, choose who owns it: the business, a customer, an account or a contact (an account and a contact are offered only while Accounts and the CRM's contact management are on), then search for them by name. Choose the asset it is part of, if any, and enter its address.
4. Enter when it was installed and its warranty, and fill in the values its type records.
5. Set its **State**: Active, In service, Out of service or Retired. Attach any **Documents** it needs.
6. Select **Save**. The asset's page opens, with **Work Orders** and **Add a Part** buttons in its bar.

Search the list by name, number or serial number, and filter it by category, type and state.

A contact's page lists the assets they own, and so does an account's, on its **Service** tab. **Add an asset** there starts one with the contact as its owner, and **All**, shown when they own more assets than the card lists (ten), lists every asset they own.

<YouTube video="field-service-assets" title="Video of finding assets, who owns them and their history" start={223} end={294} />

A vehicle the business owns has a **Vehicle** section for its plate and VIN. The section also shows on a customer's vehicle, but what is typed there isn't saved.

An asset with assets inside it can't be deleted, and neither can one that other records point to, such as a vehicle that trips were driven in. Set its state to **Retired** instead; the page says what points to it.

## Record a meter reading

<YouTube video="field-service-assets" title="Video of recording a meter reading" start={294} end={317} />

On an asset's page, under **Meter readings**, choose the meter, enter the reading and select **Record**. The readings show newest first.

## Book vehicles and equipment

<YouTube video="field-service-fleet-and-van-stock" title="Narrated video of booking a vehicle and equipment, the default driver and van stock" />

With **Fleet** on, a vehicle, equipment or tool the business owns has a **Fleet** section:

- **Book it for visits** gives it its own Equipment calendar, found under **Calendars**, which refuses two bookings at once. Dispatch books it only for work order types that need the equipment.
- **It carries stock** gives it its own Inventory location, so the parts it carries are counted, and parts used on a job come off it.
- Enter its capacity and fuel.
- Once the Fleet card is saved, **Drives it by default** appears for choosing its usual driver.

<YouTube video="field-service-fleet-and-van-stock" title="Video of the Fleet card, its default driver and the stock a van carries" start={76} end={218} />

A van's stock location doesn't show among the locations on **Settings** → **Commerce** → **Inventory**, and orders are never taken from it. To put stock on a van, go to **Commerce** → **Inventory** and use **Receive or adjust** at the van's location, or **Move between locations** from another one.
