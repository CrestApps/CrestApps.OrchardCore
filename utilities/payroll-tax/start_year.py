#!/usr/bin/env python3
"""Starts next year's recipe of a jurisdiction whose recipe is written by hand (the federal rules and Canada).

    python3 utilities/payroll-tax/start_year.py united-states 2028 [--output DIR]

Copies the latest recipe before that year: the same taxes and tables with new ids and dates, and every figure and source
left empty. An empty figure is refused when the recipe is imported, so a forgotten one can't pay anyone. A tax that changed
within the year keeps a rule for each part of it: when the new year has no such change, keep one of them. The states' recipes
are not started here: add the year's facts and run build_state_recipes.py.
"""
import argparse
import copy
import json
import pathlib
import re
import sys

from build_state_recipes import RECIPES, item_id

# What a rule says besides its figures. Anything else on it is one, and is left empty.
KEPT = {
    "TaxCode", "Name", "Jurisdiction", "CollectedBy", "ByPlaceOfWork", "ExceptJurisdictions", "Residency", "ExclusiveGroup",
    "GroupPriority", "ElectionsFrom", "Category", "IncomeKinds", "Payer", "Enabled", "Source", "Method", "PayerValue",
    "RateFromRegistration", "ShareOfTaxCode", "Annualize", "UsesElections", "DeductedTaxCodes", "CreditedTaxCodes", "SupplementalBasis",
    "ResidentCredit", "ResidentCreditMaximumShare", "Program", "EndsForGood", "MaximumSharedWith", "ThresholdIncomeOf", "ProratedByMonths",
}
EMPTIED = {"SourceId": None, "SourcePage": None, "Evidence": "None"}


def latest(place, year):
    found = [(int(match.group(1)), path) for path in RECIPES.glob(f"income-tax-{place}-*.recipe.json")
             if (match := re.fullmatch(rf"income-tax-{re.escape(place)}-(\d{{4}})\.recipe", path.stem)) and int(match.group(1)) < year]
    if not found:
        sys.exit(f"There is no earlier recipe income-tax-{place}-<year>.recipe.json.")
    return max(found)


def in_year(date, year):
    """The same day of the new year: a tax that changes within the year keeps a rule for each part of it."""
    day = date[4:]
    return f"{year}{day}" if not day.startswith("-02-29") else f"{year}-02-28{day[6:]}"


def start(recipe, place, before, year):
    recipe = copy.deepcopy(recipe)
    empty = []

    def renamed(text):
        return text.replace(str(before), str(year)) if isinstance(text, str) else text

    recipe.update(name=renamed(recipe["name"]), displayName=renamed(recipe["displayName"]), description="")
    empty.append("description")
    for step in recipe["steps"]:
        for table in step.get("TaxTables", []):
            table.update(ItemId=item_id(f"{place}/{year}/table/{table['Name']}"), Name=renamed(table["Name"]), EffectiveFromUtc=in_year(table["EffectiveFromUtc"], year), EffectiveToUtc=in_year(table["EffectiveToUtc"], year), Rows=[])
            empty.append(table["Name"])
    return recipe, empty


def main():
    parser = argparse.ArgumentParser(description="Starts next year's recipe with the figures left empty.")
    parser.add_argument("place")
    parser.add_argument("year", type=int)
    parser.add_argument("--output", type=pathlib.Path, default=RECIPES)
    options = parser.parse_args()
    path = options.output / f"income-tax-{options.place}-{options.year}.recipe.json"
    if path.exists():
        sys.exit(f"{path} is there already.")
    before, source = latest(options.place, options.year)
    recipe, empty = started(json.loads(source.read_text(encoding="utf-8-sig")), options.place, before, options.year)
    path.write_text(json.dumps(recipe, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"{path.name}, from {source.name}. Fill in:")
    print("\n".join(f"- {name}" for name in empty))


def started(recipe, place, before, year):
    """The recipe of the year and the names of what has to be filled in."""
    old_tables = {table["Name"]: table["ItemId"] for step in recipe["steps"] for table in step.get("TaxTables", [])}
    recipe, empty = start(recipe, place, before, year)
    new_tables = {old_tables[name]: item_id(f"{place}/{year}/table/{name}") for name in old_tables}
    for step in recipe["steps"]:
        for rule in step.get("Rules", []):
            tables = {key: new_tables.get(table, table) for key, table in (rule.get("Tables") or {}).items()}
            for field in list(rule):
                if field in KEPT or field == "Tables":
                    continue
                if field in EMPTIED:
                    rule[field] = EMPTIED[field]
                elif field == "Parameters":
                    empty.extend(f"{rule['TaxCode']}: {name}" for name in rule[field])
                    rule[field] = dict.fromkeys(rule[field])
                elif field not in ("ItemId", "EffectiveFrom", "EffectiveTo"):
                    empty.append(f"{rule['TaxCode']}: {field}")
                    rule[field] = None
            empty.append(f"{rule['TaxCode']}: SourceId, SourcePage and Evidence")
            rule.update(ItemId=item_id(f"{place}/{year}/rule/{rule['TaxCode']}/{rule['EffectiveFrom'][5:]}"), EffectiveFrom=in_year(rule["EffectiveFrom"], year), EffectiveTo=in_year(rule["EffectiveTo"], year), **({"Tables": tables} if tables else {}))
    return recipe, empty


if __name__ == "__main__":
    main()
