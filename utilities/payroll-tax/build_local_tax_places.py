"""Builds the recipe of how each state's local tax codes are found from an address, with the states' own lists of places.

Each place pairs the code of a county, a school district or a political subdivision with the names the state's own list
gives it, so a place found from an address can be turned into the code. The names come from the files under
tests/fixtures/tax, which were read from the agencies' documents. Maryland's code is the county's name, and Ohio's
municipal code is the FIPS code itself, so neither needs a place.

    python3 utilities/payroll-tax/build_local_tax_places.py            writes the recipe
    python3 utilities/payroll-tax/build_local_tax_places.py --check    fails when it is out of date
"""

import csv
import json
import sys
from pathlib import Path

from build_state_recipes import item_id

ROOT = Path(__file__).resolve().parents[2]
FIXTURES = ROOT / "tests" / "fixtures" / "tax"
OUTPUT = ROOT / "src" / "Modules" / "CrestApps.OrchardCore.Payroll.LocalTaxes" / "Recipes" / "payroll-local-tax-codes-us.recipe.json"


def rows(state, pattern):
    for path in sorted((FIXTURES / state).glob(pattern)):
        with open(path, newline="", encoding="utf-8") as file:
            yield from csv.DictReader(file)


# What each state's certificate asks for. The counties are named by their FIPS codes.
RULES = {
    "US-IN": {"Home": "CountyList", "Nonresident": "CountyList", "HomeOfJanuary1": True, "Source": "us-in-dn1-2027"},
    "US-KY": {"CityOfCounty": {"21067": "US-KY-LEXINGTON", "21111": "US-KY-LOUISVILLE"}},
    # Maryland has one rate for someone who only works there.
    "US-MD": {"Home": "CountyName", "NonresidentCode": "NONRESIDENT", "Source": "us-md-guide-2026"},
    "US-NY": {"CityOfCounty": {"36005": "US-NY-NYC", "36047": "US-NY-NYC", "36061": "US-NY-NYC", "36081": "US-NY-NYC", "36085": "US-NY-NYC"}},
    # Most school districts have no tax. 00000 is work outside any municipality.
    "US-OH": {"Home": "SchoolDistrictList", "Work": "MunicipalityFips", "NoMunicipalityCode": "00000", "UnlistedHomeHasNoTax": True, "Source": "us-oh-school-districts-2027"},
    # 880000 is a home in another state. Philadelphia has a tax of its own in place of the ones that go by a code.
    "US-PA": {"Home": "SubdivisionList", "Work": "SubdivisionList", "NonresidentCode": "880000", "CountiesWithoutCodes": ["42101"], "Source": "us-pa-register-2027-01"},
}


def places():
    """Gets each state's places, sorted: code|county|municipality|school district."""
    lines = {state: set() for state in RULES}

    for row in rows("US-IN", "20*/counties*.csv"):
        lines["US-IN"].add((row["code"].strip(), row["county"].strip(), "", ""))

    for row in rows("US-OH", "20*/school-districts.csv"):
        lines["US-OH"].add((row["number"].strip(), row["counties"].strip(), "", row["name"].strip()))

    for row in rows("US-PA", "20*/local-register*.csv"):
        lines["US-PA"].add((row["psd"].strip(), row["county"].strip(), row["municipality"].strip(), row["schoolDistrict"].strip()))

    if any("|" in part for state in lines.values() for line in state for part in line):
        raise SystemExit("A name has a |, which parts the columns of a place.")

    return {state: ["|".join(line) for line in sorted(found)] for state, found in lines.items()}


def build():
    """Gets the recipe's text."""
    found = places()
    rules = [{"ItemId": item_id(f"local-tax-codes|{state}"), "Jurisdiction": state, **rule, **({"Places": found[state]} if found[state] else {})} for state, rule in RULES.items()]
    recipe = {
        "name": "PayrollUnitedStatesLocalTaxCodes",
        "displayName": "United States payroll: the local tax codes of each state",
        "description": "How an address gives the codes of the local taxes of Indiana, Maryland, Ohio and Pennsylvania, with the states' own lists of places, and the cities of Kentucky and New York that tax a whole county. They are added when Local Tax Suggestions is turned on; run the recipe to put them back.",
        "author": "CrestApps",
        "website": "https://crestapps.com",
        "version": "1.0.0",
        "issetuprecipe": False,
        "categories": ["payroll"],
        "tags": ["united states", "payroll", "local taxes"],
        "steps": [
            {"name": "Feature", "enable": ["CrestApps.OrchardCore.Payroll.LocalTaxes"]},
            {"name": "PayrollLocalTaxCodeRules", "Rules": rules},
        ],
    }

    return json.dumps(recipe, ensure_ascii=False, indent=2) + "\n"


def main():
    text = build()

    if "--check" in sys.argv:
        if not OUTPUT.exists() or OUTPUT.read_text(encoding="utf-8") != text:
            sys.exit(f"{OUTPUT.relative_to(ROOT)} is out of date: run this script again.")

        print("The local tax codes are up to date.")

        return

    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(text, encoding="utf-8")
    print(f"{sum(len(lines) for lines in places().values())} places")


if __name__ == "__main__":
    main()
