---
sidebar_label: Set up your store
title: Set up your store
description: "Go from a new site to your first sale: store details, currency, payments, shipping, taxes, a first product, a test order and staff roles."
technical_manual:
  - modules/store-setup
---

A new store takes a few steps before its first sale: its name and contact details, how customers pay, where you ship, and a product to sell. The setup guide lists them in order, shows which are done, and does the simple ones for you.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Set up your store** |
| **Permission** | Set up the store |
| **Feature** | Commerce, with the features of each step |

<AskYourAdmin />

Watch the video for a tour of the setup guide, from a new site to a first sale.

<YouTube video="set-up-your-store" title="Set up your store in CrestApps for Orchard Core" />

## Start a new store

When you set up a new site, choose the **Online store** recipe. Your site starts with:

- Products, the cart and checkout, orders, shipping, taxes and payments turned on.
- A **Product** type with a price, a description and pictures.
- Your catalog as the home page, with a search and filters.
- The **CrestApps Theme**, with color schemes and your logo.

To sell courses, choose the **Training business** recipe instead: see [Start a training business](/docs/user-manual/learning/start-a-training-business).

On a site you already have, the guide shows the steps for the features you've turned on.

## Follow the guide

<YouTube video="set-up-your-store" title="Opening the guide" start={84} end={105} />

Open **Commerce** → **Set up your store**. The step to do next is open. Each step says what it's for, and either has a short form to fill in or a link to the page where it's done in full. A tick shows a step that's done. The bar at the top shows how many steps are left.

1. **Your store's details.** Your store's name, the email customers write to, and optionally your phone and address. They're printed on receipts, invoices and order emails.
2. **Your currency.** The currency your prices are in and customers pay in. Choose it in the guide and click **Use this currency**: it is the one place the store's currency is set, because **Settings** → **Commerce** → **Checkout** only picks the checkout's layout.
3. **Take card payments.** Make an account at stripe.com and copy your keys into the Stripe settings. Start with the test keys, so you can try a sale without real money.
4. **Take bank transfers** (optional). Enter how customers pay you from their bank. Their order waits until you mark it paid.
5. **Ship your products.** Enter one rate for every order, wherever it goes. You can add zones by country, rates by weight or free shipping later, under **Shipping zones**.
6. **Charge tax.** Add a rule for each tax you charge. Skip it if you don't charge tax yet.
7. **Verify business tax numbers** (optional). A business customer is taxed as a consumer until you check their tax number and turn on **Tax ID verified** on their record. The step is open when a tax rule treats businesses and consumers differently and a business customer has no verified number.
8. **Add your first product.** Give it a name, a price and pictures, and publish it. It's on sale as soon as it's published.
9. **Place a test order.** Open your store, add the product to the cart and check out. With Stripe in test mode, pay with the card 4242 4242 4242 4242, any date in the future and any three digits. No money is taken. Then refund or cancel the order under **Commerce** → **Orders**.
10. **Add roles for your staff** (optional). See below.

Choose **Skip this step** for a step you don't need, such as shipping when you sell only services. **Do this step after all** brings it back. When every step is done or skipped, the guide says your store is set up.

## Roles for your staff

<YouTube video="set-up-your-store" title="Roles for your staff" start={220} end={244} />

**Add the staff roles** adds four roles, each allowed what that job needs:

| Role | What it can do |
| --- | --- |
| **Store manager** | Products, orders, refunds, stock, shipping, customers, promotions, reviews, the marketplace, the point of sale registers and reports. |
| **Warehouse** | Pick, pack and ship orders, and receive and count stock. |
| **Customer support** | Look up, change and refund orders, and manage customers, subscriptions and bookings. |
| **Marketing** | Promotions, coupons, reviews and product feeds, and edit products and pages. |

Each role gets what the features turned on now allow it. When a commerce feature is turned on later, the staff roles get what that feature allows them too. Give a staff member a role under **Security** → **Users**. Change what a role can do under **Security** → **Roles**. A role that was there already is left as it is.

## How your store looks

Your store uses the [CrestApps Theme](../administration/site-theme.md). Its header has your logo and site name, your main menu, the cart, the market picker and the customer's account menu. Upload your logo and pick your colors under **Design** → **Themes**, with the **Settings** and **Schemes** buttons on the card of the theme. The logo on receipts is a separate one, under **Settings** → **Commerce** → **Receipts**.
