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
    # Gross pay for the 500 of a month: a retirement deferral doesn't lower it. The program is what a person whose other
    # employer withholds it (Form TD 269) is exempt from; the employer still owes its own part.
    ("CO", "DENEE"): {"category": SOCIAL, "program": "US-CO-DENVER-OPT"},
    ("CO", "DENER"): {"category": SOCIAL},
    ("CO", "GWV"): {"category": SOCIAL, "program": "US-CO-GREENWOODVILLAGE-OPT"},
    ("CO", "GWVER"): {"category": SOCIAL},
    # An amount for each week worked. Someone whose other employer withholds it is exempt from the program.
    ("CO", "GLEN"): {"category": SOCIAL, "program": "US-CO-GLENDALE-OPT"},
    ("CO", "GLENER"): {"category": SOCIAL},
    ("CO", "SHER"): {"category": SOCIAL, "program": "US-CO-SHERIDAN-OPT"},
    ("CO", "SHERER"): {"category": SOCIAL},
    ("AL", "BHAM"): {"category": SOCIAL},
    ("OR", "EUGER"): {"category": SOCIAL},
    ("PA", "PGHPE"): {"category": SOCIAL},
    ("WV", "CHAS"): {"category": SOCIAL, "program": "US-WV-CHARLESTON-OPT"},
    ("WV", "PKB"): {"category": SOCIAL, "program": "US-WV-PARKERSBURG-OPT"},
    ("WV", "WTN"): {"category": SOCIAL, "program": "US-WV-WEIRTON-OPT"},
    ("WV", "WHL"): {"category": SOCIAL, "program": "US-WV-WHEELING-OPT"},
    ("WV", "HTGN"): {"category": SOCIAL, "program": "US-WV-HUNTINGTON-OPT"},
    ("WV", "MGTN"): {"category": SOCIAL, "program": "US-WV-MORGANTOWN-OPT"},
    # Kentucky's occupational license fees: gross pay for work done in the place, retirement deferrals included. The
    # school districts' part is for residents who work in the county, and the county's mental health tax is on its own.
    ("KY", None): {"category": SOCIAL, "workOnly": True},
    ("KY", "FAYSD"): {"place": "Lexington", "suffix": "-SCHOOLS"},
    ("KY", "BOONESD"): {"place": "Boone County", "suffix": "-SCHOOLS"},
    ("KY", "BOONEMH"): {"suffix": "-MH"},
    # Nothing at all under an amount a year, then all of it: no rule can say that, so the site is told one is missing.
    ("KY", "BRAND"): {"skip": True},
    ("KY", "IRV"): {"skip": True},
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
    more = {**TAXES.get((state, None), {}), **TAXES.get((state, tax["code"]), {})}
    if more.get("skip"):
        return
    place = f"US-{state}-{code_of(more.get('place', tax['place']))}"
    employer = tax["payer"] == "employer"
    common = {"Jurisdiction": place, "CollectedBy": f"US-{state}", "Category": more.get("category", INCOME)}
    if employer:
        common.update(Payer="Employer", ByPlaceOfWork=True)
    if more.get("workOnly"):
        common["ByPlaceOfWork"] = True

    def flat(rate, suffix, name, **fields):
        rule = rule_of({**version, "figures": {"rate": {"page": version.get("page")}}}, {})
        if version.get("minimumEmployees"):
            fields["MinimumEmployees"] = version["minimumEmployees"]
        for field, key in (("WageBase", "wageBase"), ("YearlyMaximum", "yearlyMaximum")):
            if version.get(key):
                fields[field] = number(version[key])
        if version.get("exemptionPerAllowance"):
            # Of the city's own certificate, whose extra withholding and claim to be exempt count too.
            fields.update(ExemptionAllowance=number(version["exemptionPerAllowance"]), UsesElections=True)
        add(rule, place + suffix, name, start, end, {**common, "Source": "FlatRate", "Method": "Percentage", "Rate": percent(rate), **fields})

    if version.get("fixedAmount") is not None:
        amount = {"month": "MonthlyAmount", "week": "WeeklyAmount"}.get(version.get("fixedPer"))
        if not amount:
            raise ValueError(f"US-{state} {tax['code']}: an amount per {version.get('fixedPer')}")
        rule = rule_of({**version, "figures": {"amount": {"page": version.get("page")}}}, {})
        threshold = version.get("threshold")
        # What the city prints for a pay period of more than a week.
        for periods, printed in (version.get("fixedAmountPerPeriod") or {}).items():
            rule.put(f"{amount}/{periods}", printed)
        add(rule, place + ("-OPT-ER" if employer else "-OPT-EE"), tax["name"], start, end, {
            **common, "ByPlaceOfWork": True, "Source": "FixedAmount", "Method": "FixedAmount", amount: number(version["fixedAmount"]),
            **({"YearlyMaximum": number(version["yearlyMaximum"])} if version.get("yearlyMaximum") else {}),
            **({"Program": more["program"]} if more.get("program") else {}),
            **({"MonthlyThreshold": number(threshold["amount"] if isinstance(threshold, dict) else threshold)} if threshold else {})})
        return

    resident, other = version.get("residentRate"), version.get("nonresidentRate")
    if resident is None and other is None and version.get("rate") is None:
        return
    if employer:
        # An employer owes nothing on its residents' pay where the city says so.
        flat(version["rate"], "-PET", tax["name"], **({"Residency": "Nonresident"} if resident == 0 and other else {}))
    elif resident and other == 0:
        # Residents only, on one more tax than everyone's.
        flat(resident, more.get("suffix", "-R"), tax["name"], Residency="Resident")
    elif resident is None or other is None or resident == other:
        # Only where the work is done, for a tax that names no residents (an occupational license fee).
        only = {"ByPlaceOfWork": True} if resident is None and more.get("work", True) and tax["kind"] != "income" else {}
        flat(version["rate"] if version.get("rate") is not None else resident if resident is not None else other, more.get("suffix", "-EIT"), tax["name"], **only)
    else:
        # A resident who works in another city of the state with such a tax: its rate comes off, up to this city's own rate
        # for nonresidents.
        credit = {"ResidentCredit": "Difference", "ResidentCreditMaximumShare": number(100 * other / resident)} if tax.get("creditsOtherCities") else {}
        flat(resident, "-R", f"{tax['name']} (resident)", Residency="Resident", **credit)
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


def ohio_municipalities(tax, version, year, start, end, add, rule_of, steps, brackets):
    """The rate of the municipality the work is done in; the home's is withheld only when the person asks for it."""
    rule = rule_of({**version, "figures": {"rates": {"page": version.get("page")}}}, {})
    for row in read("OH", version["files"][0]):
        rule.put("WorkLocalRate." + row["code"], percent(row["rate"]))
    rule.put("WorkLocalRate." + tax["outsideCode"], 0)
    rule.put("LocalCodeRequired", 1)
    add(rule, "US-OH-MUNI", tax["name"], start, end, {
        "Jurisdiction": "US-OH-MUNI", "CollectedBy": "US-OH", "ElectionsFrom": "US-OH", "UsesElections": True, "ByPlaceOfWork": True})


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


def eugene(tax, version, year, start, end, add, rule_of, steps, brackets):
    """Nothing on a pay at or under (or only under) an amount of its period, the rate on all of it otherwise."""
    rule = rule_of({**version, "figures": {"rate": {"page": version.get("page")}}}, {})
    key = "NoTaxThreshold" if "exemptUpTo" in version else "NoTaxBelow"
    exempt = version.get("exemptUpTo") or version["exemptBelow"]
    rule.set(**{"Rate": percent(version["rate"]), key: exempt["annual"]})
    for period, count in (("weekly", 52), ("biweekly", 26), ("semimonthly", 24), ("monthly", 12)):
        rule.put(f"{key}/{count}", exempt[period])
    add(rule, tax["jurisdiction"] + "-EIT", tax["name"], start, end, {
        "Jurisdiction": tax["jurisdiction"], "CollectedBy": "US-OR", "Category": SOCIAL, "ByPlaceOfWork": True})


BY_CODE = {
    ("OR", "EUGEE"): eugene,
    ("PA", "EIT"): pennsylvania_eit,
    ("PA", "LST"): pennsylvania_lst,
    ("OH", "MUNI"): ohio_municipalities,
    ("OR", "METROSHS"): portland,
    ("OR", "MULTPFA"): portland,
}
