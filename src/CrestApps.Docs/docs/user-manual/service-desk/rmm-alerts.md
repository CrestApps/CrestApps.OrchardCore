---
sidebar_label: RMM alerts and devices
title: RMM alerts and devices
description: "Connect your remote monitoring and management (RMM) tool so its alerts open tickets, its devices become assets, and its organizations map to your accounts."
technical_manual:
  - modules/rmm
---

Connect your **RMM tool** (the remote monitoring and management tool your technicians use) and its alerts open tickets on their own, its devices appear as assets of the right account, and the number of devices can price an agreement.

| | |
| --- | --- |
| **Menu** | **Settings** → **Integrations** → **RMM connections**, **RMM account mappings**, **RMM alerts** |
| **Permission** | Manage integrations |
| **Features** | RMM Integration and a provider, such as RMM Integration - NinjaOne |

<AskYourAdmin />

## Connect the tool

1. In your RMM tool, create an API client with client credentials and note its client id and secret.
2. Go to **Tools** → **Data connectors** → **Connections** and add an **HTTP API** connection with the tool's address (`https://...`) and **OAuth 2.0 (token endpoint)** authentication: the tool's token endpoint (for NinjaOne, the address followed by `/ws/oauth/token`), the client id and the client secret. The scope defaults to `monitoring`.
3. Go to **Settings** → **Integrations** → **RMM connections** and click **Add connection**.
4. Enter a **Name**, choose the **RMM tool** and the **Data connection**, and type a **Webhook key** of your choice, or pick one of the site's secrets. The key is kept with the data connection, so choose that first. **Remove the saved webhook key** clears it, and webhooks are then refused.
5. Choose the **Triage desk** for alerts of organizations nobody mapped, and optionally a **Desk** for the others and an **Asset type** for new devices.
6. Tick **Solve the ticket when the alert clears** if a cleared alert should solve its ticket.
7. Save. Open the connection again and copy the **Webhook address**. In the RMM tool, send the alert webhooks there with the webhook key in the header the page names.

## Map organizations to accounts

Each organization in the RMM tool is one of your customers. Go to **RMM account mappings**, click **Add mapping**, choose the connection, the **Organization** and the **Account**, and optionally a **Desk** for its alerts. Until an organization is mapped, its alerts go to the triage desk without an account, and the next sync opens one ticket there asking you to map it.

## Alerts

When the tool raises an alert, a ticket opens with the alert, the device and its severity, for the mapped account. If the tool raises the same alert again while it is open, no second ticket opens: the alert counts it. When the alert clears, the alert is marked **Cleared**, and the ticket is solved if the connection says so (a ticket someone already solved or closed is left as it is).

**RMM alerts** lists every alert with its state, severity, device, account and ticket. Filter by connection or state, and click **Open ticket** to go to its ticket.

## Devices

Click **Sync devices now** in a connection's actions, or let asset discovery run: the tool's devices are read, each with its organization's account. With Assets on, they become assets of the connection's asset type, owned by the account, and an alert's ticket is linked to its device's asset. A device the tool no longer lists is kept but stops counting.

In an agreement, a quantity can come from **RMM devices of the account**: the number of active devices of the agreement's account.
