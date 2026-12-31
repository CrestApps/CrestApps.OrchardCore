"""Builds the list of the places whose local taxes go by a code on the state's certificate.

Each line pairs the code of a county, a school district or a political subdivision with the names the state's own list
gives it, so a place found from an address can be turned into the code. The names come from the files under
tests/fixtures/tax, which were read from the agencies' documents. Maryland's code is the county's name, and Ohio's
municipal code is the FIPS code itself, so neither needs a line.

    python3 utilities/payroll-tax/build_local_tax_places.py            writes the list
    python3 utilities/payroll-tax/build_local_tax_places.py --check    fails when it is out of date
"""

import csv
import io
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FIXTURES = ROOT / "tests" / "fixtures" / "tax"
OUTPUT = ROOT / "src" / "Modules" / "CrestApps.OrchardCore.Payroll.LocalTaxes" / "Resources" / "local-tax-places.csv"


def rows(state, pattern):
    for path in sorted((FIXTURES / state).glob(pattern)):
        with open(path, newline="", encoding="utf-8") as file:
            yield from csv.DictReader(file)


def build():
    lines = set()

    for row in rows("US-IN", "20*/counties*.csv"):
        lines.add(("US-IN", row["code"].strip(), row["county"].strip(), "", ""))

    for row in rows("US-OH", "20*/school-districts.csv"):
        lines.add(("US-OH", row["number"].strip(), row["counties"].strip(), "", row["name"].strip()))

    for row in rows("US-PA", "20*/local-register*.csv"):
        lines.add(("US-PA", row["psd"].strip(), row["county"].strip(), row["municipality"].strip(), row["schoolDistrict"].strip()))

    output = io.StringIO()
    writer = csv.writer(output, delimiter="|", lineterminator="\n", quoting=csv.QUOTE_NONE)
    writer.writerow(("state", "code", "county", "municipality", "schoolDistrict"))
    writer.writerows(sorted(lines))

    return output.getvalue()


def main():
    text = build()

    if "--check" in sys.argv:
        if not OUTPUT.exists() or OUTPUT.read_text(encoding="utf-8") != text:
            sys.exit(f"{OUTPUT.relative_to(ROOT)} is out of date: run this script again.")

        print("The local tax places are up to date.")

        return

    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(text, encoding="utf-8")
    print(f"{text.count(chr(10)) - 1} places")


if __name__ == "__main__":
    main()
