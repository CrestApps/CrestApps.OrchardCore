---
sidebar_label: Chat Widgets
title: Chat Widgets for the Admin and Your Website
description: Turn on the floating AI chat widget on admin pages, add an AI chat box to your public website, and learn what staff and visitors see.
technical_manual:
  - ai/chat
---

A chat widget is a small chat window that floats in the corner of the page. The **admin chat widget** gives your staff an assistant on every admin page, so they can ask a question without leaving what they are doing. The **website chat widget** puts an assistant on your public site, for example to answer visitors' questions about your products or opening hours.

<YouTube video="ai-chat-widgets" title="Video overview of the chat widgets" />

| | |
| --- | --- |
| **Menu** | **Settings** → **Artificial Intelligence**, **Admin widget** section (admin widget); **Design** → **Widgets (website widget)** |
| **Permission** | Manage AI profiles (admin widget settings); Manage layers (website widget); Query any AI profile, or Query AI profile - *profile name*, to chat |
| **Feature** | AI Chat Admin Widget, which also turns on AI Chat and Orchard Core AI Agent (admin widget); AI Chat, with the Orchard Core Widgets and Layers features (website widget) |

<AskYourAdmin />

Both widgets chat with an [AI profile](profiles.md) of type **Chat**. Create the profile first; everything you set on it (instructions, chat mode, file uploads, read-aloud, ratings) applies inside the widget too.

## Turn on the admin chat widget

<YouTube video="ai-chat-widgets" title="Video of turning on and setting up the admin widget" start={63} end={122} />

1. Ask your administrator to turn on the **AI Chat Admin Widget** feature. It depends on **AI Chat** and **Orchard Core AI Agent**, which are turned on with it.
2. Open **Settings** → **Artificial intelligence** and scroll to the **Admin widget** section.
3. Fill in the fields below and click **Save**.

| Field | What it does |
| --- | --- |
| **Chat profile** | The chat profile the widget talks to. Choose **No profile (disabled)** to hide the widget completely. |
| **Display style** | **Floating window** (the default) opens a small window above the page, next to the round button. **Side panel (offcanvas)** opens a full-height panel on the right edge of the screen (the left edge in right-to-left languages), which leaves more room for the conversation. **Display style** is a site setting, so it applies to everyone who uses the widget; the panel's width and whether it is open are kept in each person's browser. |
| **Max history sessions** | How many past chats the widget's history list shows, from 1 to 50. Default 10. |
| **Messages loaded at a time** | How many messages the widget loads when you open it, and about how many older ones each time you scroll up, from 1 to 100. Default 10. A lower number opens faster on a slow connection. |
| **Primary color** | The color of the widget's header and button. Default `#41b670`. |
| **Tell the AI which page the user is on** | Sends the page's title and address, the text you selected, the content item you are editing and the site with each message, so you can ask "summarize this item" or "what can I do here?". On by default. |

**Display style**, **Max history sessions**, **Messages loaded at a time**, **Primary color** and **Tell the AI which page the user is on** appear once you pick a profile.

<YouTube video="ai-admin-assistant-side-panel" title="Video of choosing the side panel for the admin assistant" start={79} end={120} />

<YouTube video="ai-chat-approvals-and-page-context" title="Video of the page context setting and of asking about the item you are editing" start={215} end={260} />

The widget shows on every admin page for each signed-in user who is allowed to use that profile.

:::tip
An admin assistant becomes much more useful when it can act on the site, for example list content or check a setting. Give its profile tools on the **Capabilities** tab. See [Tools and agents](tools-and-agents.md).
:::

## Use the admin chat widget

<YouTube video="ai-chat-widgets" title="Video of using the floating admin assistant" start={122} end={167} />

- Click the round robot button (**Open AI assistant**) in the bottom-right corner to open the chat. Click the **x** to close it.
- Type your question and press **Enter**. The widget has the same message box as the chat page, including attachments, voice, read-aloud, copy and ratings when the profile allows them. See [Chat with an AI assistant](chat.md).
- In the header, click **New chat** to start over, or **Chat history** to list your recent chats and reopen one.
- Drag the header to move the window, and drag its edge to resize it. **Restore size** puts it back to its normal size. You can drag the round button too.
- As a side panel, the widget fills the height of the screen and the round button hides while it is open. Drag the panel's inner edge to make it wider, or focus that edge and use the arrow keys. **Restore size** puts it back to its normal width. On a screen at least 768 pixels wide the page makes room for the panel, so the page and its **Save** and **Publish** buttons stay usable while you chat. Below that the page does not make room: on a phone the panel takes the whole screen, and on a small tablet (576 to 768 pixels wide) it covers the page at its own width.

<YouTube video="ai-admin-assistant-side-panel" title="Video of sizing the side panel and working beside the page" start={120} end={223} />

The widget remembers its position, its size, whether it was open and your current chat in your browser, so it looks the same on the next page. A side panel remembers its width separately, so switching between the two styles keeps each one's layout.

### Watch and approve what the assistant does

<YouTube video="ai-chat-approvals-and-page-context" title="Video of the tool cards and of allowing or denying an action" start={79} end={169} />

- Each step the assistant takes, such as reading a content item or opening a page, shows as a small card in its answer. Expand a card to see what it sent and what came back.
- Before the assistant deletes something, sends something outside the site, or changes access, sign-in or settings, the card asks **Allow this action?** Click **Allow** to let it go ahead, or **Deny** to stop it. Nothing happens until you answer. Where nobody can answer, such as in a workflow or a voice call, a tool that asks does not run.
- The cards and the question appear the same way on the chat page, in the website widget and on the profile test page, not only in this widget.
- When the profile can use the page (**Allow page tools**), the assistant can read what the page shows, outline the field or button it means, fill in form fields for you to review, and open other admin pages. When it opens a page, it carries on there by itself. Ask it to save the form, and a card first shows what changes; nothing is saved until you click **Allow**. See [what you can ask](webmcp.md#let-the-sites-chat-use-the-page-you-have-open).

## Add a chat box to your website

<YouTube video="ai-chat-widgets" title="Video of adding the website chat widget with an always-on layer, and the Anonymous permission" start={167} end={237} />

The website widget is a normal Orchard Core widget called **Artificial Intelligence Chat**, so you place it like any other widget.

1. Create a chat profile for the public, for example *Website assistant*. The **Website assistant** starting point in the **New AI profile** picker is made for this. See [Create a profile](profiles.md#create-a-profile).
2. Open **Design** → **Widgets**. If it says "Please define the available zones before adding Widgets", your administrator first lists the zones of the theme, such as **Footer**, under **Settings** → **Zones**.
3. Make sure there is a layer that is active on the pages where the chat should appear. To show it on every page, use a layer whose rule is a **Boolean** condition set to true. Many sites already have one, often named *Always*.
4. In the zone where the widget should live, for example **Footer**, click **Add Widget** and choose **Artificial Intelligence Chat**.
5. Fill in the fields below, pick the layer, and publish the widget.
6. Open a page of your website and click the chat button to try it.

| Field | What it does |
| --- | --- |
| **Title** | A name for the widget in the widget list. Tick **Render title** only when the title should show with the widget. |
| **The layer** | The layer that controls where the widget shows. |
| **Profile** | The chat profile the widget talks to. Required. |
| **Total history chat to show** | How many past chats a signed-in visitor can reopen from the widget. Set it to 0, or leave it blank, to hide the history. |

The widget picks up your theme's main color.

:::note[Visitors need permission]
Visitors who are not signed in use the **Anonymous** role. The widget only shows to people whose role may use the profile, so give the **Anonymous** role the **Query AI profile - *profile name*** permission for the public profile under **Access Control** → **Roles**. Grant only that one profile, not **Query any AI profile**.
:::

## What visitors see

<YouTube video="ai-chat-widgets" title="Video of the website chat widget as a visitor sees it" start={237} end={265} />

- A round chat button in the bottom-right corner (**Open AI chat**). Clicking it opens a chat window titled **AI chat**.
- The welcome message of the profile, then a message box. Visitors type a question and get an answer as it is written.
- The same extras as the admin chat, when the profile allows them: attaching files, voice, read-aloud, copy, ratings and numbered sources.
- **New chat** to start over. Signed-in visitors also get **Chat history** to reopen past chats, when **Total history chat to show** is above 0.

A chat is saved only once the visitor sends a first message, never just because someone opened a page.

## Protect a public assistant

<YouTube video="ai-chat-widgets" title="Video of how a public assistant is protected" start={265} end={304} />

A public assistant is open to anyone, so the site protects it:

- Each visitor can only send a limited number of messages and start a limited number of chats in a short time. A visitor who goes over the limit sees "You've reached the limit for starting new chats. Please wait a few minutes and try again."
- Messages that try to trick the assistant into ignoring its instructions are blocked.
- A visitor is recognized across visits by a cookie, for the analytics and the limits above.

<YouTube video="ai-prompt-security" title="Video overview of AI prompt security" />

The video shows each protection, a blocked injection attempt, the limits and the visitor cookie.

Your administrator can tune these protections under **Settings** → **Artificial intelligence** in the **Prompt security** and **Visitor identity** sections, and per profile in the **Prompt security** card on the **Content** tab of the profile editor. The settings are explained in the [Technical Manual](../../ai/chat.md#security-and-visitor-identity-settings).

:::tip
Keep a public assistant focused. Give it clear instructions about what it may talk about, and turn on **Restrict answers to retrieved data only** when it should answer only from your own content (see [Knowledge](knowledge.md)).
:::
