#!/usr/bin/env python3
"""Writes the documentation page of the payroll taxes that ship, from the recipes and the register of documents.

    python3 utilities/payroll-tax/build_coverage_page.py            writes the page
    python3 utilities/payroll-tax/build_coverage_page.py --check    fails when the page isn't what it would write
"""
import collections
import json
import pathlib
import re
import sys

import build_state_recipes  # noqa: F401  (adds its names to those of state_programs)
import state_programs

# Every place the site expects a payroll tax in, those with no recorded figure included.
NAMES = {**state_programs.STATE_NAMES, **state_programs.NAMES}

ROOT = pathlib.Path(__file__).resolve().parents[2]
RECIPES = ROOT / "src/Modules/CrestApps.OrchardCore.Taxation/Recipes"
PAGE = ROOT / "src/CrestApps.Docs/docs/user-manual/finance/payroll-tax-coverage.md"
EXPECTED = RECIPES / "payroll-tax-expected-us.recipe.json"
SOURCES = ROOT / "tests/fixtures/tax/sources.json"

HEADER = """---
sidebar_label: Payroll tax coverage
title: The payroll taxes that ship, by jurisdiction
description: "Which federal, state and local payroll taxes come with the site, for which years, and which you have to add yourself."
technical_manual:
  - modules/taxation
---

{/* Written by utilities/payroll-tax/build_coverage_page.py: change the recipes, then run it. */}

This page lists the payroll taxes whose rules come with this version. To add them to a site and see what is missing there, open **Commerce** → **Taxation** → **Payroll tax updates** and **Payroll tax coverage**.

The figures were read from each agency's own documents. Before you pay people with them, compare them with the agency's current publication, enter the rates the agency assigned your company, and have someone who knows your state's rules check the first pay run. A tax with no rule is never left out in silence: the pay run stops and names it.

The federal taxes (income tax, Social Security, Medicare and federal unemployment) come for 2026 and 2027, compared with the tables of Publication 15-T. Canada's taxes are in [Canadian payroll](./canada-payroll.md). Guam, the Northern Mariana Islands and the U.S. Virgin Islands take their own income tax by the federal tables, and Puerto Rico has its own: the federal income tax isn't taken from the pay for work done there. American Samoa isn't included.

- **Compared**: withholding was also worked out for the amounts the agency prints in its tables or examples, and matched.
- **Entered**: the figures were read from the document, and the agency prints nothing to compare them with.
- **Not included**: no official document could be read for the year. Add the rule yourself, or record who calculates the tax on the company page.
"""


def rules_of(year):
    found = collections.defaultdict(list)
    for path in sorted(RECIPES.glob(f"income-tax-*-{year}.recipe.json")):
        for step in json.loads(path.read_text(encoding="utf-8"))["steps"]:
            if step["name"] == "IncomeTaxRules":
                for rule in step["Rules"]:
                    found["-".join(rule["Jurisdiction"].split("-")[:2])].append(rule)
    return found


def evidence(rules):
    if not rules:
        return "Not included"
    return "Compared" if all(rule.get("Evidence") == "Compared" for rule in rules) else "Entered"


def names(rules):
    """The rules' names once each, a tax's two halves and a city's two rates as one."""
    seen = {}
    for rule in rules:
        name = re.sub(r"\s*\((employee|employer|resident|nonresident)[^)]*\)$", "", rule["Name"], flags=re.IGNORECASE)
        seen.setdefault(name, None)
    return ", ".join(seen)


def page():
    years = sorted({int(match.group(1)) for path in RECIPES.glob("income-tax-us-*.recipe.json") if (match := re.search(r"-(\d{4})\.recipe", path.name))})
    by_year = {year: rules_of(year) for year in years}
    taxed = {tax["Jurisdiction"][3:] for step in json.loads(EXPECTED.read_text(encoding="utf-8"))["steps"] for tax in step.get("Taxes", []) if tax["TaxCode"] == f"{tax['Jurisdiction']}-SIT"}
    lines = [HEADER, "## States", ""]
    lines.append("| Jurisdiction | " + " | ".join(f"Income tax {year}" for year in years) + " | " + " | ".join(f"Unemployment {year}" for year in years) + " | Other taxes |")
    lines.append("| --- |" + " --- |" * (2 * len(years) + 1))
    for code, name in sorted(NAMES.items(), key=lambda pair: pair[1]):
        if len(code) != 2:
            continue
        rules = {year: by_year[year].get(f"US-{code}", []) for year in years}
        cells = [name]
        for year in years:
            cells.append(evidence([rule for rule in rules[year] if rule["TaxCode"] == f"US-{code}-SIT"]) if code in taxed else "None owed")
        for year in years:
            cells.append(evidence([rule for rule in rules[year] if rule["TaxCode"] == f"US-{code}-SUI"]))
        state = f"US-{code}"
        cells.append(names([rule for year in years for rule in rules[year] if rule["Jurisdiction"] == state and rule["TaxCode"] not in (f"{state}-SIT", f"{state}-SUI")]) or "—")
        lines.append("| " + " | ".join(cells) + " |")
    lines += ["", "## Cities, counties and districts", "", "| State | Taxes |", "| --- | --- |"]
    for code, name in sorted(NAMES.items(), key=lambda pair: pair[1]):
        state = f"US-{code}"
        local = [rule for year in years for rule in by_year[year].get(state, []) if rule["Jurisdiction"] != state]
        if local:
            lines.append(f"| {name} | {names(local)} |")
    lines += [
        "",
        "Any other city, county or school district tax is a rule you add: see [Income tax rules](./income-tax.md#add-an-income-tax-rule).",
        "",
    ]
    return "\n".join(lines)


def main():
    text = page()
    if "--check" in sys.argv:
        if not PAGE.exists() or PAGE.read_text(encoding="utf-8") != text:
            print(f"{PAGE.relative_to(ROOT)} isn't what the recipes say. Run python3 utilities/payroll-tax/build_coverage_page.py.")
            return 1
        return 0
    PAGE.write_text(text, encoding="utf-8")
    print(PAGE.relative_to(ROOT))
    return 0


if __name__ == "__main__":
    sys.exit(main())
