---
sidebar_label: Assets
title: Assets
description: "Keep equipment, vehicles and customer units with types, parts, warranty and meters, and book them without double booking."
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
| **Feature** | Assets; Fleet to book vehicles and equipment and keep van stock; Asset Relationships; Software Licenses |

<AskYourAdmin />

## Add an asset type

<YouTube video="field-service-assets" title="Video of adding an asset type with attributes and meters" start={84} end={137} />

1. Go to **Assets** → **Asset types** and select **Add asset type**.
2. Enter a name, such as *Boiler* or *Service van*, and choose its category.
3. Under **Attributes**, select **Add attribute** for each value every asset of this type records, such as *Refrigerant* (text) or *Output kW* (a number). The trash button removes one.
4. Under **Meters**, select **Add meter** for each reading taken on it, such as *Hours run* or *Odometer*, with the unit. Leave **Only goes up** ticked for a meter that only counts up; a lower reading is then refused.
5. Select **Save**.

## Add an asset

<YouTube video="field-service-assets" title="Video of adding an asset" start={137} end={223} />

1. Go to **Assets** → **Assets**, select **Add asset** and choose its type.
2. Enter its name, and its serial number, manufacturer and model. Leave the asset number empty for the next one.
3. Under **Owner and place**, choose who owns it: the business, a customer, an account or a contact (an account and a contact are offered only while Accounts and the CRM's contact management are on), then search for them by name. Choose the asset it is part of, if any, and enter where it is: choose the country first, and the address fields follow that country's format.
4. Enter when it was installed and its warranty, and fill in the values its type records.
5. Set its **State**: Active, In service, Out of service or Retired. Pick any **Documents** it needs, such as manuals and certificates, from the media library (or upload them there).
6. Select **Save**. The asset's page opens, with **Work orders** and **Add part** buttons in its bar.

Search the list by name, number or serial number, and filter it by category, type and state.

A contact's page lists the assets they own, and so does an account's, on its **Service** tab. **Add an asset** there starts one with the contact as its owner, and **All**, shown when they own more assets than the card lists (ten), lists every asset they own.

<YouTube video="field-service-assets" title="Video of finding assets, who owns them and their history" start={223} end={294} />

A vehicle the business owns has a **Vehicle** section for its plate and VIN. The section also shows on a customer's vehicle, but what is typed there isn't saved.

An asset with assets inside it can't be deleted, and neither can one that other records point to, such as a vehicle that trips were driven in. Set its state to **Retired** instead; the page says what points to it.

## Life cycle and discovered assets

In the **Life cycle** card, choose where the asset is in its life: Ordered, In stock, Deployed, In repair, Retired or Disposed. Only deployed assets count toward an agreement's **Assets of the account** quantity; tick **Count on agreements** on the asset types that count.

An asset another system keeps up to date, such as a monitoring tool, shows the keys it is known by under **Known by**. When you change one of its values, it is kept by hand: the other system no longer overwrites it. **Kept by hand** lists those values; clear one to let the other system write it again. When a monitoring tool first reports a device whose serial number is on one of your assets, such as a laptop you sold, shipped or fitted on a work order before its agent was installed, the tool keeps that asset up to date instead of adding a second one. The asset must belong to the same customer as the device, or to no customer, and its manufacturer must be the same or empty; otherwise the tool adds a new asset and leaves yours as it is. Map the tool's organizations to accounts before the first sync, because a device without an account isn't matched to a customer's asset. It works the other way too: a serialized unit delivered after the tool reported it takes that asset. Keep serial numbers unique to make this work: when two of a customer's assets have the same serial number, the tool adds a new asset.

## Relationships and impact

With **Asset Relationships** on, an asset's page has a **Relationships** card:

1. Under **This asset**, choose how it relates to another one: depends on, runs on, connected to, installed on, contains, backed up by, or their reverse.
2. Choose the **Other asset** and select **Add relationship**. The cross beside a relationship removes it.

**Impact** lists what a failure of this asset would affect: the assets that depend on it, run on it, are installed on it or sit inside it, and theirs in turn, up to ten steps away.

An asset linked to another record (a relationship, a ticket, a change) can't be deleted. Set its state to **Retired** instead.

## Software licenses

With **Software licenses** on, go to **Assets** → **Software licenses** and select **Add software license**. Enter the product, version, publisher, where it was bought (never the license key), the number of seats and the last day it is valid, then choose the account it belongs to and the assets it is installed on. A license can't be installed on more assets than it has seats.

An asset's page lists the licenses installed on it. With **Follow-ups** and **Notifications** on, the people who manage assets get one notification 30 days before a license or a warranty ends. Your administrator can change when under **Settings** → **Follow-ups**, where the days are counted from 90 days before the last day.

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
