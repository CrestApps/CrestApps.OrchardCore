---
sidebar_label: API Keys
title: "API Keys for the AI API"
description: Make a server key for a back-office system and a browser key for a web page, choose what each may do, and disable or delete keys.
technical_manual:
  - ai/conversations-api
---

An **API key** lets another system or a web page use the site's AI without a person signing in. A CRM can start AI calls and read their conversations with a **server key**, and a web page can chat with one AI profile with a **browser key**. An administrator makes the keys in the admin, chooses what each one may do, and can switch it off at any time.

| | |
| --- | --- |
| **Menu** | **Artificial Intelligence** → **API keys** |
| **Permission** | Manage AI API keys |
| **Feature** | AI Chat WebAPI |

<AskYourAdmin />

This video makes a server key and a browser key, then disables and deletes keys, and shows the permission and the tools for managing keys.

<YouTube video="ai-api-keys" title="Video of API keys: a server key, a browser key and managing your keys" />

## The two kinds of key

| | Server key | Browser key |
| --- | --- | --- |
| **For** | A back-office system, such as a CRM, a test pipeline or a script. | A web page of yours. |
| **Secret?** | Yes. Keep it on the server and never put it in a page. | No. It is meant to be in the page. |
| **What it may do** | The areas you tick, with the permissions of the roles you choose. | Chat with the profiles you choose, and nothing else. |
| **Where it works** | Anywhere. | Only on the web sites you list. |

## Make a server key

This part of the video makes a key for a CRM that starts AI calls.

<YouTube video="ai-api-keys" title="Video of making a server key: name, areas, roles and the one-time key" start={81} end={166} />

1. Open **Artificial Intelligence** → **API keys** and click **Add API key**. (If the menu is missing, ask your administrator to turn on the **AI Chat WebAPI** feature.)
2. In the **General** card, type a **Name** that says what the key is for, such as `Contoso CRM`, and choose **Server key** under **Kind**.
3. In the **Access** card, tick the **Areas** the key may use, such as the one for starting, watching and controlling AI calls and texts. Each area has a code name and a one-line description. Tick only what the system needs.
4. Under **Roles**, choose the roles whose permissions the key acts with. A key can never do more than these roles allow, and it never gets the **Authenticated** role's permissions. Only roles whose every permission you hold are offered, and never the **Administrator** role or a role that can change security or run the site; make a role for the key with only what it needs.
5. In the **Availability** card, set **Expires** if the key should stop working on a date (leave it empty for no end date), and leave **Enabled** ticked.
6. Click **Save**.

The next page shows the key once. Copy it with the copy button now and keep it in the other system's secret store, then click **Done**. It cannot be shown again: the list shows only the start of the key and when it was last used. If you lose it, make a new key and delete the old one.

## Make a browser key

This part of the video makes a key for a chat on a web page.

<YouTube video="ai-api-keys" title="Video of making a browser key: web sites and profiles" start={166} end={212} />

1. Click **Add API key**, type a **Name**, and choose **Browser key** under **Kind**. The **Areas** and **Roles** disappear, and **Web sites** and **Profiles** appear.
2. Type the web sites that may use the key, such as `https://www.example.com`. A request from another site is refused.
3. Under **Profiles**, choose the AI profiles the page may chat with.
4. Click **Save**, then **Done**. A browser key is public, so you can open it again with **Edit** and see it.

Allow the same sites in the site's CORS policy (the **CORS** feature), so browsers may call the API. The technical manual describes the request the page sends: see [AI API](../../ai/conversations-api.md#api-keys).

## Manage your keys

This part of the video reads the list, disables a key, deletes one, and shows the permission and the tools.

<YouTube video="ai-api-keys" title="Video of managing API keys: the list, disabling, deleting, the permission and the tools" start={212} end={281} />

The list shows each key's name, the first characters of the key, and when it was last used (**Never used** until it is). The badges tell the rest: **Server key** or **Browser key**, how many areas a server key has (**Areas: 1**), the end date if it has one, and **Disabled**.

- **Disable a key:** click **Edit**, clear **Enabled** and click **Save**. The system using it is refused from then on, and you can switch it on again later.
- **Delete a key:** open the row's actions, choose **Delete** and confirm. Deleting cannot be undone.
- **Who can manage keys:** give the **Manage AI API keys** permission to the roles that may, under **Access control** → **Roles**. Search for `API keys`.
- **Let an AI profile manage keys:** on a profile's **Capabilities** tab, search the tools for `API key`. The **AI API keys** group has **List AI API keys**, **Save AI API key** and **Delete AI API keys** (they need **Orchard Core AI Agent**). The save tool can switch a key on or off and set or remove its end date, but it cannot make a key.

## Tips

- Make one key for each system, with a name that says which, so you can disable one without stopping the others.
- Give a server key the fewest areas and the smallest role that work, and set an end date when you can.
- Never put a server key in a web page: use a browser key there.
- Disable a key you are unsure about before you delete it.
