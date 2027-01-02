"""The states' unemployment insurance, disability, paid leave, training, transit and workers' compensation taxes.

Used by build_state_recipes.py. The figures are in tests/fixtures/tax/<state>/programs.json, each with the official
document it was read from; this module only says which rule each figure belongs to, and holds no figure of its own.
"""
import json
import pathlib

FACTS = pathlib.Path(__file__).resolve().parents[2] / "tests/fixtures/tax"

UNEMPLOYMENT = "Unemployment"
SOCIAL = "SocialInsurance"
INCOME = "IncomeTax"

NAMES = {
    "AK": "Alaska", "CO": "Colorado", "DC": "District of Columbia", "FL": "Florida", "KY": "Kentucky", "MA": "Massachusetts",
    "ME": "Maine", "MI": "Michigan", "NH": "New Hampshire", "NV": "Nevada", "RI": "Rhode Island", "SD": "South Dakota",
    "TN": "Tennessee", "TX": "Texas", "UT": "Utah", "VI": "U.S. Virgin Islands", "VT": "Vermont", "WA": "Washington",
    "WY": "Wyoming",
}

# Charges collected with unemployment insurance that are not part of the rate on the employer's notice. The others the
# facts list are parts of that rate, or a split of it, so a rule for them would take them twice.
#   "rate": the same for everyone; "assigned": each employer has its own, the figure is a new employer's;
#   "own": each employer has its own, and a new employer has none; "share": a percent of the unemployment tax.
SURCHARGES = {
    ("DC", "ADMIN", "employer"): "rate",
    ("DE", "OPTECH", "employer"): "rate",
    ("HI", "E&T", "employer"): "rate",
    ("AR", "ADMIN", "employer"): "rate",
    ("MA", "COVID", "employer"): "assigned",
    ("MA", "WTF", "employer"): "rate",
    ("MA", "EMAC", "employer"): "own",
    ("ME", "CSSF", "employer"): "rate",
    ("ME", "UPAF", "employer"): "rate",
    ("MN", "ADDL", "employer"): "share",
    ("MT", "AFT", "employer"): "assigned",
    ("NV", "CEP", "employer"): "rate",
    ("RI", "JDF", "employer"): "rate",
    ("NJ", "WF/SWF", "employer"): "assigned",
    ("NJ", "WF/SWF", "employee"): "rate",
    ("NY", "RSF", "employer"): "rate",
    ("OH", "TCSF", "employer"): "rate",
    ("PR", "ESPECIAL", "employer"): "assigned",
    ("SD", "INVFEE", "employer"): "assigned",
    ("SD", "ADMFEE", "employer"): "own",
}

# The fewest employees a charge is owed with.
SURCHARGE_MINIMUMS = {("MA", "EMAC"): 6}

# The programs, by state and code: the category whose wages each is on and what each side's rule has besides its figures.
#   "paid": the employer may pay the employee's part; "minimum": the fewest employees for the employer's part;
#   "place": the tax goes by the place of work, in this jurisdiction; "assigned": a side whose rate is each employer's.
PROGRAMS = {
    ("CA", "ETT"): {"category": UNEMPLOYMENT},
    ("CA", "SDI"): {"category": UNEMPLOYMENT, "paid": True},
    ("CO", "FAMLI"): {"category": SOCIAL, "paid": True, "minimum": 10},
    ("CT", "PFML"): {"category": SOCIAL},
    ("DC", "UPL"): {"category": UNEMPLOYMENT},
    ("HI", "TDI"): {"category": SOCIAL, "assigned": ("employee",)},
    ("DE", "PFMLP"): {"category": SOCIAL, "paid": True, "minimum": 10, "everyone": True},
    ("DE", "PFMLM"): {"category": SOCIAL, "paid": True, "minimum": 25, "everyone": True},
    ("MA", "PFML"): {"category": SOCIAL, "paid": True, "minimum": 25},
    ("MD", "FAMLI"): {"category": SOCIAL, "paid": True, "minimum": 15},
    ("ME", "PFML"): {"category": SOCIAL, "paid": True, "minimum": 15},
    ("MN", "PFML"): {"category": SOCIAL, "paid": True},
    ("RI", "TDI"): {"category": SOCIAL},
    ("NJ", "TDI"): {"category": SOCIAL, "assigned": ("employer",)},
    ("NJ", "FLI"): {"category": SOCIAL},
    ("NM", "WCFEE"): {"category": UNEMPLOYMENT},
    ("NY", "DBL"): {"category": SOCIAL, "paid": True},
    ("NY", "PFL"): {"category": SOCIAL, "paid": True},
    ("NY", "MCTMT"): {"category": SOCIAL, "zones": {"zone1": "US-NY-NYC", "zone2": "US-NY-MCTD2"}},
    ("OR", "PFML"): {"category": SOCIAL, "paid": True, "minimum": 25},
    ("OR", "STT"): {"category": INCOME},
    ("OR", "TRIMET"): {"category": SOCIAL, "place": "US-OR-TRIMET"},
    ("OR", "LANE"): {"category": SOCIAL, "place": "US-OR-LANE"},
    ("OR", "WBF"): {"category": UNEMPLOYMENT, "paid": True},
    ("PR", "SINOT"): {"category": SOCIAL},
    ("VT", "CCC"): {"category": INCOME, "paid": True},
    ("WA", "PFML"): {"category": SOCIAL, "paid": True, "minimum": 50},
    ("WA", "LTC"): {"category": SOCIAL, "paid": True},
    ("WA", "WC"): {"category": UNEMPLOYMENT, "hourly": True},
}

# What a pay statement calls each: the agency's name, in sentence case.
TITLES = {
    ("AR", "ADMIN"): "Arkansas administrative assessment",
    ("DE", "PFMLP"): "Delaware Paid Leave: parental",
    ("DE", "PFMLM"): "Delaware Paid Leave: medical and family caregiving",
    ("DC", "ADMIN"): "District of Columbia administrative assessment",
    ("DE", "OPTECH"): "Delaware operations and technology tax",
    ("OH", "TCSF"): "Ohio technology and customer service fee",
    ("HI", "E&T"): "Hawaii employment and training assessment",
    ("MA", "COVID"): "Massachusetts COVID-19 recovery assessment",
    ("MA", "WTF"): "Massachusetts workforce training fund",
    ("MA", "EMAC"): "Massachusetts employer medical assistance contribution",
    ("MA", "PFML"): "Massachusetts paid family and medical leave",
    ("ME", "CSSF"): "Maine competitive skills scholarship fund",
    ("ME", "UPAF"): "Maine unemployment program administrative fund",
    ("MN", "ADDL"): "Minnesota additional assessment",
    ("MT", "AFT"): "Montana administrative fund tax",
    ("NJ", "WF/SWF"): "New Jersey workforce development funds",
    ("NY", "RSF"): "New York re-employment service fund",
    ("PR", "ESPECIAL"): "Puerto Rico special contribution",
    ("SD", "INVFEE"): "South Dakota investment fee",
    ("SD", "ADMFEE"): "South Dakota administrative fee",
    ("CA", "ETT"): "California employment training tax",
    ("CA", "SDI"): "California disability insurance (SDI)",
    ("CO", "FAMLI"): "Colorado family and medical leave insurance (FAMLI)",
    ("CT", "PFML"): "Connecticut paid leave",
    ("DC", "UPL"): "District of Columbia paid family leave",
    ("HI", "TDI"): "Hawaii temporary disability insurance",
    ("MD", "FAMLI"): "Maryland family and medical leave insurance (FAMLI)",
    ("ME", "PFML"): "Maine paid family and medical leave",
    ("MN", "PFML"): "Minnesota paid leave",
    ("RI", "TDI"): "Rhode Island temporary disability insurance",
    ("RI", "JDF"): "Rhode Island job development assessment",
    ("NV", "CEP"): "Nevada career enhancement program",
    ("NJ", "TDI"): "New Jersey temporary disability insurance",
    ("NJ", "FLI"): "New Jersey family leave insurance",
    ("NM", "WCFEE"): "New Mexico workers' compensation fee",
    ("NY", "DBL"): "New York disability benefits",
    ("NY", "PFL"): "New York paid family leave",
    ("NY", "MCTMT"): "New York commuter transportation mobility tax",
    ("OR", "PFML"): "Paid Leave Oregon",
    ("OR", "STT"): "Oregon statewide transit tax",
    ("OR", "TRIMET"): "TriMet transit district tax",
    ("OR", "LANE"): "Lane Transit District tax",
    ("OR", "WBF"): "Oregon Workers' Benefit Fund assessment",
    ("PR", "SINOT"): "Puerto Rico disability insurance (SINOT)",
    ("VT", "CCC"): "Vermont child care contribution",
    ("WA", "PFML"): "Washington paid family and medical leave",
    ("WA", "LTC"): "WA Cares Fund",
    ("WA", "WC"): "Washington workers' compensation",
}

# The sample company's own rule for Texas, which the shipped one takes the place of.
KNOWN_IDS = {("US-TX-SUI", 2026): "4x0fy4thjckfasv743wyggy7fk"}


def number(amount):
    amount = round(float(amount), 6)
    return int(amount) if amount == int(amount) else amount


def percent(rate):
    return number(float(rate) * 100)


def code_of(name):
    """E&T is ET and WF/SWF is WF in a tax code."""
    return name.split("/")[0].replace("&", "")


def of_year(item, year):
    """A figure's value for a year: its own entry when it has yearly ones, else the figure itself."""
    years = item.get("years")
    if years is None:
        return item["rate"]
    figure = years.get(str(year))
    if not isinstance(figure, dict):
        return figure
    if "rate" in figure:
        return figure["rate"]
    # By quarter: one rule holds the year only when every quarter's is the same.
    quarters = set(figure.values())
    if len(quarters) != 1:
        raise ValueError(f"{item['code']} {year}: a rate for each quarter")
    return quarters.pop()


def rules(state, year, item_id):
    """The rules of a state for a year; none for a tax whose figures were not found, so a pay run says it is missing."""
    path = FACTS / f"US-{state}" / "programs.json"
    if not path.exists():
        return []
    data = json.loads(path.read_text(encoding="utf-8"))
    jurisdiction = f"US-{state}"
    name = NAMES.get(state) or STATE_NAMES[state]
    result = []

    def add(code, title, payer, category, source, page, first=None, last=None, where=None, program=None, **fields):
        first, last = first or f"{year}-01-01", last or f"{year}-12-31"
        item = {
            "ItemId": KNOWN_IDS.get((code, year)) or item_id(f"rule:{code}:{first}"),
            "TaxCode": code,
            "Name": title,
            "Jurisdiction": where or jurisdiction,
        }
        if where:
            item.update({"CollectedBy": jurisdiction, "ByPlaceOfWork": True})
        kind = "ShareOfTax" if "ShareOfTaxCode" in fields else "FixedAmount" if any(key in fields for key in ("HourlyAmount", "QuarterlyAmount")) or fields.get("PayerValue") == "HourlyAmount" else "FlatRate"
        item.update({
            "Category": category,
            "Payer": payer,
            "EffectiveFrom": first,
            "EffectiveTo": last,
            "Enabled": True,
            "Source": kind,
            "Method": "FixedAmount" if kind == "FixedAmount" else "Percentage",
        })
        item.update({key: amount for key, amount in fields.items() if amount is not None})
        if program:
            item["Program"] = program
        item["SourceId"] = source
        if page:
            item["SourcePage"] = str(page)
        item["Evidence"] = "Entered"
        result.append(item)

    insurance = data.get("unemployment") or {}
    figures = (insurance.get("years") or {}).get(str(year))
    sui = f"{jurisdiction}-SUI"

    if figures:
        # The rate is each employer's: without it the pay run stops, whatever a new employer's rate is.
        rate = figures.get("newEmployerRate")
        if rate is not None:
            # A charge with a rule of its own is taken off the published rate that includes it.
            rate -= sum(of_year(charge, year) for charge in insurance.get("surcharges") or []
                        if charge.get("includedInNewEmployerRate") and SURCHARGES.get((state, charge["code"], charge["payer"])) == "rate")
        add(sui, f"{name} unemployment insurance", "Employer", UNEMPLOYMENT, figures["source"], figures.get("page"),
            PayerValue="Rate", NewPayerValue=None if rate is None else percent(rate), WageBase=number(figures["wageBase"]))

        share = (insurance.get("employeeShare") or {}).get("years", {}).get(str(year))
        if share:
            add(f"{sui}-EE", f"{name} unemployment insurance (employee)", "Employee", UNEMPLOYMENT, insurance["employeeShare"]["source"], insurance["employeeShare"].get("page"),
                Rate=percent(share["rate"]), WageBase=None if share.get("wageBase") is None else number(share["wageBase"]))

        for charge in insurance.get("surcharges") or []:
            how = SURCHARGES.get((state, charge["code"], charge["payer"]))
            rate = of_year(charge, year) if how else None
            if rate is None:
                continue
            employee = charge["payer"] == "employee"
            code = f"{jurisdiction}-{code_of(charge['code'])}" + ("-EE" if employee else "")
            title = TITLES[state, charge["code"]] + (" (employee)" if employee else "")
            base = number(figures["wageBase"])
            source = charge["source2026"] if year == 2026 and "source2026" in charge else charge["source"]
            payer = "Employee" if employee else "Employer"
            if how == "share":
                add(code, title, payer, UNEMPLOYMENT, source, charge.get("page"), ShareOfTaxCode=sui, ShareMultiplier=number(rate))
            elif how in ("assigned", "own"):
                add(code, title, payer, UNEMPLOYMENT, source, charge.get("page"), PayerValue="Rate", NewPayerValue=percent(rate) if how == "assigned" else 0, WageBase=base, MinimumEmployees=SURCHARGE_MINIMUMS.get((state, charge["code"])))
            else:
                add(code, title, payer, UNEMPLOYMENT, source, charge.get("page"), Rate=percent(rate), WageBase=base)

    for program in data.get("programs") or []:
        how = PROGRAMS.get((state, program["code"]))
        figures = program["years"].get(str(year))
        if how is None or not figures:
            continue
        code = f"{jurisdiction}-{program['code']}"
        title = TITLES[state, program["code"]]
        first = max(figures.get("effectiveFrom") or f"{year}-01-01", f"{year}-01-01")
        last = figures.get("effectiveTo") or f"{year}-12-31"
        common = {"category": how["category"], "source": figures["source"], "page": figures.get("page"), "first": first, "last": last, "program": code, "where": how.get("place")}
        paid = {"PayerValue": "PaidShare"} if how.get("paid") else {}
        assigned = how.get("assigned", ())
        size = {"MinimumEmployees": how["minimum"]} if "minimum" in how else {}

        if "zones" in how:
            for index, where in enumerate(how["zones"].values(), 1):
                add(f"{code}-{index}", f"{title}, zone {index}", "Employer", **{**common, "where": where}, PayerValue="Rate")
            continue

        if how.get("hourly"):
            # Each employer's amounts by its risk classes: on the agency's notice, never one figure.
            add(f"{code}-EE", f"{title} (employee)", "Employee", **common, PayerValue="HourlyAmount")
            add(f"{code}-ER", title, "Employer", **common, PayerValue="HourlyAmount")
            continue

        if "perHourEmployee" in figures:
            add(f"{code}-EE", f"{title} (employee)", "Employee", **common, **paid, HourlyAmount=number(figures["perHourEmployee"]))
            add(f"{code}-ER", title, "Employer", **common, HourlyAmount=number(figures["perHourEmployer"]))
            continue

        if "perQuarterEmployee" in figures:
            add(f"{code}-EE", f"{title} (employee)", "Employee", **common, QuarterlyAmount=number(figures["perQuarterEmployee"]))
            add(f"{code}-ER", title, "Employer", **common, QuarterlyAmount=number(figures["perQuarterEmployer"]))
            continue

        base = figures.get("wageBase")
        both = bool(figures.get("employeeRate")) and bool(figures.get("employerRate"))
        # Where the agency sets a yearly amount of its own rather than a wage base.
        maximum = figures.get("yearlyMaximumEmployee") if base is None else None
        if figures.get("employeeRate"):
            rate = percent(figures["employeeRate"])
            own = {"PayerValue": "Rate", "NewPayerValue": rate} if "employee" in assigned else {"Rate": rate, **paid}
            add(f"{code}-EE" if both else code, f"{title} (employee)" if both else title, "Employee", **common, **own, **(size if how.get("everyone") else {}),
                WageBase=None if base is None else number(base), YearlyMaximum=None if maximum is None else number(maximum), WeeklyMaximum=figures.get("weeklyMaximum"))
        if figures.get("employerRate"):
            rate = percent(figures["employerRate"])
            own = {"PayerValue": "Rate", "NewPayerValue": rate} if "employer" in assigned else {"Rate": rate}
            base = figures.get("employerWageBase", base)
            add(f"{code}-ER" if both else code, title, "Employer", **common, **own, **size, WageBase=None if base is None else number(base))

    return result


STATE_NAMES = {}


def states():
    """The states with recorded wage tax figures."""
    return sorted(path.parent.name[3:] for path in FACTS.glob("US-*/programs.json"))
