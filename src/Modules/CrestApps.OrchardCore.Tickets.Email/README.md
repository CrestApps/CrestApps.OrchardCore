# Tickets E-mail

Turns e-mail into tickets. An e-mail address of the e-mail messaging channel maps to a desk and a ticket type
(**Service Desk** → **E-mail Addresses**); mail sent to it opens a ticket for a new thread, joins its ticket by the signed
reference it quotes or its thread headers, writes a public reply for the requester, a participant or a person of the
account and an agent reply for an agent, each only when the sender's domain was authenticated, keeps any other mail that
names a ticket as an internal note with a warning, opens a follow-up for a ticket closed past its reopen window, adds
copied people of the ticket's account as participants, and
quarantines automatic mail and mail the ticket service refuses (with the reason). A reply to a merged ticket joins the
ticket it was merged into, a body longer than a ticket entry keeps is cut with a note, and a ticket busy at that moment
makes the channel's inbox try the e-mail again. The ticket's requester e-mails go out from the same mailbox, in the thread.

See [E-mail to tickets](../../CrestApps.Docs/docs/modules/tickets/email.md) in the Technical Manual and
[Turn E-mail into Tickets](../../CrestApps.Docs/docs/user-manual/service-desk/email-to-tickets.md) in the User Manual.
