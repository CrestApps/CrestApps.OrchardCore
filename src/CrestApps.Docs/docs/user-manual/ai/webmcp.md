---
sidebar_label: WebMCP
title: "WebMCP: AI Agents in the Browser"
description: Let AI assistants in the web browser use this site's AI tools and the page you have open, and let the site's own chat work with your page.
technical_manual:
  - ai/mcp/webmcp
---

Some web browsers come with an AI assistant, and some people add one as a browser extension. **WebMCP** lets such an assistant work with this site the way you do: it can use the AI tools your administrator picks, read the page you have open, open another page of the site, point at what you are looking for and fill in a form for you to review. It works as you, with your permissions, and only while you are signed in. A store can also let its shoppers' assistants search products and fill their cart without signing in. The site's own AI chat can use every tool the page you have open offers, so you can ask it to fill in the form in front of you, and to save it once you allow it.

| | |
| --- | --- |
| **Menu** | **Settings** → **Artificial Intelligence**, **Availability** and **Exposed tools** cards; **Artificial Intelligence** → **Profiles**, **Capabilities** tab, **WebMCP** card |
| **Permission** | Use WebMCP tools in the browser; Manage the WebMCP settings (to change the settings); the permission each tool needs |
| **Feature** | WebMCP (the site's chat can use page tools when AI Chat is also on) |

<AskYourAdmin />

This video shows the settings, the storefront tools, the content item part, the page tools, the site's own chat and the permissions.

<YouTube video="ai-webmcp" title="Video of WebMCP: letting browser AI assistants use your site's tools" />

:::note[Which browsers]
WebMCP is new, and only some browsers have it built in. The site adds it to the other browsers, so the tools and the site's own chat work in every browser. It needs a secure (HTTPS) address.
:::

## Choose what browser assistants can use

This part of the video turns on WebMCP and goes through the **Availability** card and the **Exposed tools** card.

<YouTube video="ai-webmcp" title="Video of choosing what browser assistants can use: the Availability and Exposed Tools cards" start={86} end={145} />

1. Open **Settings** → **Artificial intelligence** and find the **Availability** and **Exposed tools** cards.
2. In the **Availability** card, choose where tools are offered:
   - **Offer tools on admin pages** is on at first.
   - **Offer tools on front-end pages** is off at first. Turn it on to offer tools on the site's public pages too.
   - **Offer storefront tools to visitors** is off at first. See [Let shoppers' assistants use your store](#let-shoppers-assistants-use-your-store).
3. Leave **Add page tools** on to also offer the page tools described below, or turn it off.
4. In the **Exposed tools** card, pick the tools. Tick the tools and tool instances an assistant may use, or turn on **Expose all tools except destructive and security ones** to offer all of them except the ones that delete data or change security settings; the tool lists are hidden while it is on. At first, none is offered.
5. Click **Save**.

| Field | What it does |
| --- | --- |
| **Offer tools on admin pages** | Admin pages offer tools to users who have the **Use WebMCP tools in the browser** permission. |
| **Offer tools on front-end pages** | The site's public pages also offer tools to signed-in users who have the permission. |
| **Offer storefront tools to visitors** | The site's public pages offer visitors who are not signed in, and signed-in users without the permission, the ticked tools that are safe for anyone. Off at first. |
| **Add page tools** | The pages that offer tools also offer the page tools. On at first. |
| **Expose all tools except destructive and security ones** | Every tool and tool instance in the lists is offered, except the ones that delete data or change security settings, and the selection is ignored. Only a user with **Access any AI tool** can change it. |
| Tool and tool instance lists | The tools an assistant may use. The lists show only the tools you are allowed to use yourself. A tool that needs an approval is never offered and isn't listed, because nobody can approve a browser assistant's call. |

Even when a tool is offered, each person can only use the tools their role allows: a tool needs the same permission as the page it works for. An assistant can never do more than the person using it.

## Let shoppers' assistants use your store

This part of the video offers the storefront tools and turns on Rate Limits.

<YouTube video="ai-webmcp" title="Video of letting shoppers' assistants use your store: the storefront tools and Rate Limits" start={145} end={198} />

Most shoppers aren't signed in. With **Offer storefront tools to visitors**, a shopper's browser assistant can search your products, read a product, add items to the shopper's own cart, read that cart, and start a checkout. It never pays: the shopper pays in your checkout.

1. On the **Availability** card, tick **Offer storefront tools to visitors**.
2. On the **Exposed tools** card, tick the tools to offer, such as **Search store products** and **Add to store cart**. The store tools are listed under **Commerce** once the **Orchard Core AI Agent**, **Product Feeds**, **Product Listing** and **Agentic Commerce** features are on.
3. Click **Save**.

Visitors only get the ticked tools that are safe for anyone. Every other tool stays for signed-in people with the permission. Visitors don't get the page tools, and admin pages never offer storefront tools.

Ask your administrator to turn on the **Rate limits** feature, so no visitor can call the tools too often.

## Offer tools on one content item's page

This part of the video adds the part to the Product type and ticks a tool on one product.

<YouTube video="ai-webmcp" title="Video of offering tools on one content item's page with the WebMCP tools part" start={198} end={246} />

Some tools only make sense on one page, for example a product page that offers a tool to check its stock. With the **WebMCP tools** part, each content item picks the tools its own page offers.

1. Open **Design** → **Content Definition** → **Content Types**, edit the content type, click **Add Parts**, tick **WebMCP tools** and save. (Your administrator may have done this already.)
2. Create or edit a content item of that type. In the **WebMCP tools** section, tick the tools its page should offer. The list shows only the tools you are allowed to use; tools someone else ticked that you may not use stay ticked.
3. Publish the content item.

On the item's page, signed-in people who have the **Use WebMCP tools in the browser** permission and may view the item get those tools, in addition to the tools every page offers. Each person can still only use the tools their role allows.

## Page tools

This part of the video goes through the first six page tools. The tools that highlight and save came later.

<YouTube video="ai-webmcp" title="Video of the page tools: page info, content, links, opening a page and filling in a form" start={246} end={285} />

With **Add page tools** on, every page that offers tools also offers these:

| Tool | What it does |
| --- | --- |
| Get page info | Tells the assistant the page's title, address, description and main headings. |
| Read page content | Reads what the page shows in its main area: its text, what its form fields hold, and its tables as headers and rows. |
| List page links | Lists the links in the page's menus and in what the page shows, such as the one that edits a record. Only links that stay on this site are listed. |
| Open page | Opens another page of this site. It cannot leave the site. |
| List form fields | Lists the fields of the page's forms, what they hold and what each one expects. Passwords, hidden fields and file uploads are never listed. |
| Set form field | Puts a value into one field and outlines it in red. It does not save the form: you check the change first. |
| Change a field that applies at once | Changes a setting that the page may save as soon as it changes. The site's chat asks you first. |
| Save form | Presses a button of the form, such as **Save** or **Publish**. The site's chat asks you first. |
| Highlight form field, Highlight page element | Outlines a field, button, link, card or row in red and scrolls to it, so you see what the assistant means. Nothing is changed or clicked. |
| Clear highlights | Removes the red outlines. |

## Let the site's chat use the page you have open

This part of the video lets a profile's chat use the page tools, and asks the admin chat widget to change a product's title.

<YouTube video="ai-webmcp" title="Video of letting the site's chat use the page you have open" start={285} end={340} />

When **AI chat** is on, you can let an AI profile's chat use the tools of the page you have open, for example to ask the admin chat widget to fill in the form you are editing. The chat sees every tool the page offers: the page tools above, a content item's own tools, and tools other scripts on the page add.

1. Open **Artificial intelligence** → **Profiles** and edit a chat profile.
2. On the **Capabilities** tab, in the **WebMCP** card, tick **Allow page tools**.
3. Tools the page marks as having consequences, such as saving the form or placing an order, ask you to allow or deny each call before they run. To let the chat run them without asking, tick **Allow consequential page tools**.
4. Click **Save**.

| Field | What it does |
| --- | --- |
| **Allow page tools** | The chat can use the tools of the page the message is sent from. |
| **Allow consequential page tools** | The chat runs the tools the page marks as consequential, such as saving the form, without asking you first. Needs **Allow page tools**. |

Then you can ask the chat, for example:

- "What is the Chat deployment field?" The chat explains the field and outlines it in red. Click **Clear highlight** to remove the outline.
- "Why does this assistant not find our products?" The chat can open one record after another to look for the cause. It opens one page at a time, and after five pages it asks whether to continue. Click **Keep going** to let it.
- "Change the title to Summer sale and publish it." The chat fills in the title. Then a card shows **What changes**, with the old and the new value. Click **Allow** to save, or **Deny** to leave the page unsaved.

The chat uses the tools of the page you send the message from. It only works for signed-in users with the **Use WebMCP tools in the browser** permission.

## Who can use it

This part of the video shows the two WebMCP permissions on a role, and the permission of each tool.

<YouTube video="ai-webmcp" title="Video of who can use WebMCP: the two WebMCP permissions and each tool's own permission" start={340} end={376} />

Open **Access control** → **Roles**, edit a role and search for `WebMCP`. **Use WebMCP tools in the browser** lets the role's users use tools through WebMCP, and **Manage the WebMCP settings** lets them change the settings cards. Both are marked security critical. The role also needs the permission of each tool its users should use, such as **Manage orders** to list orders. A tool instance follows its **Who may use it** card; left on its default, it needs its own permission, **Access AI tool -** *tool name*.

## Tips

This part of the video gives the tips below.

<YouTube video="ai-webmcp" title="Video of tips for offering WebMCP tools safely" start={376} end={405} />

- Offer only the tools you would let the person run themselves, and prefer tools that only read.
- If an assistant says a tool is not available, check that the tool is ticked under **Exposed tools** and that the person's role allows that tool.
- Only allow page tools on profiles used on pages whose scripts you trust: the chat can use any tool the page offers.
- If the chat cannot reach the page, keep the page open until the answer arrives. A page tool that does not answer within a minute fails.
