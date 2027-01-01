# The reference company

Harbor & Pine Supply is a made-up company in Austin, Texas that sells workshop and office supplies, and delivers, assembles and repairs them. Its clock stands at Monday 7 December 2026, 09:00 in `America/Chicago`.

`tests/CrestApps.OrchardCore.ReferenceCompany` writes these tables into a site. `tests/CrestApps.OrchardCore.ReferenceCompany.Answers` works out the answers from the same tables without using any module, so a wrong number in a module can't hide behind the same mistake in the answers.

## Where the values come from

- Everything is invented for this repository. No name, address, price or record comes from a real person, company or data set.
- Names were put together from lists of common first and last names, and each was checked only against the others in the tables.
- Every email address ends in `example.com`, and every phone number is in the range 555-0100 to 555-0199 of its area code, which is kept for fiction.
- Amounts are chosen, not computed by the product. Where an answer needs arithmetic, the calculator does it from the tables.

## Files

- Each folder is a pack; `default` is the public one. A pack kept elsewhere is opened by its full path.
- A `.csv` file is one kind of record. The first column, `key`, names a row, and other tables refer to it by that key. The id of a record in a site is worked out from its kind and key (`ReferenceId`), so it is the same in every set-up.
- Dates and times are local to the company.
- `manifest.json` has the SHA-256 of every other file, with LF line endings. A test fails when a file changed and the manifest did not, and prints the new one. Saved results name the pack they were made with, so a changed table makes older results another measurement.

## Rows that are there on purpose

- Northside Dental and Northside Dental Group are two accounts, and two contacts are called Dana Reed.
- Marcus Webb left on 27 November 2026. Priya Nair started on 30 November 2026.
- Helen Ortiz is on leave.
