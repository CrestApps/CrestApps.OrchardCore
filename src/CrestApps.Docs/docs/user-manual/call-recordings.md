---
sidebar_label: Call Recordings
sidebar_position: 32.5
title: Call Recordings - Search, Listen and Read the Transcript
description: Find a recorded call, play it back, jump to any line of an AI call's transcript, and erase a recording when you have to.
technical_manual:
  - contact-center/index
  - contact-center/agent-desktop
---

Every recorded call is listed on one page, whatever kind of call it was. You can search the calls, play one back and, when an AI voice agent talked on the call, read its transcript line by line.

| | |
| --- | --- |
| **Menu** | **Interaction Center** → **Call Recordings** |
| **Permissions** | *Listen to own call recordings* (your own calls only) or *Listen to anyone's call recordings* (every user's calls). The *Agent* role has the first, the *Supervisor* role the second. |

<AskYourAdmin />

## Where recordings are stored

Recordings, and the master copy of every voice media clip, are kept in an encrypted store in a folder of the site. The phone provider records the call on its side, and the platform downloads the finished recording into the store, so a recording stays with you when you change provider. A company can move the same encrypted files to Azure Blob Storage with the **Telephony - Azure Blob Storage** feature under **Tools** → **Features**: the feature needs a storage account supplied by a developer in the site's configuration, and until that is done the local store stays in use. Recordings are encrypted with the site's own key before they leave the site, so Azure only holds the scrambled files.

<YouTube video="telephony-recording-storage" title="Video of where call recordings are stored" start={14} end={112} />
<YouTube video="contact-center-call-recordings" title="Video overview of Call Recordings: search, playback, transcripts and erasing" />

## Who sees which calls

<YouTube video="contact-center-call-recordings" title="Video of who sees which calls" start={59} end={88} />

- With **Listen to own call recordings**, the page lists only the calls you were the agent on. You cannot search for, list or open anyone else's.
- With **Listen to anyone's call recordings**, the page lists every recorded call and you can search by agent too.

## Which calls are recorded

<YouTube video="contact-center-call-recordings" title="Video of which calls are recorded" start={88} end={130} />

Calls are recorded while the **Contact Center Call Recording** feature is enabled and **Record every call automatically** is checked in [Contact Center settings](contact-center-settings.md#recording-governance), which it is by default:

| Call | Recorded from |
| --- | --- |
| A queue call or a dialer call | When it connects to an agent. |
| An AI voice agent's call | When the call is answered. |
| A number dialed on the soft phone keypad | When the other side answers. |
| An extension call between colleagues | Not recorded. |

A call shows up on the page once its recording has been saved, which can take a minute after the call ends.

## Search the calls

<YouTube video="contact-center-call-recordings" title="Video of searching the calls" start={130} end={196} />

Use the bar at the top of the page:

- The search box, **Search by phone number**, matches all or part of the customer's number. Press Enter or click the magnifying glass.
- The date picker reads **Any date**. Open it to choose a range, such as *Today*, *Last 7 Days* or a *Custom Range*, then click **Filter**.
- **Direction**: inbound or outbound. The list updates as soon as you pick one.
- **Call type**: *Contact Center call*, *AI voice agent* or *Soft phone keypad*.
- **Agent**: whose calls to list, picked from the Contact Center agents. Only shown to users who may hear everyone's calls.

Click **Clear** to start again. Each row shows the customer's number, the direction, the call type, when the call started, the agent and the length.

- **Play** plays the recording right in the list. Click it again to close the player. One recording plays at a time.
- **View** opens the call page.

## View a call

<YouTube video="contact-center-call-recordings" title="Video of the call page: the player, the contact activities and the Share Link" start={196} end={242} />

The call page shows who was on the call and when, a player for the recording and, below it, the transcript.

You can link through to the contact's activities with **Contact activities** when the call belongs to a contact.

## Read the transcript

<YouTube video="contact-center-call-recordings" title="Video of the transcript of a call" start={242} end={279} />

Calls an AI voice agent talked on have a transcript. Calls between people are not transcribed.

Each line of the transcript shows:

- the **time** into the recording the line was said, such as `00:00:21`;
- a **copy** button, which copies the time, the speaker and the line;
- a round **play** button, which plays the recording from that line;
- a grey badge with the **silence** before the line, in seconds;
- who said it: **AI** for the voice agent, **CUSTOMER** for the person called;
- what was said.

Clicking the time also plays from that line. While the recording plays, the line being heard is highlighted. The badge next to **Transcript** adds up the silence on the call.

:::note[The times are close, not exact]
A transcript keeps one time for each line. The silence between lines is worked out from how long each line takes to say, so treat it as a close estimate. For an AI call that was handed to an agent, the AI's part happened before the agent's recording started: those lines show `--:--:--` and have no play button.
:::

## Share a recording

<YouTube video="contact-center-call-recordings" title="Video of sharing a recording with a link" start={222} end={242} />

On a call's page, **Share Link** makes a link that plays the recording without signing in, for 24 hours, and shows it in a message to copy. Use it to send a recording to someone outside the admin, such as a customer or an auditor. Making a link needs **Listen to anyone's call recordings**, and each one is kept on the audit trail. The link is signed with the site's keys and stops working when it expires or the recording is erased; anyone holding it can play the recording until then.

Programs make links through the [AI API](../ai/conversations-api.md): `POST /api/ai/v1/recordings/{id}/links`, with `minutes` up to 7 days, and `GET /api/ai/v1/recordings?activityId=` to find a call's recordings.

## Erase a recording

<YouTube video="contact-center-call-recordings" title="Video of erasing a recording" start={279} end={311} />

Only users with the *Delete call recordings* permission see **Erase recording** at the bottom of the call page. No role has it by default except *Administrator*; managing the contact center does not include it.

1. Type why the recording is being erased, for example because the customer asked for their data to be deleted.
2. Click **Erase**.

The recording is deleted for good and no longer listed. A recording under legal hold cannot be erased.
