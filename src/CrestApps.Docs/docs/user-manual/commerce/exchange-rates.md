---
sidebar_label: Exchange rates
title: Exchange rates
description: Keep the rate of each currency you bill in to the one your store reports in.
technical_manual:
  - modules/exchange-rates
---

If you bill customers in more than one currency, keep exchange rates so every invoice records what it was worth in the currency your store reports in.

<YouTube video="exchange-rates" title="Video of exchange rates: the reporting currency, adding rates, and the rate on the ledger" />

You need the permission **Manage exchange rates** to use the pages below.

## Set the reporting currency

<YouTube video="exchange-rates" title="Video of setting the reporting currency" start={73} end={110} />

1. Go to **Settings** → **Commerce** → **Exchange rates**.
2. Enter your **Reporting currency**, such as USD.
3. Click **Save**.

## Add a rate

<YouTube video="exchange-rates" title="Video of adding an exchange rate" start={110} end={153} />

1. Go to **Commerce** → **Exchange rates** and click **Add exchange rate**.
2. Enter the **Currency** (such as EUR), what it **Converts to** (your reporting currency), the **Rate** (what one unit is worth, such as 1.08) and the day it holds **From**.
3. Click **Save**.

A rate holds until you add a later one for the same currencies; there is one rate per currency and day: a second rate for the same pair and day is refused with "... already has a rate on that day. Change that one instead." You only need rates one way: a rate from EUR to USD also gives USD to EUR.

## Change or delete a rate

On the list, **Edit** corrects a rate and **Delete** removes it after you confirm. Documents issued already keep the rate they were issued with. The list shows the newest day first.

## What uses the rate

<YouTube video="exchange-rates" title="Video of the rate an invoice records" start={217} end={259} />

When an invoice in another currency is issued, it records the rate of its issue day, and so does what it adds to the customer's balance. Changing or deleting a rate later never changes invoices already issued. Reports on invoices can then show totals in your reporting currency. An invoice in a currency with no rate yet is issued without one.

To see the rate an invoice recorded, open the issued invoice, click **Open the transaction** beside **Ledger**, and read the row **Exchange rate**, such as *1 EUR = 1.08 USD*. The invoice page itself does not show it.

No rate provider comes with the product, so **Fetch rates from** offers only **Nowhere: rates are entered by hand** until a provider module is installed on your site. The settings also hold **Currencies to fetch**, which does nothing without a provider. With a provider installed, choose it under **Fetch rates from** and list the **Currencies to fetch**: each day's rates are then added for you, and rates you entered yourself are kept.
