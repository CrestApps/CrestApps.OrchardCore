---
sidebar_label: Inventory
title: Inventory
description: "Track stock per location, receive and move it, take pre-orders, send back-in-stock emails and order from suppliers."
technical_manual:
  - modules/inventory
---

**Inventory** counts how many units of each product, and each variant, you have on hand. Every change is recorded: stock that arrives, corrections, counts, and later what customers buy. You can always see why a number is what it is.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Inventory**; **Commerce** → **Purchase orders**; **Settings** → **Commerce** → **Inventory** |
| **Permission** | **View inventory** to look, **Manage inventory** to change stock and the settings |
| **Feature** | Inventory; **Back-in-Stock Alerts** to email shoppers when a product is back; **Purchase orders** to order stock from suppliers |

<AskYourAdmin />

## Start counting a product

This video walks through counting stock, changing it, importing counts, locations, purchase orders and what shoppers see:

<YouTube video="inventory" title="Video overview of inventory" />

Stock is counted for content types that have the **Inventory** part:

1. Under **Design** → **Content Definition** → **Content Types**, edit your product type and add the **Inventory** part.
2. Go to **Commerce** → **Inventory** and click **Find products to count**. Every product of that type, and each of its variants, gets a line with nothing on hand.

From then on, saving a product keeps its lines up to date: a new variant gets its own line, and a removed variant's line is archived with its history.

On the product's editor, the **Inventory** section sets how its stock is kept:

| Setting | What it does |
| --- | --- |
| **Count stock** | Untick it to stop counting the product. Its lines are archived. |
| **Allow backorders** | Keep selling when none are left. |
| **Low-stock threshold** | Stock counts as low at this many or fewer. Leave it empty to use the store's default. |
| **Ships from** | Optional, for a product not out yet: the date it ships. With **Allow backorders** ticked, buyers pre-order it while none are in stock. See [Sell before a product is out](#sell-before-a-product-is-out). |

Below the settings, **On hand** lists each variant with how many are available, and a **Change** button that opens it under **Commerce** → **Inventory**.

## Find stock

**Commerce** → **Inventory** lists every product and variant counted, with the fewest available first. Search by SKU or product name, and show **Low stock**, **Out of stock** or **Backordered** lines.

Each line shows:

- **On hand:** the units you hold;
- **Reserved:** units held for orders being paid for;
- **Available:** what can still be sold, which is on hand minus reserved.

## Change stock

<YouTube video="inventory" title="Video of receiving, adjusting and counting stock" start={120} end={169} />

Open a line to change it. Each change needs only a number and, if you like, a reason:

- **Received** records stock that arrived, such as a delivery. Enter how many came in.
- **Adjusted** records a correction up or down, such as damaged or found units. Enter a negative number to take stock away.
- **Count** records how many you counted. The count replaces what's on hand, and the history records the difference.

The history lists every change, newest first, with when it happened, what it was, the change, what was on hand after it, and who made it. **Recount from history** recomputes what's on hand from that history, for when a number looks wrong.

Two people changing the same line at once can't overwrite each other: the second is asked to try again.

## Stock in several locations

<YouTube video="inventory" title="Video of the inventory settings and locations" start={232} end={274} />

Keep stock in more than one place, such as a warehouse and a shop, under **Settings** → **Commerce** → **Inventory**, **Locations**:

1. Fill in the blank **Add a location** with its **Name**, such as *Main warehouse*, and, if you like, an **Address**.
2. Tick **Show to shoppers** for a place buyers can visit or pick up from, such as a shop. Shoppers and storefront apps then see whether products are in stock there, with the location's name and address. Leave it off for a warehouse: its stock and address stay with your staff. It's off for every location until you tick it, including locations you had before this setting existed.
3. Click **Save**. A new blank location is there for the next one.

The **Default location** is always there. It holds the stock you counted before there were locations, and stock imported without a location; rename it, but it can't be removed. Tick **Remove this location** to remove another: units still there stay on their items and can be moved to another location.

With more than one location, each item's page under **Commerce** → **Inventory**:

- lists its stock **By location**, with what's **On hand** and **Available** at each, and what's held for orders;
- asks where under **Receive or adjust** and **Count**, such as *At Main warehouse*: a count replaces what's on hand at that location;
- has **Move between locations**: choose **From** (with what it has available), **To**, how many and a note, and click **Move**. Only available units move, and the total on hand doesn't change. The history shows *Moved out* and *Moved in*, each with its location.

The list and the labels shoppers see count every location together.

**Which location an order takes from.** An order takes its units of each item from one location that has them all, trying the locations from the top of the list. An order picked up at one of your shops takes them from that shop's stock location first; see [Store pickup](shipping.md#store-pickup). Returned items go back where they were sold from, or where you choose when you receive them.

## Order stock from suppliers

<YouTube video="purchase-orders-and-stock-alerts" title="Starting a purchase order from low stock" start={84} end={115} />
<YouTube video="inventory" title="Video of a purchase order" start={274} end={323} />

With the **Purchase orders** feature on, **Commerce** → **Purchase orders** keeps the stock you order from suppliers, and receives it into a location.

1. Click **Add purchase order**, and enter the **Supplier** (earlier suppliers are suggested), the **Supplier's email**, where to **Receive at**, what currency the costs are in (**Costs in**), when it's **Expected**, and a **Note**.
2. Leave **Start with the items that are low on stock where it's received** ticked to fill it with what's running low, each ordered up to twice its low-stock threshold, or untick it to start empty. Click **Start the order**.
3. Under **Add items**, click **Find items to order**, search by SKU or name, and click **Save**. Each comes in with a quantity of 1. Set how many are **Ordered** and the **Unit cost** of each, or tick **Remove**. The total adds up as you save.
4. When you've sent it to the supplier, click **Mark as ordered**. Its items can no longer change; the costs still can.

When stock arrives, enter what came under **Arrived now**, and click **Receive what arrived**, or **Receive everything** for all that's still to come. The units go on hand at the location, and each item's history shows *Received* with the purchase order's number. The order shows **Partly received** until everything is in, then **Received**.

**Cancel order** stops what's still to come; what was received stays in stock. A draft can be deleted. The list shows the open orders, newest first; search by number or supplier, and **Show** picks **Drafts**, **Ordered**, **Partly received**, **Received**, **Canceled** or **All**.

The supplier isn't emailed: send them the order yourself.

### Suppliers as accounts

When your site has **Accounts**, a supplier can be an account. Open the account, go to its **Supplier** tab, tick **This account is a supplier**, and fill in its **Supplier code**, **Order e-mail**, **Our account number**, **Lead time (days)** and **Currency**. On a purchase order, pick it under **Supplier account**: its name and order e-mail fill in when you save, and a new order expects its stock after the lead time. The account's page then shows the **Supplier** tab with its newest purchase orders.

### Supplier price lists

A supplier account can have a price list: what it charges you, in its **Currency**. Open the account's editor, go to its **Supplier** tab and, under **Price list**, click **Add price** for each price:

- **Item**: the product or variant, found by SKU or name.
- **From quantity**: the quantity the price starts at. Add a row per quantity break, such as 600 each from 1 and 560 each from 10.
- **Unit cost**: what one unit costs.
- **First day** and **Last day**: when the price is valid. Leave them empty for a price with no start or end.
- **Lead time (days)**: how long the supplier takes at this price. Leave it empty for the supplier's usual **Lead time (days)**.

Click **Remove** on a row to take a price off, then save the account. The account's page shows the prices on its **Supplier** tab.

The prices fill in costs for you; you can still change any cost.

- On a purchase order from the supplier, an item you add starts at the supplier's price for its quantity, and changing the quantity moves it to the right quantity break, until you type a cost of your own. A new order started with the items low on stock starts them at the supplier's prices, and expects the stock after the longest lead time.
- On a requisition, an item you add starts at its usual supplier's price. An item without a usual supplier gets the supplier with the lowest valid price.
- **Create purchase orders** prices each line at its supplier's price for all the units of the item on the order, gives a line without a supplier the supplier with the lowest valid price, and expects the stock after the longest lead time. A line without a price keeps the requisition's cost.

A price applies only on the days it is valid, and only to orders and requisitions in the supplier's currency.

### Approval of large purchase orders

With **Approvals** on, add a policy for the **Purchase order** approval type under **Approvals** → **Policies**, with the amount from which an approval is needed. **Mark as ordered** on a purchase order of that total or more shows **Waiting for approval** and asks the approvers; once approved it is ordered, and if rejected it goes back to a draft.

## Ask for stock to be bought

With the **Purchase Requisitions** feature on, **Commerce** → **Requisitions** keeps requests to buy stock for a job, a ticket or a customer.

1. Click **Add requisition**, say what it's **For**, and optionally the **Ticket** and the **Customer** it is for, where to **Receive at**, the currency, and when it's **Needed by**. Click **Start the requisition**.
2. Under **Add items**, click **Find items to buy**, pick them and click **Save**. Set the **Quantity** and **Unit cost** of each.
3. Click **Submit to purchasing**.

Purchasing picks the **Supplier** of each line (a line left without one gets the supplier with the lowest price on the [supplier price lists](#supplier-price-lists)), then clicks **Create purchase orders** on a requisition, or **Order Submitted** on the list for all of them. Each supplier gets one draft purchase order with the lines for it; the requisition shows the purchase order of each line. As the purchase orders are received, the requisition's **In** column fills up, and it shows **Ready to deliver** once everything is in.

An accepted quote can make the requisition for you: on the quote, convert its hardware section to **Purchase requisition**. Each item of the section that is counted in stock becomes a line, from the product's usual supplier (else the supplier with the lowest price), at the supplier's price when it has one, else the quote's cost.

You see the requisitions you asked for; people who manage requisitions see them all. A draft can be deleted; after that, **Cancel requisition** stops it.

### Take from stock, then deliver

Before ordering, **Take from stock** holds what is already in stock for the requisition, so only the rest is bought. What arrives on its purchase orders is held for it too, so nobody else uses it.

When everything (or part of it) is in, enter the **Serial numbers to deliver** of serialized items and click **Deliver what's ready**. The units leave stock for the requisition's customer, and the requisition shows **Delivered** once every unit is. Canceling a requisition lets go of what was held for it.

## Serial numbers and lots

With the **Serial and Lot Tracking** feature on, open a product and, in its **Purchasing** card, set **Track units by** to **Serial number** or **Lot**. With Assets on, **Delivered units become** picks the asset type a delivered unit becomes.

- When a purchase order arrives, enter the serial numbers of a serialized item (one per line) under **Arrived now**, or the lot and its use-by date. A receipt without them is refused, and a serial number can't be received twice.
- **Commerce** → **Serial numbers** lists them; search by number and **Show** those in stock or issued. A serial number's page shows where it came from, where it is, and who it went to. **Issue** gives it to a customer.
- A serial number can be issued once. Lots are used oldest first.
- **Move between locations** of a serialized item asks for the **Serial numbers** that move: pick them from those at the **From** location, one per unit. The serial number's page then shows the move under its history.
- When an order ships, its serial numbers leave stock: on the order's **New shipment** form, pick the **Serial numbers** of each serialized item, or leave them empty to send the units received first. The serial numbers are checked again when the shipment is marked shipped. An order nobody ships, such as one paid at the counter, hands over the units received first when it is paid. A returned shipment, an order return, or an order canceled or refunded with its stock put back puts the serial numbers back in stock.
- Parts used on a work order leave the van or location with their serial numbers: see [Work orders](../field-service/work-orders.md#work-a-work-order).
- A serial number is never in two places: one that isn't in stock at the location can't be issued, moved or shipped.
- A serialized unit delivered to a customer (on a requisition, an order or a work order) becomes the customer's asset, linked to what it was delivered for. When a monitoring tool already reported a device with that serial number, the unit takes that asset, and a device reported after it was delivered keeps the same asset: the customer never gets the device twice.

### From a quote to the customer's assets

1. The customer accepts a quote with a hardware section. Convert the section to **Purchase requisition**: a submitted requisition for the quote's customer appears under **Commerce** → **Requisitions**.
2. Purchasing picks the suppliers and clicks **Create purchase orders**, then **Mark as ordered** on each purchase order (a large one may wait for approval first).
3. When the hardware arrives, receive it on the purchase order with its serial numbers.
4. On the requisition, enter the serial numbers and click **Deliver what's ready**. Each router, firewall or switch becomes one of the customer's assets, of the type its product names.

Inventory, purchase orders, requisitions and serial numbers don't need the store: a site without Carts, Checkout or Orders can use them all.

## Export and import counts

<YouTube video="inventory" title="Video of importing counts from a CSV file" start={169} end={201} />

**Export CSV** downloads every product and variant counted, one per line, with its **Sku**, **Title**, **ContentItemId**, **VariantId**, **OnHand**, **Reserved**, **Available** and **LowStockThreshold**. It opens in any spreadsheet program.

To set many counts at once, such as after a stocktake:

1. Export the stock, and change the **OnHand** column to what you counted.
2. Click **Import CSV**, choose the file, and click **Import**.

Each line is found by its **ContentItemId** and **VariantId**, or by its **Sku** when those are missing or come from another site. Only **OnHand** is read; the other columns can stay or go. A line whose count differs is recorded as a **Count** with the reason *Imported from stock.csv.*, and a line that already matches is left alone.

If any line has a problem, such as a SKU nothing has, a SKU two variants share, the same item twice, or a count that isn't a whole number, nothing is imported. The first problems are listed by line, so you can fix the file and import it again. A file can have up to 10,000 lines.

## Low-stock alerts

<YouTube video="purchase-orders-and-stock-alerts" title="Low stock alerts" start={216} end={237} />

When a product or variant drops to its low-stock threshold or sells out, users in the roles chosen under **Settings** → **Commerce** → **Inventory** get a notification, such as *Low stock: Mug* with *Only 4 of Mug left.*, or *Out of stock: Mug*. It's sent when the stock drops to the threshold, and again if it sells out, not on every sale in between. Notifications need Orchard Core's **Notifications** feature.

With **Workflows** enabled, the **Low Stock** event starts a workflow at the same moment, for example to email a supplier. Its input has the product as `ContentItem`, and `Sku`, `Title`, `Available`, `LowStockThreshold` and `SoldOut`.

## In-stock filter for listings

With **Product listing** enabled, a listing can offer an **In stock** filter that shows only products some of which can be bought now. A product with variants is in stock when any variant is. A product on backorder isn't, and a product you don't count always is. Listings that offer every filter show it on their own; for a listing whose filters you chose, tick **In stock** under **Choose filters**. A product that sells out leaves the filtered list right away, and comes back when you receive more.

## What shoppers see

<YouTube video="inventory" title="Video of low stock and out of stock on the shop" start={323} end={339} />

On product pages and listing cards, under the **Add to cart** button, shoppers see one of these:

| Label | When |
| --- | --- |
| **In stock** | More than the low-stock threshold is available. |
| **Only 3 left** | The threshold or fewer is available, with the number. |
| **Out of stock** | Nothing is available. **Add to cart** is turned off. |
| **Available on backorder** | Nothing is available, but the product allows backorders. |
| **Pre-order: ships** and the date | Nothing is available, the product allows backorders, and its **Ships from** date is still to come. The button reads **Pre-order**. |

Exact numbers above the threshold stay private. For a product with variants, the label follows the options the shopper picks, and the list of variants marks each one, such as *L / Matte — $29 (Out of stock)*.

The cart won't take more than is available. It says *Only 3 of Mug left.* when a shopper adds too many, and stops the checkout when a line has sold out since it was added. Units a shopper's own unpaid checkout holds still count as theirs, so coming back to the cart from checkout doesn't make their items look sold out.

## Sell before a product is out

To take orders for a product before it's released:

1. On the product's editor, under **Inventory**, tick **Allow backorders**.
2. Set **Ships from** to the day it ships.

While none are in stock and the date is still to come, the product shows *Pre-order: ships* with the date, and its button reads **Pre-order**. The cart, the mini cart, the order's page and your order page show the date on the line, as it was when the order was placed. After the date, the product is sold as an ordinary backorder; once you receive stock, it's sold from stock.

## Tell shoppers when it's back

<YouTube video="purchase-orders-and-stock-alerts" title="Back in stock alerts" start={142} end={166} />

With the **Back-in-Stock Alerts** feature on, the page of a sold-out product that doesn't allow backorders shows *Sold out. Get an email when it's back:* under **Add to cart**, with an email box and **Notify me**. For a product with variants, it shows while a sold-out variant is picked, and asks about that one. A signed-in shopper's email is filled in.

When the product or variant comes back in stock, such as when you receive more, everyone waiting is emailed *... is back in stock*, oldest request first, with a link to the product. Each request gets one email. The item's page under **Commerce** → **Inventory** says how many shoppers are waiting.

- The link to the product needs your site's **Base URL** under **Settings** → **General**; without it the email names the product only. Your site's email must be set up.
- One email address can ask about 10 products a day, and one visitor can send 20 requests an hour.
- A restock emails up to 500 shoppers; the rest are emailed when the item next comes back.
- A shopper's requests are part of their data: a customer's **Download data** includes them, and **Erase personal data** deletes them. See [Privacy requests](customers.md#privacy-requests).

## When customers buy

With **Orders** enabled, stock follows each order:

1. **Checkout starts:** the units the buyer is getting are held for them, so nobody else can buy them while they pay. The held units show as **Reserved**, and the item's page lists the orders holding stock and until when.
2. **Not enough left:** if a counted product doesn't have enough available units, and doesn't allow backorders, the buyer is sent back to the cart with a message such as *Only 1 of Mug left. Lower the quantity to check out.* or *Mug is out of stock. Remove it to check out.* Nothing is held for that order.
3. **Paid:** the held units are sold. They leave **On hand**, and the history shows **Sold** with the order.
4. **Not paid:** when the checkout is canceled, fails or is abandoned, or the hold runs out, the units are released and can be bought again. After a card is declined online, the buyer can usually pay again, so the units stay held until the hold runs out. A payment that arrives after the hold ran out still sells the units, even if that takes the count below zero.

5. **Refunded or canceled by the store:** when you tick **Put the items back in stock** on the order, what it sold goes back **On hand**, and the history shows **Returned** with the order.
6. **Returned by the buyer:** with the **Returns** feature, the items you tick when a return arrives go back **On hand**, at the location you choose or where they were sold from, and the history shows **Returned** with the return's number. See [Returns and exchanges](returns.md).

Two buyers can't both get the last unit: the second is told to try again.

## Settings

Under **Settings** → **Commerce** → **Inventory**:

| Setting | What it does | Default |
| --- | --- | --- |
| **Low-stock threshold** | Stock counts as low at this many available units or fewer, for products without their own. Changing it updates every product that uses the default. | 5 |
| **Hold stock for (minutes)** | How long units stay held for a buyer who started checkout and hasn't paid. | 60 |
| **Notify about low stock** | The roles whose users are told when a product runs low or sells out. | Administrator |
| **Locations** | The places you keep stock, in the order orders take units from them. See [Stock in several locations](#stock-in-several-locations). | The default location |

## Recipes and deployments

A recipe can set counts with a **Stock** step, finding each item by its ids or its SKU; see the [Inventory technical manual](../../modules/inventory.md) for its format.

To copy counts to another site, add the **Stock** step to a deployment plan (**Commerce** category). It exports every item with its ids and SKU. The products themselves need a content step, before the **Stock** step.

Supplier price lists have the **SupplierPrices** recipe step and the **Supplier price lists** deployment step (**Inventory** category). Importing a supplier's list replaces its prices; a price can name its item by SKU. Put the supplier accounts and the stock before it. A supplier's price file (CSV) isn't imported directly: turn it into the recipe step.

## Try a sample

The **Product listing: online store sample** recipe (**Configuration** → **Recipes**) counts every product it adds: most have 25, a few are running low, and the *Adventure Works Everyday Backpack* is sold out, so the shop shows each label.

## Related pages

- [Products and currencies](products-and-currencies.md)
- [Carts and orders](carts-and-orders.md)
- [Returns and exchanges](returns.md)
- [Shipping](shipping.md)
