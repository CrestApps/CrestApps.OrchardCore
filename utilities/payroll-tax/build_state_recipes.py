#!/usr/bin/env python3
"""Builds the payroll tax recipes of the states from the recorded facts.

    python3 utilities/payroll-tax/build_state_recipes.py [US-VA ...] [--check]

The facts are in tests/fixtures/tax/<jurisdiction>/facts.json (income tax) and programs.json (unemployment insurance,
disability, paid leave and the other wage taxes, mapped by state_programs.py): each figure with the official document it was read from
and its page. This script only maps them to the names of the state formula (UnitedStatesStateFormulaKeys); it holds no
figure of its own. After a new edition is recorded, run it, look at the difference, and run the table cell tests.
--check writes nothing and fails when a recipe on disk differs.
"""
import csv
import datetime
import hashlib
import json
import pathlib
import re
import sys

import state_locals
import state_programs

ROOT = pathlib.Path(__file__).resolve().parents[2]
FACTS = ROOT / "tests/fixtures/tax"
RECIPES = ROOT / "src/Modules/CrestApps.OrchardCore.Taxation/Recipes"
ALPHABET = "0123456789abcdefghjkmnpqrstvwxyz"
YEARS = (2026, 2027)

NAMES = {
    "AL": "Alabama", "AR": "Arkansas", "AZ": "Arizona", "CA": "California", "CO": "Colorado", "CT": "Connecticut", "DC": "District of Columbia", "DE": "Delaware",
    "GA": "Georgia", "GU": "Guam", "HI": "Hawaii", "IA": "Iowa", "ID": "Idaho", "IL": "Illinois", "IN": "Indiana", "KS": "Kansas", "KY": "Kentucky",
    "LA": "Louisiana", "MA": "Massachusetts", "MD": "Maryland", "ME": "Maine", "MI": "Michigan", "MN": "Minnesota", "MO": "Missouri", "MP": "Northern Mariana Islands", "MS": "Mississippi", "MT": "Montana",
    "NC": "North Carolina", "ND": "North Dakota", "NE": "Nebraska", "NJ": "New Jersey", "NM": "New Mexico",
    "NY": "New York", "OH": "Ohio", "OK": "Oklahoma", "OR": "Oregon", "PA": "Pennsylvania", "PR": "Puerto Rico",
    "RI": "Rhode Island", "SC": "South Carolina", "UT": "Utah", "VA": "Virginia", "VI": "U.S. Virgin Islands", "VT": "Vermont", "WI": "Wisconsin", "WV": "West Virginia",
}

# The territories whose income tax is the federal one, collected by an agency of their own on the work done there.
MIRRORS = ("GU", "MP", "VI")


def item_id(key):
    """An id that is the same every time the same rule or table is built."""
    number = int.from_bytes(hashlib.sha256(key.encode()).digest(), "big")
    text = "4"
    for _ in range(25):
        number, digit = divmod(number, 32)
        text += ALPHABET[digit]
    return text


def value(figure):
    """A figure is a number or an object, or that inside {"value": ..., "page": ...}."""
    return figure["value"] if isinstance(figure, dict) and "value" in figure else figure


def plain(figure):
    """The same figures with every {"value": ...} inside them replaced by its value."""
    if isinstance(figure, dict):
        if "value" in figure and "maximum" not in figure:
            return plain(figure["value"])
        return {key: plain(item) for key, item in figure.items()}
    return [plain(item) for item in figure] if isinstance(figure, list) else figure


def number(amount):
    """A plain JSON number without the noise of binary fractions."""
    amount = round(float(amount), 6)
    return int(amount) if amount == int(amount) else amount


def percent(rate):
    return number(float(rate) * 100)


def brackets(rows, base=None):
    """Progressive rows, or rows with their printed base amount when `base` gives one."""
    result = []
    for index, row in enumerate(rows):
        maximum = rows[index + 1]["over"] if index + 1 < len(rows) else None
        if maximum is not None and maximum == row["over"]:
            continue
        result.append({
            "Minimum": number(row["over"]),
            "Maximum": None if maximum is None else number(maximum),
            "Rate": number(row["rate"]),
            "FixedAmount": 0,
            "BaseAmount": number(base(row)) if base else 0,
        })
    return result


# The pay periods the agencies print amounts for. The daily ones are left out: each agency counts other days in a year.
PERIODS = {"weekly": 52, "biweekly": 26, "semimonthly": 24, "monthly": 12, "quarterly": 4, "semiannual": 2}


def per_period(r, name, amounts):
    """The amounts the agency rounded for each pay period itself, used before the year's divided by the periods."""
    for period, count in PERIODS.items():
        if period in amounts:
            r.put(f"{name}/{count}", amounts[period])


def tables_per_period(r, name, tables, base):
    """The agency's own schedule for each pay period."""
    for period, count in PERIODS.items():
        if tables.get(period):
            r.table(f"{name}/{count}", brackets(tables[period], base))


def steps(rows, just_over=False):
    """Amounts by wages: (from, amount). `just_over` starts a step a cent later, for limits printed as "more than"."""
    starts = [number(start + 0.01) if just_over and start > 0 else number(start) for start, _ in rows]
    return [{
        "Minimum": start,
        "Maximum": starts[index + 1] if index + 1 < len(starts) else None,
        "Rate": 0,
        "FixedAmount": 0,
        "BaseAmount": number(rows[index][1]),
    } for index, start in enumerate(starts)]


def compared(jurisdiction):
    """Whether the agency's printed tables or examples are on file, so the tests compare the rule with them."""
    return any((FACTS / jurisdiction).glob("*/cells.csv")) or any((FACTS / jurisdiction).glob("*/examples.json"))


def pages(version):
    """Where in the document the figures of a version are: the pages its facts name, or the name of the part of a web page."""
    found, parts = set(), []

    def add(value):
        if isinstance(value, dict):
            for inner in value.values():
                add(inner)
        elif isinstance(value, list):
            for inner in value:
                add(inner)
        elif re.match(r"\d+( ?[-–] ?\d+)?\b", str(value)):
            first, last = re.match(r"(\d+)(?: ?[-–] ?(\d+))?", str(value)).groups()
            found.update(range(int(first), int(last or first) + 1))
        elif re.match(r"(PDF|printed|p\.) ?\d+", str(value)):
            found.add(int(re.search(r"\d+", str(value)).group()))
        elif value and str(value) not in parts:
            parts.append(str(value))

    def read(value):
        if isinstance(value, dict):
            for key, inner in value.items():
                add(inner) if key in ("page", "_page", "pages") else read(inner)
        elif isinstance(value, list):
            for inner in value:
                read(inner)

    read({"figures": version["figures"], "brackets": version.get("brackets")})
    if not found and not parts:
        for step in version.get("steps", []):
            found.update(int(page) for page in re.findall(r"pp?\. ?(\d+)", str(step)))
    if not found:
        return ", ".join(parts)
    runs = []
    for page in sorted(found):
        if runs and page == runs[-1][1] + 1:
            runs[-1][1] = page
        else:
            runs.append([page, page])
    return ", ".join(str(first) if first == last else f"{first}-{last}" for first, last in runs)


def minus(field):
    """Printed as rate x amount less a figure: the base amount is what that gives at the start of the row."""
    return lambda row: row["over"] * row["rate"] - row[field]


class Rule:
    def __init__(self, version, figures):
        self.version, self.figures = version, plain(figures)
        self.parameters, self.tables, self.fields = {}, {}, {}

    def set(self, **amounts):
        for name, amount in amounts.items():
            self.parameters[name.replace("__", ".")] = number(amount)
        return self

    def put(self, name, amount):
        self.parameters[name] = number(amount)
        return self

    def table(self, name, rows):
        self.tables[name] = rows
        return self

    def field(self, **fields):
        self.fields.update(fields)
        return self


def alabama(r, f, b):
    r.table("Brackets", brackets(b["0"])).table("Brackets.M", brackets(b["M"]))
    for status, d in value(f["standardDeduction"]).items():
        # One step for each amount, or part of it, over the limit.
        rows, start, amount = [(0, d["maximum"])], d["reducedOver"] + 1, d["maximum"]
        while start < d["minimumFrom"]:
            amount -= d["by"]
            rows.append((start, max(amount, d["minimum"])))
            start += d["forEach"]
        rows.append((d["minimumFrom"], d["minimum"]))
        r.table("StandardDeduction" + ("" if status == "0" else "." + status), steps(rows))
    for status, amount in value(f["personalExemption"]).items():
        if amount:
            r.put("PersonalExemption." + status, amount)
    r.table("Allowance:Dependents", steps([(row["grossIncomeOver"], row["amount"]) for row in value(f["dependent"])], just_over=True))
    r.field(DeductedTaxCodes=["US-FIT"], SupplementalRate=percent(r.version["supplementalRate"]) if r.version.get("supplementalRate") else 5)


def arizona(r, f, b):
    r.set(DefaultChosenRate=percent(value(f["defaultRate"])))


def arkansas(r, f, b):
    r.table("Brackets", brackets(b["regular"], minus("minusAdjustment")))
    r.set(StandardDeduction=value(f["standardDeduction"]), MidpointRange=100, MidpointBelow=value(f["midrangeBelow"]), RoundTaxTo=1)
    r.put("AllowanceCredit:Exemptions", value(f["creditPerExemption"]))
    r.field(SupplementalRate=percent(b["regular"][-1]["rate"]))


def california(r, f, b):
    names = {"single": "Single", "married0or1": "Married", "married2orMore": "Married.2+", "headOfHousehold": "HeadOfHousehold"}
    for ours, theirs in (("NoTaxThreshold", "lowIncomeExemption"), ("StandardDeduction", "standardDeduction")):
        for status, amount in value(f[theirs])["annual"].items():
            r.put(f"{ours}.{names[status]}", amount)
    for status in ("Single", "Married", "HeadOfHousehold"):
        r.table("Brackets." + status, brackets(b["annual/" + status], lambda row: row["plus"]))
    r.set(AllowanceCredit=value(f["exemptionAllowanceCredit"])["1"]["annual"])
    r.put("Allowance:EstimatedDeductions", value(f["estimatedDeduction"])["1"]["annual"])
    rates = r.version["supplementalRates"]
    r.field(SupplementalRate=percent(rates["other"]["value"]), SupplementalRates={"Bonus": percent(rates["bonusesAndStockOptions"]["value"])})


def colorado(r, f, b):
    d = value(f["defaultAllowance"])
    r.set(StandardDeduction=d["single"], StandardDeduction__MarriedFilingJointly=d["marriedFilingJointly"], StandardDeduction__HeadOfHousehold=d["headOfHousehold"], DeductionReplacesStandard=1, ReadsFederalForm=1, FederalExemption=1)
    if "rate" in f:
        r.set(Rate=percent(value(f["rate"])))
    else:
        base = value(f["lowerBracketWithholding"])
        r.table("Brackets", brackets(b["all"], lambda row: base[str(row["over"])]))


def connecticut(r, f, b):
    exemptions = value(f["exemption"])
    for code in ("A", "B", "C", "D", "F"):
        r.table("Brackets." + code, brackets(b[code], lambda row: row["plus"]))
        rows = exemptions.get(code)
        if rows:
            r.put("NoTaxThreshold." + code, rows[0]["amount"])
            r.table("StandardDeduction." + code, steps([(row["from"], row["amount"]) for row in rows], just_over=True))
        for name, figure in (("AddedTax", "phaseOutAddBack"), ("Recapture", "recapture"), ("CreditShare", "personalCredit")):
            rows = value(f[figure]).get(code)
            if rows:
                pairs = [(row["from"], row["amount"]) for row in rows]
                r.table(f"{name}.{code}", steps(pairs if pairs[0][0] == 0 else [(0, pairs[0][1])] + pairs[1:]))
    r.put("NoCertificateRate", percent(b["A"][-1]["rate"]))


def delaware(r, f, b):
    base = value(f["baseTax"])
    r.table("Brackets", brackets(b["all"], lambda row: base[str(row["over"])]))
    d = value(f["standardDeduction"])
    r.set(StandardDeduction=d["single"], StandardDeduction__Married=d["married-filing-jointly"], AllowanceCredit=value(f["creditPerExemption"]))
    r.field(SupplementalBasis="Year")


def district_of_columbia(r, f, b):
    allowance = value(f["allowance"])
    r.set(Allowance=allowance["annual"])
    per_period(r, "Allowance", allowance)
    r.table("Brackets", brackets(b["annual"]))


def georgia(r, f, b):
    d = value(f["standardDeduction"])
    r.set(Rate=percent(value(f["rate"])), StandardDeduction=d["A"]["annual"], StandardDeduction__C=d["C"]["annual"], Allowance=value(f["dependentAllowance"])["annual"])
    r.field(SupplementalRate=percent(value(f["rate"])))


def hawaii(r, f, b):
    r.table("Brackets.Single", brackets(b["single"], lambda row: row["plus"])).table("Brackets.Married", brackets(b["married"], lambda row: row["plus"]))
    r.set(StandardDeduction=value(f["extraLumpSum"])["annual"], Allowance=value(f["allowance"])["annual"])


def idaho(r, f, b):
    t = value(f["threshold"])
    r.set(Rate=percent(value(f["rate"])), StandardDeduction=t["single"]["annual"], StandardDeduction__Married=t["married"]["annual"], RoundTo=1)
    r.field(SupplementalRate=percent(value(f["rate"])))


def illinois(r, f, b):
    r.set(Rate=percent(value(f["rate"])), Allowance=value(f["basicAllowance"])).put("Allowance:AdditionalAllowances", value(f["additionalAllowance"]))
    r.field(SupplementalRate=percent(value(f["rate"])))


def indiana_allowances(r, f):
    for name, figure in (("Exemptions", "personalExemption"), ("AdditionalDependents", "additionalDependentExemption"), ("FirstTimeDependents", "firstTimeAdditionalDependentExemption"), ("AdoptedChildren", "adoptedChildExemption")):
        r.put("Allowance:" + name, value(f[figure]))


def indiana(r, f, b):
    indiana_allowances(r, f)
    r.set(Rate=percent(value(f["stateRate"])))
    r.field(SupplementalRate=percent(value(f["stateRate"])))


def iowa(r, f, b):
    d = value(f["deduction"])
    r.set(Rate=percent(value(f["rate"])), StandardDeduction=d["other"]["annual"], StandardDeduction__HeadOfHousehold=d["head-of-household"]["annual"], StandardDeduction__Married=d["married"]["annual"], AllowanceCredit=value(f["allowancePerCountOn2023OrEarlierForm"]))
    r.field(SupplementalRate=percent(value(f["rate"])))


def kansas(r, f, b):
    r.table("Brackets.Single", brackets(b["single"])).table("Brackets.Married", brackets(b["married"]))
    e = {status: value(amount) for status, amount in value(f["personalExemption"]).items()}
    r.set(FirstAllowance=e["single"], FirstAllowances=1, FirstAllowances__Married=e["joint"] / e["single"], Allowance=value(f["additionalAllowance"]), RoundTo=1)
    columns = value(f["allowancePerPeriod"])
    per_period(r, "FirstAllowance", {period: row[2] for period, row in columns.items()})
    per_period(r, "Allowance", {period: row[3] for period, row in columns.items()})
    r.field(SupplementalRate=5)


def kentucky(r, f, b):
    r.set(Rate=percent(value(f["rate"])), StandardDeduction=value(f["standardDeduction"]))
    r.field(SupplementalRate=percent(value(f["rate"])))


def louisiana(r, f, b):
    d = value(f["standardDeduction"])
    r.set(Rate=percent(b["all"][0]["rate"]), StandardDeduction__SingleOrSeparate=d["1"], StandardDeduction__MarriedOrHeadOfHousehold=d["2"])


def massachusetts(r, f, b):
    r.table("Brackets", brackets(b["all"]))
    r.set(ExemptionsAreAllowances=1, DeductedTaxesLimit=value(f["deductedTaxesLimit"]), FirstAllowance=value(f["firstExemption"]), Allowance=value(f["furtherExemption"]))
    # Only for someone who claims an exemption, whatever else the certificate says.
    for name, figure in (("NoTaxBelow.Single.1+", "noWithholdingBelow"), ("NoTaxBelow.HeadOfHousehold.1+", "noWithholdingBelow"), ("Credit.HeadOfHousehold", "headOfHouseholdValue"), ("AllowanceCredit:SpecialExemptions", "blindnessValue")):
        r.put(name, value(f[figure])["annual"])
        per_period(r, name, value(f[figure]))
    r.field(DeductedTaxCodes=["US-SS-EE", "US-MED-EE", "US-MED-ADD"], SupplementalBasis="YearToDate")


def maryland(r, f, b):
    # The tables add the local rate to every bracket: the state's part is what is left, one table for each rate.
    for status, ours in (("single", "Single"), ("joint", "Married")):
        rows = [{"over": row["over"], "rate": round(row["rate"] - 0.0225, 6)} for row in b["2.25/" + status]]
        r.table("Brackets." + ours, brackets(rows))
    # A resident who works in Delaware or another state without an agreement: one rate, already less that state's tax.
    r.put("LocalRate.NonreciprocalState", 0).table("Brackets.NonreciprocalState", brackets(b["DE/single"][:1]))
    for period, count in (("weekly", 52), ("biweekly", 26), ("semimonthly", 24), ("monthly", 12), ("annual", 1)):
        r.put(f"StandardDeduction/{count}", value(f["standardDeduction"])[period])
        r.put(f"Allowance:Exemptions/{count}", value(f["exemption"])[period])
        r.put(f"NoTaxBelow/{count}", value(f["doNotWithholdBelow"])[period])
    r.set(StandardDeduction=value(f["standardDeduction"])["annual"], NoTaxBelow=value(f["doNotWithholdBelow"])["annual"], RoundDown=1, LocalRate=percent(value(f["nonresidentLocalRate"])))
    r.put("Allowance:Exemptions", value(f["exemption"])["annual"])
    r.put("LocalRate.NONRESIDENT", percent(value(f["nonresidentLocalRate"])))
    year = r.version["effectiveFrom"][:4]
    with open(FACTS / "US-MD" / year / "counties.csv", newline="") as file:
        for row in csv.DictReader(file):
            r.put("LocalRate." + row["county"].strip(), percent(row["rate"]))


def maine(r, f, b):
    # The standard deduction is lowered evenly between two limits of the year's wages, not of the taxable income.
    for status, ours in (("single", "Single"), ("married", "Married")):
        d = value(f["standardDeduction"])[status]
        start, end, most = number(d["phaseOutOver"]), number(d["zeroFrom"]), number(d["maximum"])
        r.table("Brackets." + ours, brackets(b[status], lambda row: row["base"]))
        r.table("StandardDeduction." + ours, [
            {"Minimum": 0, "Maximum": start, "Rate": 0, "FixedAmount": 0, "BaseAmount": most},
            {"Minimum": start, "Maximum": end, "Rate": -round(most / (end - start), 12), "FixedAmount": 0, "BaseAmount": most},
            {"Minimum": end, "Maximum": None, "Rate": 0, "FixedAmount": 0, "BaseAmount": 0},
        ])
    r.set(Allowance=value(f["allowance"]), RoundTo=1)
    r.field(SupplementalRate=percent(value(f["supplementalRate"])))


def michigan(r, f, b):
    r.set(Rate=percent(value(f["rate"]))).put("Allowance:Exemptions", value(f["exemption"]))
    r.field(SupplementalRate=percent(value(f["rate"])))


def minnesota(r, f, b):
    for status, ours in (("single", "Single"), ("married", "Married")):
        r.table("Brackets." + ours, brackets(b[status], lambda row: row["base"]))
    r.set(Allowance=value(f["allowance"]), RoundTo=1)
    r.field(SupplementalRate=percent(value(f["supplementalRate"])))


def mississippi(r, f, b):
    d = value(f["standardDeduction"])
    r.table("Brackets", brackets(b["A"]))
    r.set(StandardDeduction=d["A"], StandardDeduction__HeadOfHousehold=d["B"], StandardDeduction__MarriedSpouseNotEmployed=d["C"], StandardDeduction__MarriedSpouseEmployed=d["D"], RoundTaxTo=1, RoundTo=1)


def missouri(r, f, b):
    total, rows = 0, []
    for row in b["all"]:
        rows.append({**row, "base": total})
        total += row.get("wholeBracketTax") or 0
    r.table("Brackets", brackets(rows, lambda row: row["base"]))
    d = value(f["standardDeduction"])
    r.set(StandardDeduction=d["single"], StandardDeduction__Married=d["marriedSpouseDoesNotWork"], StandardDeduction__HeadOfHousehold=d["headOfHousehold"], RoundTo=1)
    r.field(SupplementalRate=percent(value(f["supplementalRate"])))


def montana(r, f, b):
    for status, ours in (("single", "Single"), ("married-filing-jointly", "Married"), ("head-of-household", "HeadOfHousehold")):
        r.table("Brackets." + ours, brackets(b[status], lambda row: row["base"]))
        tables_per_period(r, "Brackets." + ours, {period: tables[status] for period, tables in value(f["periodTables"]).items() if status in tables}, lambda row: row["base"])
    r.set(RoundTo=1)
    r.field(SupplementalRate=5)


def nebraska(r, f, b):
    r.table("Brackets.Single", brackets(b["annual/single"], lambda row: row["base"])).table("Brackets.Married", brackets(b["annual/married"], lambda row: row["base"]))
    m = value(f["minimumReferenceAllowances"])
    r.set(Allowance=value(f["allowance"])["annual"], MinimumCheckRate=percent(value(f["minimumRate"])), MinimumShare=percent(value(f["minimumShareOfReference"])), MinimumAllowances=m["single"], MinimumAllowances__Married=m["married"])
    r.field(SupplementalRate=percent(value(f["supplementalRate"])))
    per_period(r, "Allowance", value(f["allowance"]))
    for status, ours in (("single", "Single"), ("married", "Married")):
        tables_per_period(r, "Brackets." + ours, {period: b.get(f"{period}/{status}") for period in PERIODS}, lambda row: row["base"])


def new_jersey(r, f, b):
    for letter in "ABCDE":
        r.table("Brackets." + letter, brackets(b["annual/" + letter]))
    r.table("Brackets", brackets(b["annual/A"]))
    for status in ("Married", "HeadOfHousehold", "SurvivingSpouse"):
        r.table("Brackets." + status, brackets(b["annual/B"]))
    r.set(Allowance=value(f["allowance"])["annual"])
    per_period(r, "Allowance", value(f["allowance"]))
    r.field(SupplementalBasis="Alone")


def new_mexico(r, f, b):
    for status, ours in (("single", "Single"), ("married", "MarriedFilingJointly"), ("head-of-household", "HeadOfHousehold")):
        r.table("Brackets." + ours, brackets(b[status], lambda row: row.get("base") or 0))
    r.set(ReadsFederalForm=1)
    r.field(SupplementalRate=5.9)


def new_york(r, f, b):
    for status in ("Single", "Married"):
        rows = brackets(b["annual/" + status], lambda row: row["plus"])
        top = value(f["topRates"]).get(status) if "topRates" in f else None
        if top:
            # A flat rate on everything from the first of these limits on, not only on what is over it.
            rows = [row for row in rows if row["Minimum"] < top[0]["over"]]
            rows[-1]["Maximum"] = number(top[0]["over"])
            rows += brackets(top, lambda row: row["over"] * row["rate"])
        r.table("Brackets." + status, rows)
        r.put("StandardDeduction." + status, value(f["deduction"])["annual/" + status])
    r.set(Allowance=value(f["exemptionValue"])["annual"])
    r.field(SupplementalRate=percent(r.version["supplementalRates"]["all"]["value"]))


def north_carolina(r, f, b):
    d = value(f["standardDeduction"])
    r.set(Rate=percent(value(f["withholdingRate"])), StandardDeduction=d["single"], StandardDeduction__HeadOfHousehold=d["headOfHousehold"], Allowance=value(f["allowance"]), RoundTo=1)
    r.field(SupplementalRate=percent(value(f["withholdingRate"])))


def north_dakota(r, f, b):
    for status, ours in (("single", "Single"), ("married-filing-jointly", "MarriedFilingJointly"), ("head-of-household", "HeadOfHousehold")):
        r.table("Brackets." + ours, brackets(b[status]))
    r.set(ReadsFederalForm=1, RoundTo=1)
    r.field(SupplementalRate=1.5)


def north_dakota_older(r, f, b):
    r.table("Brackets.Single.2019", brackets(b["single"])).table("Brackets.MarriedFilingJointly.2019", brackets(b["married"]))
    r.put("Allowance.Single.2019", value(f["oneAllowance"])["annually"]).put("Allowance.MarriedFilingJointly.2019", value(f["oneAllowance"])["annually"])


def ohio(r, f, b):
    base = value(f["annualBase"])
    r.table("Brackets", brackets(b["all"], lambda row: base[str(row["over"])]))
    r.set(Allowance=value(f["annualExemption"]))


def oklahoma(r, f, b):
    r.table("Brackets.Single", brackets(b["annual/single"], lambda row: row["base"])).table("Brackets.Married", brackets(b["annual/married"], lambda row: row["base"]))
    r.set(Allowance=value(f["personalExemptionPerAllowance"]), RoundTo=1)
    per_period(r, "Allowance", value(f["allowancePerPeriod"]))
    r.field(SupplementalRate=percent(b["annual/single"][-1]["rate"]))


def oregon(r, f, b):
    r.table("Brackets.Single", brackets(b["single"])).table("Brackets.Married", brackets(b["married"]))
    d, credit, limit = value(f["standardDeduction"]), value(f["allowanceCredit"]), value(f["noAllowancesOver"])
    r.set(StandardDeduction__Single=d["single"], StandardDeduction__Married=d["married"]).put("StandardDeduction.Single.3+", d["singleThreeOrMoreAllowances"])
    r.table("Brackets.Single.3+", brackets(b["married"]))
    r.table("AddedTax", steps([(0, value(f["baseAmountUpTo50000"])), (50000, 0)]))
    for status, ours in (("single", "Single"), ("married", "Married")):
        r.table("AllowanceCredit." + ours, steps([(0, credit), (limit[status], 0)], just_over=True))
        r.table("DeductedTaxesLimit." + ours, steps([(row["wagesFrom"], row["limit"]) for row in value(f["federalTaxLimit"])[status]]))
    r.put("NoCertificateRate", percent(r.version["supplementalRate"]))
    r.field(DeductedTaxCodes=["US-FIT"], SupplementalRate=percent(r.version["supplementalRate"]))


def pennsylvania(r, f, b):
    r.set(Rate=percent(value(f["rate"])))
    r.field(SupplementalRate=percent(value(f["rate"])))


def puerto_rico(r, f, b):
    names = {"individualComplete": "PersonalExemption.IndividualComplete", "marriedJointComplete": "PersonalExemption.MarriedComplete", "marriedHalfOrOptionalComputation": "PersonalExemption.MarriedHalf", "veteran": "Allowance:Veteran", "dependent": "Allowance:Dependents", "dependentHalf": "Allowance:JointCustodyDependents", "allowance": "Allowance"}
    for period, count in (("weekly", 52), ("biweekly", 26), ("semimonthly", 24), ("monthly", 12), ("quarterly", 4), ("annual", 1)):
        for name, ours in names.items():
            r.put(ours + ("" if count == 1 else f"/{count}"), value(f["exemption"])[period][name])
        r.table("Brackets" + ("" if count == 1 else f"/{count}"), brackets(b[period], minus("minus")))


def rhode_island(r, f, b):
    # Over a limit an exemption is worth nothing. The year's exemption and limit, with each period's own rate table, give
    # every printed amount to the cent; the exemptions the guide rounds for each period don't.
    r.table("Allowance", steps([(0, value(f["exemption"])["annual"]), (value(f["noExemptionOver"])["annual"], 0)], just_over=True))
    for period, count in (*PERIODS.items(), ("daily", 260), ("annual", 1)):
        r.table("Brackets" + ("" if count == 1 else f"/{count}"), brackets(b[period], lambda row: row["base"]))
    r.field(SupplementalRate=percent(value(f["supplementalRate"])))


def south_carolina(r, f, b):
    p = value(f["percentDeduction"])
    p = p if isinstance(p, dict) else f["percentDeduction"]
    r.table("Brackets", brackets(b["all"]))
    r.set(Allowance=value(f["personalAllowance"]), PercentDeduction=percent(p["value"]), PercentDeductionMaximum=p["maximum"], PercentDeductionFromAllowances=1)


def utah(r, f, b):
    # A credit that wages over a limit take back. The year's schedule over the pay periods gives the printed tables; the
    # schedules of the pay periods, whose amounts are rounded to whole dollars, are a dollar off in one of eight. Anyone
    # who isn't married filing jointly on the federal form is in the Single column.
    base, over, rate = value(f["baseAllowance"])["annual"], value(f["phaseOutOver"])["annual"], number(value(f["phaseOutRate"]))
    for status, ours in (("single", ""), ("married", ".MarriedFilingJointly")):
        credit, start = base[status], over[status]
        end = round(start + credit / rate, 2)
        r.table("Credit" + ours, [
            {"Minimum": 0, "Maximum": start, "Rate": 0, "FixedAmount": 0, "BaseAmount": credit},
            {"Minimum": start, "Maximum": end, "Rate": -rate, "FixedAmount": 0, "BaseAmount": credit},
            {"Minimum": end, "Maximum": None, "Rate": 0, "FixedAmount": 0, "BaseAmount": 0},
        ])
    r.set(Rate=percent(value(f["rate"])), ReadsFederalForm=1, FederalExemption=1, RoundTo=1)


def vermont(r, f, b):
    # The year's schedule over the pay periods gives the charts the guide prints; the schedules of the pay periods, whose
    # limits are rounded to whole dollars, are up to a dollar off in one of eighty.
    r.table("Brackets.Single", brackets(b["annual/single"], lambda row: row["base"])).table("Brackets.Married", brackets(b["annual/married"], lambda row: row["base"]))
    r.set(Allowance=value(f["allowance"])["annual"])
    r.field(SupplementalRate=percent(value(f["supplementalShareOfFederal"]) * value(f["federalSupplementalRate"])))


def virginia(r, f, b):
    r.table("Brackets", brackets(b["all"]))
    r.set(StandardDeduction=value(f["standardDeduction"])).put("Allowance:Exemptions", value(f["personalExemption"])).put("Allowance:SpecialExemptions", value(f["ageOrBlindExemption"]))
    r.field(SupplementalRate=percent(b["all"][-1]["rate"]))


def west_virginia(r, f, b):
    r.table("Brackets", brackets(b["annual/two"], lambda row: row["base"])).table("Brackets.OneEarner", brackets(b["annual/one"], lambda row: row["base"]))
    r.put("Allowance:Exemptions", value(f["exemptionPerPeriod"])["annual"]).set(RoundTo=1)
    per_period(r, "Allowance:Exemptions", value(f["exemptionPerPeriod"]))
    for kind, ours in (("two", "Brackets"), ("one", "Brackets.OneEarner")):
        tables_per_period(r, ours, {period: b.get(f"{period}/{kind}") for period in PERIODS}, lambda row: row["base"])


def wisconsin(r, f, b):
    base = value(f["baseTax"])
    r.table("Brackets", brackets(b["all"], lambda row: base.get(str(row["over"]), 0)))
    for status, ours in (("single", "Single"), ("married", "Married")):
        d = value(f["deduction"])[status]
        r.table("StandardDeduction." + ours, [
            {"Minimum": 0, "Maximum": number(d["phaseOutOver"]), "Rate": 0, "FixedAmount": 0, "BaseAmount": number(d["maximum"])},
            {"Minimum": number(d["phaseOutOver"]), "Maximum": number(d["zeroFrom"]), "Rate": -number(d["phaseOutRate"]), "FixedAmount": 0, "BaseAmount": number(d["maximum"])},
            {"Minimum": number(d["zeroFrom"]), "Maximum": None, "Rate": 0, "FixedAmount": 0, "BaseAmount": 0},
        ])
    r.put("Allowance:Exemptions", value(f["exemption"]))


BUILDERS = {
    "AL": alabama, "AR": arkansas, "AZ": arizona, "CA": california, "CO": colorado, "CT": connecticut, "DC": district_of_columbia, "DE": delaware, "GA": georgia,
    "HI": hawaii, "IA": iowa, "ID": idaho, "IL": illinois, "IN": indiana, "KS": kansas, "KY": kentucky, "LA": louisiana, "MA": massachusetts, "MD": maryland, "ME": maine, "MI": michigan,
    "MN": minnesota, "MO": missouri, "MS": mississippi, "MT": montana, "NC": north_carolina, "ND": north_dakota,
    "NE": nebraska, "NJ": new_jersey, "NM": new_mexico, "NY": new_york, "OH": ohio, "OK": oklahoma, "OR": oregon,
    "PA": pennsylvania, "PR": puerto_rico, "RI": rhode_island, "SC": south_carolina, "UT": utah, "VA": virginia, "VT": vermont, "WI": wisconsin, "WV": west_virginia,
}


def facts(jurisdiction):
    with open(FACTS / jurisdiction / "facts.json") as file:
        return json.load(file)


def versions(state, data):
    """The recorded versions as (first day, last day, version, change), the days as texts, open ends as None."""
    result = []
    for version in data["incomeTax"]:
        start, end = version.get("effectiveFrom"), version.get("effectiveTo")
        if not version.get("figures") or (state == "NC" and "withholdingRate" not in version["figures"]):
            continue
        if state == "GA":
            # The guide of May 2026 gives the rate before it too, and the same deductions.
            before = {**version, "figures": {**version["figures"], "rate": version["figures"]["rateBefore2026-05-11"]}}
            result.append(("2026-01-01", "2026-05-10", before))
        if state == "AR" and version.get("supersededBy"):
            # Both editions say January 1; the second was posted on May 29 and employers change from then on.
            end = "2026-05-28"
        elif state == "AR" and start < "2027":
            start, end = "2026-05-29", "2026-12-31"
        if state == "ID":
            # The guide of July applies to the year: the figures follow the federal standard deduction of 2026.
            start = "2026-01-01"
        if state == "LA" and start and start.startswith("2027"):
            # An emergency rule: it ends after 180 days unless it is renewed or replaced.
            end = "2027-06-29"
        result.append((start or "2026-01-01", end, version))
    return result


def mirror(state, year, add, tables, rules):
    """A territory's income tax: the federal rule of the year, tables included, as the territory's own."""
    jurisdiction = "US-" + state
    version = facts(jurisdiction)["incomeTax"][0]
    first, last = f"{year}-01-01", f"{year}-12-31"
    code = jurisdiction + "-SIT"
    credited = {}
    if "wageAndSalaryTax" in version["figures"]:
        wages = Rule(version, {"wageAndSalaryTax": {"page": version["figures"]["wageAndSalaryTax"]["page"]}})
        rows = value(version["figures"]["wageAndSalaryTax"])
        # The rate of a row is on all of the wages: what it comes to at the row's start is the row's base amount.
        whole = lambda row: row["rate"] * row["over"]
        wages.table("Brackets", brackets(rows["annual"], whole))
        tables_per_period(wages, "Brackets", rows, whole)
        add(wages, jurisdiction + "-WST", f"{NAMES[state]} wage and salary tax", first, last, {})
        rules[-1]["SourcePage"] = str(version["figures"]["wageAndSalaryTax"]["page"])
        credited = {"CreditedTaxCodes": [jurisdiction + "-WST"]}
    with open(RECIPES / f"income-tax-united-states-{year}.recipe.json", encoding="utf-8-sig") as file:
        steps_of = {step["name"]: step for step in json.load(file)["steps"]}
    federal = next(rule for rule in steps_of["IncomeTaxRules"]["Rules"] if rule["TaxCode"] == "US-FIT")
    own = {}
    for key, table in federal["Tables"].items():
        source = next(item for item in steps_of["TaxTable"]["TaxTables"] if item["ItemId"] == table)
        own[key] = item_id(f"table:{code}:{first}:{key}")
        tables.append({**source, "ItemId": own[key], "Name": f"{NAMES[state]} income tax {first} {key}"})
    rule = {key: item for key, item in federal.items() if key != "ExceptJurisdictions"}
    rule.update({"ItemId": item_id(f"rule:{code}:{first}"), "TaxCode": code, "Name": f"{NAMES[state]} income tax", "Jurisdiction": jurisdiction, **credited, "Tables": own, "Evidence": "Entered"})
    rules.append(rule)


def next_day(day):
    return (datetime.date.fromisoformat(day) + datetime.timedelta(days=1)).isoformat()


def build(state, year):
    jurisdiction = "US-" + state
    data = facts(jurisdiction) if state in BUILDERS else None
    rules, tables = [], []
    first, last = f"{year}-01-01", f"{year}-12-31"
    code = jurisdiction + "-SIT"

    def add(rule, tax_code, name, start, end, extra):
        tables_of = {}
        for key, rows in rule.tables.items():
            table_id = item_id(f"table:{tax_code}:{start}:{key}")
            tables_of[key] = table_id
            tables.append({
                "ItemId": table_id,
                "Name": f"{name} {start} {key}",
                "EffectiveFromUtc": start + "T00:00:00Z",
                "EffectiveToUtc": end + "T00:00:00Z",
                "Rows": rows,
            })
        item = {
            "ItemId": item_id(f"rule:{tax_code}:{start}"),
            "TaxCode": tax_code,
            "Name": name,
            "Jurisdiction": extra.pop("Jurisdiction", jurisdiction),
            "Category": "IncomeTax",
            "Payer": "Employee",
            "EffectiveFrom": start,
            "EffectiveTo": end,
            "Enabled": True,
            "Source": extra.pop("Source", "UnitedStatesStateFormula"),
            "Method": extra.pop("Method", "UnitedStatesStateFormula"),
        }
        item.update(extra)
        item.update(rule.fields)
        if tables_of:
            item["Tables"] = tables_of
        if rule.parameters:
            item["Parameters"] = rule.parameters
        item["SourceId"] = rule.version["source"]
        item["SourcePage"] = pages(rule.version)
        item["Evidence"] = "Compared" if compared(item["Jurisdiction"]) else "Entered"
        rules.append(item)

    recorded = [] if data is None else [entry for entry in versions(state, data) if entry[0] <= last and (entry[1] is None or entry[1] >= first)]
    if state == "ND":
        # Two methods of one document: by the federal form of 2020 or later, and by an older one.
        recorded, older = recorded[:1], recorded[1:]

    if state == "MS" and year == 2027:
        # The law sets the next years' rate; the publication gives everything else until a new edition.
        start, end, version = recorded[0]
        rate = version["figures"]["scheduledRates"][str(year)]["value"]
        version = json.loads(json.dumps(version))
        version["brackets"]["A"][-1]["rate"] = rate
        version["source"] = version["figures"]["scheduledRates"]["source"]
        recorded = [(start, end, version)]

    for start, end, version in recorded:
        start, end = max(start, first), min(end or last, last)
        rule = Rule(version, version["figures"])
        BUILDERS[state](rule, rule.figures, version.get("brackets") or {})
        if state == "ND":
            for _, _, old in older:
                north_dakota_older(rule, plain(old["figures"]), old["brackets"])
        add(rule, code, f"{NAMES[state]} income tax", start, end, {"UsesElections": True, **({"Residency": "Resident"} if state == "DC" else {}), **({"ResidentCredit": RESIDENT_CREDIT[state]} if state in RESIDENT_CREDIT else {})})
        if state == "MS" and year == 2027:
            rules[-1]["Evidence"] = "Entered"

        if state == "IN":
            county = Rule(version, version["figures"])
            indiana_allowances(county, county.figures)
            with open(FACTS / "US-IN" / str(year) / "counties.csv", newline="") as file:
                for row in csv.DictReader(file):
                    county.put("LocalRate." + row["code"], percent(row["rate"]))
            county.put("LocalCodeRequired", 1)
            add(county, "US-IN-CIT", "Indiana county income tax", start, end, {"Jurisdiction": "US-IN-COUNTY", "UsesElections": True, "ElectionsFrom": "US-IN", "CollectedBy": "US-IN"})

        if state == "OH":
            # Whoever lives in a district with a tax: on the state's taxable wages, or on all wages in an earned income one.
            source = {**version, "source": f"us-oh-school-districts-{year}"}
            district = Rule(source, version["figures"])
            district.set(Allowance=value(district.figures["annualExemption"]))
            with open(FACTS / "US-OH" / str(year) / "school-districts.csv", newline="") as file:
                for row in csv.DictReader(file):
                    district.put(("LocalWageRate." if row["base"] == "earned-income" else "LocalRate.") + row["number"], percent(row["rate"]))
            add(district, "US-OH-SDIT", "Ohio school district income tax", max(start, f"{year}-01-01"), end, {"Jurisdiction": "US-OH-SCHOOLDISTRICT", "UsesElections": True, "ElectionsFrom": "US-OH", "CollectedBy": "US-OH"})

    if state == "NY":
        for city, tax_code, name in (("US-NY-NYC", "US-NY-NYC-RIT", "New York City resident tax"),):
            for start, end, version in versions(city, facts(city)):
                if start <= last and (end is None or end >= first):
                    start, end = max(start, first), min(end or last, last)
                    rule = Rule(version, version["figures"])
                    new_york(rule, rule.figures, version["brackets"])
                    add(rule, tax_code, name, start, end, {"Jurisdiction": city, "UsesElections": True, "ElectionsFrom": "US-NY", "CollectedBy": "US-NY", "Residency": "Resident"})

        for start, end, version in versions("US-NY-YONKERS", facts("US-NY-YONKERS")):
            if start <= last and (end is None or end >= first):
                start, end = max(start, first), min(end or last, last)
                rates = version["supplementalRates"]
                resident = Rule(version, version["figures"])
                add(resident, "US-NY-YON-RIT", "Yonkers resident tax", start, end, {
                    "Jurisdiction": "US-NY-YONKERS", "CollectedBy": "US-NY", "Residency": "Resident", "Source": "ShareOfTax", "Method": "Percentage",
                    "ShareOfTaxCode": code, "ShareMultiplier": round(rates["resident"]["value"] / 0.117, 4)})
                nonresident = Rule(version, version["figures"])
                other = version["nonresident"]
                rows = value(other["annualExclusion"])
                nonresident.set(Rate=percent(value(other["rate"])), NoTaxThreshold=rows[1]["over"])
                nonresident.table("StandardDeduction", steps([(0, 0)] + [(row["over"], row["exclusion"]) for row in rows[1:]], just_over=True))
                nonresident.field(SupplementalRate=percent(rates["nonresident"]["value"]))
                add(nonresident, "US-NY-YON-NET", "Yonkers nonresident earnings tax", start, end, {"Jurisdiction": "US-NY-YONKERS", "CollectedBy": "US-NY", "Residency": "Nonresident"})

    if state in MIRRORS:
        mirror(state, year, add, tables, rules)

    if state == "DC" or (state == "NC" and year == 2026):
        # Put together from several documents: no table of the year was there to compare it with.
        for rule in rules:
            rule["Evidence"] = "Entered"

    income = bool(rules)
    state_locals.add_rules(state, year, add, Rule, steps, brackets)
    local = income < len(rules) and any(rule["Jurisdiction"].count("-") > 1 for rule in rules)
    withheld = len(rules)
    rules += state_programs.rules(state, year, item_id)
    if not rules:
        return None

    name = NAMES.get(state) or state_programs.NAMES[state]
    what = f"{name}'{'' if name.endswith('s') else 's'} taxes on wages for pay dates in {year}: "
    what += "income tax withholding, by " + ("the federal method and the lines of a Form W-4" if state in MIRRORS else "the state's published formula and the lines of its withholding certificate") if income else ""
    what += (", " if income else "") + "local taxes" if local else ""
    others = len(rules) > withheld
    what += (", and " if income or local else "") + "unemployment insurance and the other taxes and contributions the state collects on wages" if others else ""
    if not income and state not in NO_INCOME_TAX:
        what += f". Income tax isn't included: {name}'s figures for {year} could not be read from an official document"
    return {
        "name": f"IncomeTaxUnitedStates{name.replace(' ', '')}{year}",
        "displayName": f"United States Payroll Taxes: {name} for {year}",
        "description": f"Adds {what}. It applies to employers registered in {jurisdiction}. Every figure names the official document it was read from. Compare the amounts with the state's current publication before paying people with them.",
        "author": "CrestApps",
        "website": "https://crestapps.com",
        "version": "1.0.0",
        "issetuprecipe": False,
        "categories": ["taxation"],
        "tags": ["income tax", "payroll", "taxes", "united states", name.lower()],
        "steps": [
            {"name": "Feature", "enable": ["CrestApps.OrchardCore.Taxation.IncomeTax", "CrestApps.OrchardCore.Taxation.IncomeTax.UnitedStates"]},
            *([{"name": "TaxTable", "TaxTables": tables}] if tables else []),
            {"name": "IncomeTaxRules", "Rules": rules},
        ],
    }


# What each guide tells the employer of a resident who works in another state that withholds: "residency.residentCredit"
# in the facts has the words and the page. A state that isn't here says nothing, or asks for its tax in full.
RESIDENT_CREDIT = {
    **dict.fromkeys(("CA", "CT", "IN", "KS", "MA", "MN", "MO", "NJ", "NY", "UT", "VT"), "Difference"),
    **dict.fromkeys(("AL", "CO", "GA", "IL", "LA", "MS", "NC", "PA", "PR", "SC"), "NotWithheld"),
}


# No income tax to withhold.
NO_INCOME_TAX = ("AK", "FL", "NH", "NV", "SD", "TN", "TX", "WA", "WY")

state_programs.STATE_NAMES.update(NAMES)


def main():
    arguments = [argument for argument in sys.argv[1:] if not argument.startswith("--")]
    check = "--check" in sys.argv
    states = [argument.replace("US-", "") for argument in arguments] or sorted({*BUILDERS, *MIRRORS, *state_programs.states()})
    different = []
    for state in states:
        for year in YEARS:
            recipe = build(state, year)
            path = RECIPES / f"income-tax-us-{state.lower()}-{year}.recipe.json"
            if recipe is None:
                print(f"US-{state} {year}: no recorded figures")
                continue
            text = json.dumps(recipe, indent=2, ensure_ascii=False) + "\n"
            if check:
                if not path.exists() or path.read_text() != text:
                    different.append(path.name)
            else:
                path.write_text(text)
    if different:
        sys.exit("Different from the recorded facts: " + ", ".join(different))


if __name__ == "__main__":
    main()
