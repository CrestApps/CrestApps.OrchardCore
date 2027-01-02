---
sidebar_label: Waivers and Consent Forms
title: Waivers and consent forms
description: "Collect signed waivers: publish versions, ask people to sign again, let parents sign for children and see who signed what."
technical_manual:
  - modules/waivers
---

A waiver or consent form is a document people sign, such as a liability waiver, a media consent or a code of conduct. People sign it on the site, for themselves or, as a parent or guardian, for a child in their care. A site can also be built to ask whether a person has signed what they need, for example before a registration or a check-in; nothing does this out of the box. The [technical page](../../modules/waivers.md) describes the service for that.

| You need | |
| --- | --- |
| **Feature** | Waivers and Consent Forms |
| **Permission** | **Manage waiver and consent documents** to add and change documents; **View signed waivers and consents** to see who signed; **Withdraw signed waivers and consents** to withdraw a signature; **Sign waivers and consents for yourself or someone in your care** to sign (every signed-in user has it) |
| **Menu** | **Content** → **Waivers** and **Content** → **Signed waivers**; people sign from **My waivers** in their user menu |

<AskYourAdmin />

The video shows a waiver being written, signed by a parent and a child, changed, and checked.

<YouTube video="waivers" title="Video overview of waivers and consent forms: adding one, signing it, a new version, who signed, and withdrawing" />

## Add a document

1. Go to **Content** → **Waivers** and select **Add waiver**.
2. Under **General**, enter a name and a short description. **In use** is checked by default; keep it checked. Check **Ask for it only where it is needed** for a text that not everybody signs, such as the terms of a purchase: **My waivers** then doesn't ask for it.
3. Under **Signing**, choose the ways to sign (**Type their full name**, **Draw their signature**, **Tick a box to agree**, or several), whether **A parent or guardian may sign for someone in their care**, and how often it is signed again under **Signed again**:
   - **Once, until a new version asks for a new signature**: a signature counts until a later version asks for a new one.
   - **Every few days** or **Every few months**: enter how long a signature counts in **Days or months**, such as 12 months.
   - **Each season**: choose **Season starts in** and **Season starts on day**, such as September 1. A signature counts until the next season starts, at midnight in the site's time zone.

   The three fields for a length of time or a season are always shown; only the ones that match **Signed again** count.
4. Under **Text**, enter the text people sign, in HTML.
5. Select **Save**. The text is published as version 1.

This part of the video shows the steps:

<YouTube video="waivers" title="Video of adding a waiver: its name, the ways to sign, guardians, how often it is signed again, and its text" start={98} end={159} />

## Publish a new version

Change the text and select **Save**: the new text is published as the next version, and the versions before stay as they were signed. By default everyone who signed an earlier version is asked to sign again. For a small change, such as a typo, clear **Everyone signs the new version again**: signatures of earlier versions then still count. **What changed** keeps a note with the version. The **Versions** card lists every version.

<YouTube video="waivers" title="Video of publishing another version of a waiver and asking everyone to sign it again" start={263} end={316} />

A document someone signed can't be deleted. To stop using it, clear **In use**: it is no longer offered for signing and no one is asked to sign it.

## Sign a document

People sign from **My waivers** in their user menu. It lists, for them and for each person in their care, the documents in use and whether each is **Signed** or needs a signature, with **Sign** or **Sign again**.

1. Select **Sign**. The page shows the text.
2. When the document may be signed for someone else, choose under **Who are you signing for?** between **Myself**, a person you signed for before, or **Someone else in my care**. For someone in your care, enter their full name and what you are to them under **You are their**: **Parent**, **Legal guardian** or **Someone else who may sign for them**.
3. Enter your full name. When the document allows several ways to sign, **How do you want to sign?** offers them: **Type my name** (type your full name again), **Draw my signature** (draw it in the box with the mouse, a finger or a pen) and **Tick a box** (the box of the next step is enough).
4. Check **I have read the text above and I agree to it**, and select **Sign**.

To sign for a child for the first time, select **Sign for someone in my care** on **My waivers**: the site walks you through each document the child needs.

The video signs a waiver for oneself, then for a child:

<YouTube video="waivers" title="Video of signing a waiver for yourself and for a child in your care" start={159} end={263} />

## Send a waiver as a link

With the **Waiver Signing Links** feature on, a person can sign without an account:

1. In **Content** → **Waivers**, open the actions of the waiver and select **Request a signature**.
2. Choose who the signature is for, who signs, and what the signer is to them. Enter the signer's e-mail address to have the link sent to them.
3. Select **Send the link**. Without an e-mail address, copy the link shown and send it to that person only.

When they sign, the signature shows in **Signed waivers** like any other. To see whether a link was answered, send a new one or take it back, go to **Content** → [**Signature requests**](signatures.md). A link signs the version it was sent with, even when you publish a newer one meanwhile. A waiver can't be deleted while someone has a link to it.

## See who signed

**Content** → **Signed waivers** lists every signature, newest first, with the person it is for, the document and version, who signed and how, when, and whether it still counts (**Counts**, **Older version** when a new version asks everyone to sign again, or **Expired** when its time has passed). Filter by waiver (**All waivers** or one of them), search by name, or under **Show** choose **Withdrawn too** instead of **Standing signatures**. **Signatures** on a document's row lists only its signatures.

Select **View** to see a signature: the text that was signed, the typed name or the drawn signature, and where the person stands with the document now: **Signed**, **Must sign again** or **Withdrawn**.

<YouTube video="waivers" title="Video of the list of signed waivers, its badges and filters, and a signature" start={316} end={376} />

## Withdraw a signature

When a person takes their consent back, open their signature, enter why under **Why it is withdrawn** and select **Withdraw**. The record stays, marked as withdrawn, and the person is asked to sign again. The field and the button show only to people with **Withdraw signed waivers and consents**.

<YouTube video="waivers" title="Video of withdrawing a signature, and of retiring a waiver that has been signed" start={376} end={421} />
