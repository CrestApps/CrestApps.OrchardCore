---
sidebar_label: Request Form on a Page
title: Put a Request Form on a Page
description: "Add a Ticket Form widget to any page so visitors, signed in or not, can send a request, with a challenge and limits to keep robots out."
technical_manual:
  - modules/tickets/portal-and-web-form
---

A **Ticket Form** widget lets anyone send a request from a page of your site, such as a contact page, even without an account.

The video adds the form to a page, sends a request as a visitor, opens it on the desk, and then shows how to keep robots out.

<YouTube video="service-desk-web-form-and-contact-center-routing" title="Video of the Ticket Web Form" />

| | |
| --- | --- |
| **Menu** | **Design** → **Widgets (layers)**, or a page's flow |
| **Permission** | Manage widgets, or edit the page |
| **Feature** | Ticket Web Form |

<AskYourAdmin />

## Add the form

1. Turn on **Ticket Web Form** under **Tools** → **Features**.
2. Add a **Ticket Form** widget where visitors should find it (a layer, or a page's flow).
3. Choose the **Ticket type** and the **Desk** its tickets go to, and, if you like, what visitors read under **After sending**.
4. Publish.

The widget warns you until a challenge is set up, as shown in the chapter below.

<YouTube video="service-desk-web-form-and-contact-center-routing" title="Video of adding the form to a page" start={70} end={109} />

## What visitors do

Visitors give their request, choose a category when the ticket type has them, answer the questions customers fill (the same ones as in the portal, appearing as they answer), give a **Title** unless the type has its own title, and give their name and e-mail when they aren't signed in. The form labels the request **How can we help?**, and the guest's fields **Your name** and **Your e-mail**. A signed-in visitor is the requester. A category's desk can take over from the widget's desk.

After sending, the page says the request was received, with its number, or what went wrong.

<YouTube video="service-desk-web-form-and-contact-center-routing" title="Video of what a visitor does" start={109} end={149} />

The request then waits on the desk like any other. A guest's ticket shows the requester's name, comes through the **WebForm** channel and has no assignee until someone takes it.

<YouTube video="service-desk-web-form-and-contact-center-routing" title="Video of the ticket on the desk" start={149} end={171} />

## Keep robots out

<YouTube video="service-desk-web-form-and-contact-center-routing" title="Video of keeping robots out" start={171} end={205} />

- Turn on **ReCaptcha** and set its keys under **Settings** → **Security** → **reCaptcha** so guests have to pass a challenge. The widget warns you until you do.
- Turn on **Rate limits** too, to cap how many requests one visitor can send.

A guest's e-mail address isn't confirmed, so the e-mails they get only give the request's number, never what they wrote, and their request is never filed under an account by their e-mail's domain. Your agents' replies still reach them.
