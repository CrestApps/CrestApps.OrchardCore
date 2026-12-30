"""The cities', counties' and districts' taxes on wages.

Used by build_state_recipes.py. The figures are in tests/fixtures/tax/<state>/local.json, and in the lists of places by
code beside it, each with the official document it was read from; this module only says how each is withheld and holds no
figure of its own. A tax with no recorded figure gets no rule, so a pay run says it is missing.
"""
import csv
import json
import pathlib
import re

FACTS = pathlib.Path(__file__).resolve().parents[2] / "tests/fixtures/tax"

INCOME = "IncomeTax"
SOCIAL = "SocialInsurance"

# What a tax's rule has besides its figures, by state and code. "code" is the tax code when it isn't made from the place;
# "category" the wages it is on when they aren't those of income tax.
TAXES = {
    # Compensation for work in the city, retirement deferrals included.
    ("MO", "STLPE"): {"category": SOCIAL},
}


def percent(rate):
    return number(float(rate) * 100)


def number(amount):
    amount = round(float(amount), 6)
    return int(amount) if amount == int(amount) else amount


def code_of(place):
    """The part of a jurisdiction an address's city gives: upper-case letters and digits."""
    return re.sub(r"[^A-Z0-9]", "", place.upper())


def read(state, name):
    with open(FACTS / f"US-{state}" / name, newline="", encoding="utf-8") as file:
        return list(csv.DictReader(file))


def add_rules(state, year, add, rule_of, steps, brackets):
    """Adds a state's local rules of a year with the caller's `add`."""
    path = FACTS / f"US-{state}" / "local.json"
    if not path.exists():
        return
    first, last = f"{year}-01-01", f"{year}-12-31"
    for tax in json.loads(path.read_text(encoding="utf-8"))["taxes"]:
        for version in tax.get("years", {}).get(str(year), []):
            start, end = max(version.get("effectiveFrom") or first, first), min(version.get("effectiveTo") or last, last)
            build = BY_CODE.get((state, tax["code"]))
            if build:
                build(tax, version, year, start, end, add, rule_of, steps, brackets)
            else:
                city(state, tax, version, start, end, add, rule_of)


def city(state, tax, version, start, end, add, rule_of):
    """A rate on wages, or an amount a month: one rule for each side, and for residents and others when they differ."""
    place = f"US-{state}-{code_of(tax['place'])}"
    more = TAXES.get((state, tax["code"]), {})
    employer = tax["payer"] == "employer"
    common = {"Jurisdiction": place, "CollectedBy": f"US-{state}", "Category": more.get("category", INCOME)}
    if employer:
        common.update(Payer="Employer", ByPlaceOfWork=True)

    def flat(rate, suffix, name, **fields):
        rule = rule_of({**version, "figures": {"rate": {"page": version.get("page")}}}, {})
        if version.get("minimumEmployees"):
            fields["MinimumEmployees"] = version["minimumEmployees"]
        for field, key in (("WageBase", "wageBase"), ("YearlyMaximum", "yearlyMaximum")):
            if version.get(key):
                fields[field] = number(version[key])
        add(rule, place + suffix, name, start, end, {**common, "Source": "FlatRate", "Method": "Percentage", "Rate": percent(rate), **fields})

    if version.get("fixedAmount") is not None:
        if version.get("fixedPer") != "month":
            raise ValueError(f"US-{state} {tax['code']}: an amount per {version.get('fixedPer')}")
        rule = rule_of({**version, "figures": {"amount": {"page": version.get("page")}}}, {})
        threshold = version.get("threshold")
        add(rule, place + ("-OPT-ER" if employer else "-OPT-EE"), tax["name"], start, end, {
            **common, "ByPlaceOfWork": True, "Source": "FixedAmount", "Method": "FixedAmount", "MonthlyAmount": number(version["fixedAmount"]),
            **({"MonthlyThreshold": number(threshold["amount"] if isinstance(threshold, dict) else threshold)} if threshold else {})})
        return

    resident, other = version.get("residentRate"), version.get("nonresidentRate")
    if resident is None and other is None and version.get("rate") is None:
        return
    if employer:
        flat(version["rate"], "-PET", tax["name"])
    elif resident is None or other is None or resident == other:
        # Only where the work is done, for a tax that names no residents (an occupational license fee).
        only = {"ByPlaceOfWork": True} if resident is None and more.get("work", True) and tax["kind"] != "income" else {}
        flat(version["rate"] if version.get("rate") is not None else resident if resident is not None else other, "-EIT", tax["name"], **only)
    else:
        flat(resident, "-R", f"{tax['name']} (resident)", Residency="Resident")
        flat(other, "-NR", f"{tax['name']} (nonresident)", Residency="Nonresident")


def pennsylvania_eit(tax, version, year, start, end, add, rule_of, steps, brackets):
    """The higher of the home's rate and the place of work's, by the codes of the Residency Certification Form."""
    rule = rule_of({**version, "figures": {"rates": {"page": version.get("page")}}}, {})
    rows = read("PA", version["files"][0])
    # The code of a home, or a place of work, outside the state: no rate of its own.
    outside = tax["outsideStateCode"]
    for row in rows:
        if row["psd"] != tax["ownTaxCode"]:
            rule.put("LocalRate." + row["psd"], percent(row["residentRate"] or 0))
    rule.put("LocalRate." + outside, 0)
    for row in rows:
        if row["psd"] != tax["ownTaxCode"]:
            rule.put("WorkLocalRate." + row["psd"], percent(row["nonresidentRate"] or 0))
    rule.put("WorkLocalRate." + outside, 0)
    rule.put("LocalCodeRequired", 1)
    add(rule, "US-PA-EIT", tax["name"], start, end, {
        "Jurisdiction": "US-PA-EIT", "CollectedBy": "US-PA", "ElectionsFrom": "US-PA", "UsesElections": True, "ExceptJurisdictions": ["US-PA-PHILADELPHIA"]})


def pennsylvania_lst(tax, version, year, start, end, add, rule_of, steps, brackets):
    """An amount a year by the place of work."""
    rule = rule_of({**version, "figures": {"amounts": {"page": version.get("page")}}}, {})
    for row in read("PA", version["files"][0]):
        rule.put("LocalYearlyAmount." + row["psd"], row["totalLst"] or 0)
    rule.put("LocalYearlyAmountAtOnce", tax["takenAtOnceUpTo"])
    rule.put("LocalCodeRequired", 1)
    add(rule, "US-PA-LST", tax["name"], start, end, {
        "Jurisdiction": "US-PA-LST", "CollectedBy": "US-PA", "ElectionsFrom": "US-PA", "UsesElections": True, "ByPlaceOfWork": True,
        "ExceptJurisdictions": ["US-PA-PHILADELPHIA"], "Source": "FixedAmount", "Method": "FixedAmount"})


def portland(tax, version, year, start, end, add, rule_of, steps, brackets):
    """The employer handbooks' formula: Oregon's subtractions come off the year's wages, then the rates above the threshold."""
    deductions = tax.get("withholdingDeductions", {}).get(str(year))
    if not deductions:
        return
    rule = rule_of({**version, "figures": {"rate": {"page": version.get("page")}}}, {})
    standard, rows = deductions["standardDeduction"], deductions["federalTaxSubtraction"]
    rule.table("StandardDeduction", steps([(0 if index == 0 else row["wagesFrom"], row["deduction"] + standard) for index, row in enumerate(rows)]))
    rule.table("Brackets", brackets(version.get("brackets") or [{"over": 0, "rate": 0}, {"over": version["threshold"]["amount"], "rate": version["rate"]}]))
    place = tax["jurisdiction"]
    add(rule, place + ("-SHS" if place == "US-OR-METRO" else "-PFA"), tax["name"], start, end, {
        "Jurisdiction": place, "CollectedBy": "US-OR", "ElectionsFrom": "US-OR", "UsesElections": True, "ByPlaceOfWork": True})


BY_CODE = {
    ("PA", "EIT"): pennsylvania_eit,
    ("PA", "LST"): pennsylvania_lst,
    ("OR", "METROSHS"): portland,
    ("OR", "MULTPFA"): portland,
}
