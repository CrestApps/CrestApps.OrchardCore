---
sidebar_label: Certifications
title: Certifications
description: "Award certifications for completing courses and quizzes, track holders and renewals, design certificates and verify them publicly."
technical_manual:
  - modules/learning-certifications
  - modules/skills
---

A certification can be earned through learning: when a person completes the courses and passes the quizzes you choose, the site issues the certificate, with a number, a printed certificate and a public page that proves it. Before it expires, renewal opens and the holder renews it the same way.

Watch the short video of certification paths, then follow the steps below.

<YouTube video="learning-certification-paths" title="Narrated video of certification paths" />

| | |
| --- | --- |
| **Menu** | **Content** → **Certification types** (the certification editor); **Content** → **Certificates**; **People on this path**; **Learning** → **Education credits**; **Learning** → **External learning** |
| **Permission** | Manage skills and certifications to set up the path; View enrollments to see the people; Manage enrollments to start someone; Manage education credit types and award credits; Accept or reject external learning |
| **Feature** | Learning Certifications (turns on Skills: Issued Certificates) |

<AskYourAdmin />

## Set up a certification path

<YouTube video="learning-certification-paths" title="Video of turning a certification path on, its requirements and its expiry and renewal" start={89} end={246} />

1. Open the certification in **Content** → **Certification types**, or add one. Set **Valid for (months)** and the **Reminders (days before expiry)**.
2. In **Issued certificates**, choose whether the site numbers the certificates (and the prefix), and the **Certificate template** to print them with. **Preview a certificate** shows a sample.
3. In **Earned through learning**, turn on **People earn this certification by completing courses and passing assessments**. Tick **Issue certificates now** to issue the certificates of people who already meet the requirements, and **Meeting a requirement starts the path** to start people on the path by themselves; **People on this path** opens their list.
   If courses were moved here from another learning system with their past completions, those completions don't count toward the certificate, because the old system gave its own. Tick **Count courses completed in another learning system** to count them: people who completed the courses there then get a certificate from this site.
4. In **Requirements**, add the requirements of the first certificate: a course completed, or a quiz passed, each with an optional minimum grade. Choose whether all of them are needed or any one.
5. Add the renewal requirements, or leave them empty to renew with the same ones.
6. In **Expiry and renewal**, choose how expiry is counted (from the day the requirements are met, from the previous expiry to keep the anniversary, or a fixed day of the year), when renewal opens (days before expiry) and the grace period after expiry.
7. **Save**.

## Who is on the path

<YouTube video="learning-certification-paths" title="Video of the people on a certification path" start={246} end={312} />

**People on this path** (from the certification editor) lists each person with their state, cycle and certificate. Filter by state, open a certificate, or:

- **Start on the path**: type a user name to start someone by hand. If they already meet the requirements, the certificate is issued at once.
- **Check now**: checks a person again, such as after you fixed a requirement.

## Renewal

<YouTube video="learning-certificates-renewal-and-verification" title="Video of renewal and lapse" start={235} end={299} />

Renewal opens when the hourly **Learning certification upkeep** task next runs on or after its day, not at midnight. Then, the holder gets a notification, is enrolled again in the renewal courses (if you chose so) and sees **Renewal open** on **My certifications**. When they complete the renewal requirements, a new certificate is issued and linked to the old one; the old one stays in their history. If they do not renew, the certificate expires and the path shows **Lapsed**; within the grace period they can still renew, after it they start over.

## Revoke a certificate

<YouTube video="learning-certificates-renewal-and-verification" title="Video of revoking a certificate" start={299} end={356} />

If a quiz result a completed course rested on is voided or lowered, the enrollment is flagged for review. Its review card offers **Revoke the certificate**, followed by the certificate's name; the verification page shows it as **Revoked** at once. A certificate can also be withdrawn in **Content** → **Certificates**: its action is **Withdraw** and its row badge **Withdrawn**, while the verification page and the path say **Revoked**.

## For learners

<YouTube video="learning-certificates-renewal-and-verification" title="Video of My Certifications" start={76} end={130} />

- **My certifications**, in the **Your account** menu (with the storefront account pages; without them the page stands alone at `/learning/certifications`), titled **My certifications**, shows each certification, where they stand, the certificate and its verification page, and what renews it.
- The **verification page** proves a certificate to anyone with its code: the holder's name, the certification, the issuer, the dates and whether it is valid, expired or revoked. The code and a QR code are printed on the certificate. The page is called **Verification page**; **View the certificate** opens the PDF.

## Design the printed certificate

<YouTube video="learning-certificates-renewal-and-verification" title="Video of designing the printed certificate" start={161} end={235} />

Each issued certificate can be opened as a PDF. A certificate template decides how it looks. Without one, the site prints its default design.

1. Go to **Content** → **Content Items**, create a **Certificate Template** and give it a title.
2. Choose the **Paper** (US Letter or A4) and tick **Landscape** to lay the page on its side.
3. In **Font**, enter a font installed on the server, such as Noto Sans for letters beyond Latin. Leave it empty for the default font. The font is embedded in each certificate.
4. Pick the **Accent color** and the **Text color**, and tick **Frame the page with a border** for a double border in the accent color.
5. Add a **Background image** if you like: a JPEG or PNG in the shape of the page. It is stretched over the whole page, behind the text.
6. Tick **Print the QR code of the verification page** and set its **Position and size**. Scanning the code opens the certificate's verification page.
7. Fill in the text blocks. Each row is one block of text: what it says, where it starts (**Left** and **Top**), its **Width**, its **Size**, how it is aligned, how many **Lines** it may take, and whether it is **Bold** or uses the **Accent** color. A width of 0 spans the page. The text can show the holder's name, the certificate number, the dates, the verification code and the certification's name and issuer; the hint above the rows lists the words to use. Clear a block's text to remove it. Save to get three more empty rows.
8. **Publish**.

Positions are in points, 72 to the inch, from the top left of the page. US Letter on its side is 792 by 612 points, and A4 is 842 by 595.

To use the template, open the certification in **Content** → **Certification types** and choose it as the **Certificate template** under **Issued certificates**. **Preview a certificate** shows a sample with the saved settings.

## Verify a certificate

<YouTube video="learning-certificates-renewal-and-verification" title="Video of verifying a certificate" start={130} end={161} />

Anyone can check a certificate on the site's **Verify a certificate** page, with no account. They enter the **Verification code** printed on the certificate, often under a QR code, or scan the QR code to go straight to the result.

The page shows whether the certificate is **Valid**, **Expired**, **Revoked** or **Not valid yet**, with the holder, the certification, who issued it, its number, the date it was issued, the date it is valid until and, for a revoked one, the date it was revoked. It says when a certificate was renewed with a newer one. **View the certificate** opens the PDF. A code that matches nothing says so. The page shows nothing more about the holder, and search engines do not list it.

A certificate that came from the system you used before is found by the code it has always had. The page says who issued it. If two systems used the same code, the page shows both certificates.

## Education credits

<YouTube video="learning-education-credits-and-external-learning" title="Narrated video of education credits and external learning" />

Education credits, such as CPD hours or CEUs, count the learning people do. Open **Learning** → **Education credits** and click **Add credit type** to create a type, with its unit and whether people can record learning done elsewhere.

- To award credits for a course, edit the course and fill in **Education credits**: the type, the number of credits and, if they expire, for how many months they count. People earn them once when they complete the course. Learning paths can award credits the same way once the part is added to the Learning Path type.
- People see their credits on **My education credits**, where they can also record learning done elsewhere with a certificate or a transcript as evidence, a file of up to 10 MB. Reviewers accept or reject it under **Learning** → **External learning**, with a note the person sees; **Accept and post the credits** adds the credits. Reviewers cannot review their own learning, and an entry that was accepted cannot be rejected afterwards.
- A certification can be renewed by credits: in the **Requirements** card, add the requirement **Education credits earned**, choose the credit type and put the number of credits in **Minimum grade or credits**. Only credits earned in the current cycle count.
- When an enrollment is flagged for review, its review card can take the credits back (**Take back the N credits this enrollment earned**): the site posts a reversing entry, so totals and requirements stop counting them. The review stays open until you clear it.
- To load many records at once, use the **Record external learning** step in a data pipeline.
- In a workflow, the events **Education Credits Awarded** and **External Learning Submitted** start it, and the task **Award Education Credits** posts credits to a person once for each source. The deployment step **Education credit types** carries the types to another site.
- Two permissions control this area: **Manage education credit types and award credits** and **Accept or reject external learning**. No suggested Learning role holds them, so an administrator grants them under **Access control** → **Roles**.

## Reports, workflows and deployment

The **Certification compliance** report (**Reports**) shows per certification who is valid, who has renewal open, who expires within 30 days, who has lapsed and who is in progress. In a workflow, the events **Certification Renewal Opened** and **Certification Lapsed** start it, and the task **Start Certification Path** starts a person on a path. The deployment step **Learning certification paths** carries the paths to another site.
