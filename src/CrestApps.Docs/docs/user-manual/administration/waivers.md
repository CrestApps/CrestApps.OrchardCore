---
sidebar_label: Waivers and Consent Forms
title: Waivers and consent forms
description: "Collect signed waivers and consent forms: publish versions of a document, ask people to sign again each season or every few months, let parents sign for their children, and see who signed what."
technical_manual:
  - modules/waivers
---

A waiver or consent form is a document people sign, such as a liability waiver, a media consent or a code of conduct. People sign it on the site, for themselves or, as a parent or guardian, for a child in their care. Other parts of the site, such as a registration or a check-in, can ask whether a person has signed what they need.

| You need | |
| --- | --- |
| **Feature** | Waivers and Consent Forms |
| **Permission** | **Manage waiver and consent documents** to add and change documents; **View signed waivers and consents** to see who signed; **Withdraw signed waivers and consents** to withdraw a signature; **Sign waivers and consents for yourself or someone in your care** to sign (every signed-in user has it) |
| **Menu** | **Content** → **Waivers** and **Content** → **Signed Waivers**; people sign from **My Waivers** in their user menu |

<AskYourAdmin />

## Add a document

1. Go to **Content** → **Waivers** and select **Add Waiver**.
2. Under **General**, enter a name and a short description, and keep **In use** checked.
3. Under **Signing**, choose how people may sign (type their full name, draw their signature, or both), whether a parent or guardian may sign for someone in their care, and how often it is signed again:
   - **Once**: a signature counts until a new version asks for a new one.
   - **Every few days** or **Every few months**: enter how long a signature counts, such as 12 months.
   - **Each season**: choose the day a season starts, such as September 1. A signature counts until the next season starts, at midnight in the site's time zone.
4. Under **Text**, enter the text people sign, in HTML.
5. Select **Save**. The text is published as version 1.

## Publish a new version

Change the text and select **Save**: the new text is published as the next version, and the versions before stay as they were signed. By default everyone who signed an earlier version is asked to sign again. For a small change, such as a typo, clear **Everyone signs the new version again**: signatures of earlier versions then still count. **What changed** keeps a note with the version. The **Versions** card lists every version.

A document someone signed can't be deleted. To stop using it, clear **In use**: it is no longer offered for signing and no one is asked to sign it.

## Sign a document

People sign from **My Waivers** in their user menu. It lists, for them and for each person in their care, the documents in use and whether each is **Signed** or needs a signature, with **Sign** or **Sign Again**.

1. Select **Sign**. The page shows the text.
2. When the document may be signed for someone else, choose who you are signing for: yourself, someone you signed for before, or **Someone else in my care**. For someone in your care, enter their full name and whether you are their parent, legal guardian or someone else who may sign for them.
3. Enter your full name, and either type it again to sign or draw your signature in the box.
4. Check **I have read the text above and I agree to it**, and select **Sign**.

To sign for a child for the first time, select **Sign for Someone in My Care** on **My Waivers**: the site walks you through each document the child needs.

## See who signed

**Content** → **Signed Waivers** lists every signature, newest first, with the person it is for, the document and version, who signed and how, when, and whether it still counts (**Counts**, **Older version** when a new version asks everyone to sign again, or **Expired** when its time has passed). Filter by waiver, search by name, or show withdrawn signatures too. **Signatures** on a document's row lists only its signatures.

Select **View** to see a signature: the text that was signed, the typed name or the drawn signature, and where the person stands with the document now.

## Withdraw a signature

When a person takes their consent back, open their signature, enter why it is withdrawn and select **Withdraw**. The record stays, marked as withdrawn, and the person is asked to sign again.
