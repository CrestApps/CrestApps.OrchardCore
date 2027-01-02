"""Builds the recipe of the layouts of the states' quarterly unemployment wage files from the field tables of their documents.

The positions, lengths and constants come from tests/fixtures/tax/<state>/wage-file.json, which was read from each
agency's own document. What each field holds is mapped here, by the field's first position. A field the document asks
for that is neither mapped nor listed as left empty, with the reason, stops the build: nothing is guessed.

    python3 utilities/payroll-tax/build_wage_files.py            writes the layouts
    python3 utilities/payroll-tax/build_wage_files.py --check    fails when they are out of date
"""

import json
import sys
from pathlib import Path

from build_state_recipes import item_id

ROOT = Path(__file__).resolve().parents[2]
FIXTURES = ROOT / "tests" / "fixtures" / "tax"
OUTPUT = ROOT / "src" / "Modules" / "CrestApps.OrchardCore.Payroll" / "Recipes" / "payroll-file-layouts-us-wages.recipe.json"

BLANK = {"", "blank", "blank.", "blanks", "blanks."}

# The levels of a record: once a file, once an employer or once a person.
FILE, EMPLOYER, PERSON = "File", "Employer", "Person"

NO_UNIT = "zeros: the employer has no units on file"

NAMES = {"US-CA": "California", "US-TX": "Texas", "US-FL": "Florida", "US-MI": "Michigan", "US-NY": "New York", "US-WA": "Washington", "US-WA-PFML": "Washington paid leave and WA Cares"}

# A layout: the format's code in the fixture, the options of the writer, and each record's level with its fields.
# A field is "key", or "key:format" when the key's usual format isn't the document's.
LAYOUTS = {
    "US-CA": {
        "format": "ICESA",
        "options": {"upperCase": True, "nameCharacters": "-", "textCharacters": " -.,#/&",
                    # The guide's wage plan codes (DE 8300, appendix G), and the larger of the wages of the two programs.
                    "wageTaxes": ["US-CA-SUI", "US-CA-SDI"],
                    "wagePlan": {"disabilityTax": "US-CA-SDI", "both": "S", "disabilityOnly": "J", "unemploymentExempt": "R", "unemploymentVoluntary": "U", "voluntaryOnly": "L", "none": "P"}},
        "records": {
            "E": (EMPLOYER, {24: "employer.name", 74: "employer.street", 114: "employer.city", 139: "employer.state", 149: "employer.zipExtension", 154: "employer.zip"}, {}),
            "S": (PERSON, {2: "person.ssn", 11: "person.last", 31: "person.first", 43: "person.middleInitial", 64: "wages.total", 147: "employer.account", 177: "incomeTax.wages", 191: "incomeTax.withheld", 211: "person.wagePlanCode", 215: "period.monthYear"}, {155: NO_UNIT}),
            "T": (EMPLOYER, {2: "count.people", 27: "wages.total", 199: "incomeTax.wages", 213: "incomeTax.withheld", 227: "count.month1", 234: "count.month2", 241: "count.month3"}, {}),
        },
    },
    "US-TX": {
        "format": "QUICKFILE-ICESA",
        "options": {"upperCase": True, "nameCharacters": " -'", "textCharacters": " -'.,#/&"},
        "records": {
            "A": (FILE, {2: "period.year", 6: "employer.ein", 24: "employer.name", 74: "employer.street", 114: "employer.city", 139: "employer.state", 154: "employer.zip", 159: "employer.zipExtension", 164: "contact.name", 194: "contact.phone", 243: "file.dateMonthFirst"}, {204: "optional"}),
            "B": (FILE, {2: "period.year", 6: "employer.ein"}, {}),
            "E": (EMPLOYER, {2: "period.year", 6: "employer.ein", 24: "employer.name", 74: "employer.street", 114: "employer.city", 139: "employer.state", 149: "employer.zipExtension", 154: "employer.zip", 173: "employer.account", 182: "employer.naics", 188: "period.lastMonth", 190: "count.hasPeople"}, {}),
            "S": (PERSON, {2: "person.ssn", 11: "person.last", 31: "person.first", 43: "person.middleInitial", 64: "wages.total", 92: "wages.taxable", 147: "employer.account", 156: "employer.naics", 212: "person.month1", 213: "person.month2", 214: "person.month3", 215: "period.monthYear"}, {172: NO_UNIT, 221: "optional", 227: "optional"}),
            "T": (EMPLOYER, {2: "count.people", 27: "wages.total", 55: "wages.taxable", 82: "employer.rate", 88: "employer.taxDue", 227: "count.month1", 234: "count.month2", 241: "count.month3", 248: "employer.county", 251: "employer.outsideCounty"}, {}),
            "F": (FILE, {2: "count.people", 12: "count.employers", 41: "wages.total", 71: "wages.taxable"}, {}),
        },
    },
    "US-FL": {
        "format": "FL-FLAT",
        "options": {"oneEmployer": True, "maximumPeople": 20000, "nameCharacters": " ", "textCharacters": " "},
        "records": {
            "00": (FILE, {3: "employer.ein", 12: "employer.account"}, {}),
            "01": (EMPLOYER, {3: "employer.ein", 12: "employer.account", 19: "employer.name", 76: "employer.street", 98: "employer.city", 120: "employer.state", 122: "employer.zip:zip9", 131: "period.year", 135: "period.quarter", 137: "wages.total", 152: "wages.excess", 163: "wages.taxable", 178: "employer.taxDue", 207: "employer.taxDue", 218: "contact.name", 245: "contact.phone", 255: "contact.email"}, {189: "zeros: interest is worked out by the agency", 198: "zeros: a penalty is worked out by the agency"}),
            "02": (PERSON, {3: "person.ssn", 12: "person.first", 27: "person.middleInitial", 28: "person.last", 48: "wages.total", 59: "wages.taxable", 70: "elsewhere.yearTotal", 81: "elsewhere.yearTaxable", 92: "elsewhere.yearState"}, {94: "zeros: wages under a contract with an educational institution aren't kept apart"}),
            "03": (EMPLOYER, {3: "count.month1", 10: "count.month2", 17: "count.month3"}, {}),
            "99": (FILE, {3: "file.dateYearFirst"}, {}),
        },
    },
    "US-MI": {
        "format": "ICESA",
        "options": {"oneEmployer": True, "nameCharacters": " -'", "textCharacters": " -'.,#/&"},
        "records": {
            "E": (EMPLOYER, {2: "period.year", 24: "employer.name", 74: "employer.street", 114: "employer.city", 139: "employer.state", 149: "employer.zipExtension", 154: "employer.zip", 173: "employer.account", 188: "period.lastMonth"}, {209: "=N", 210: "=N"}),
            "S": (PERSON, {2: "person.ssn", 11: "person.last", 31: "person.first", 43: "person.middleInitial", 50: "wages.total", 147: "employer.account", 212: "person.month1", 213: "person.month2", 214: "person.month3", 215: "period.yearMonth", 233: "elsewhere.total:moneyOrBlank", 244: "elsewhere.state"}, {46: "=00", 161: NO_UNIT, 205: "blank is N", 210: "blank is N", 246: "zeros: the obligation assessment isn't active", 260: "blank is N"}),
        },
    },
    "US-NY": {
        "format": "WEB-FILE-CSV",
        "options": {"oneEmployer": True, "nameCharacters": " -'"},
        "records": {
            "row": (PERSON, {1: "person.ssn", 2: "person.last", 3: "person.first", 4: "person.middleInitial", 5: "wages.total", 6: "federal.wages", 7: "incomeTax.withheld", 8: "incomeTax.city:US-NY-NYC", 9: "incomeTax.city:US-NY-YON"}, {10: "=R"}),
        },
    },
    "US-WA": {
        "format": "EAMS-CSV",
        "options": {"oneEmployer": True, "nameCharacters": " -'", "maximumHours": 2208, "careProgram": "US-WA-LTC"},
        "records": {
            "row": (PERSON, {1: "person.ssn", 2: "person.last", 3: "person.first", 4: "person.middle", 5: "person.suffix", 6: "person.hours", 7: "wages.total"}, {8: "blank: no occupation code is on file"}),
        },
    },
    "US-WA-PFML": {
        "format": "PAID-LEAVE-CSV",
        "options": {"oneEmployer": True, "nameCharacters": " -'", "header": True, "requires": ["birthDate"],
                    # Paid leave wages are those before the wage base, without tips.
                    "wageTaxes": ["US-WA-PFML-EE", "US-WA-PFML-ER"], "taxableTax": "US-WA-PFML-EE", "coveredTaxes": ["US-WA-PFML-*"], "withoutKinds": ["Tips"], "careProgram": "US-WA-LTC"},
        "records": {
            "row": (PERSON, {1: "person.ssn", 2: "person.last", 3: "person.first", 4: "person.middleInitial", 5: "person.hours", 6: "wages.total", 7: "person.careExempt", 8: "person.birthDate"}, {}),
        },
    },
}


def field(record, where, target, reason, item, csv):
    """Gets the layout of one field of a document."""
    name = f"{where} {record['code']} field {item.get('column') if csv else item['start']} ({item['name']})"
    result = {"start": item["column"]} if csv else {"start": item["start"], "length": item["length"]}

    if csv and item.get("maxLength"):
        result["length"] = item["maxLength"]

    if target:
        key, _, form = target.partition(":")
        result["key"] = key

        if form:
            result["format"] = form

        return result

    if reason is not None:
        if reason.startswith("="):
            result["value"] = reason[1:]
        elif reason.startswith("zeros"):
            result["value"] = "0" * item["length"]
        elif not csv:
            return None

        return result

    value = item.get("value")

    if value:
        result["value"] = value

        return result

    if item.get("use") == "notUsed" or (item.get("text") or "").strip().lower() in BLANK:
        return None

    raise SystemExit(f"{name} is asked for and isn't mapped: {item.get('text')}")


def layout(name, spec):
    """Gets a layout."""
    state = "-".join(name.split("-")[:2])
    fixture = json.loads((FIXTURES / state / "wage-file.json").read_text(encoding="utf-8"))
    source = next(item for item in fixture["formats"] if item["code"] == spec["format"])
    document = next(item for item in fixture["sources"] if item["id"] == source["source"])
    csv = source["kind"] == "csv"
    records = []

    for record in source["records"]:
        level, targets, left = spec["records"][record["code"]]
        items = record["columns"] if csv else record["fields"]
        starts = {item["column"] if csv else item["start"] for item in items}
        unknown = (set(targets) | set(left)) - starts

        if unknown:
            raise SystemExit(f"{name} {record['code']} has no field at {sorted(unknown)}")

        fields = [field(record, name, targets.get(start), left.get(start), item, csv) for item in items for start in [item["column"] if csv else item["start"]]]
        built = {"code": record["code"], "level": level, "fields": [item for item in fields if item]}

        if csv:
            built["columns"] = [item["name"] for item in items]
        else:
            built["length"] = record["length"]

        records.append(built)

    return {
        "ItemId": item_id(f"file-layout|StateWages|{name}"),
        "Format": "StateWages",
        "File": name,
        "Name": NAMES[name],
        "Layout": members({"kind": "csv" if csv else "fixedWidth", **spec["options"], "records": records}),
        "SourceTitle": f"{document['title']} ({document['edition']})" if document.get("edition") else document["title"],
        "SourceUrl": document["url"],
    }


def members(value):
    """Writes the names of members as recipes do, such as NameCharacters."""
    if isinstance(value, dict):
        return {key[0].upper() + key[1:]: members(item) for key, item in value.items()}

    return [members(item) for item in value] if isinstance(value, list) else value


def main():
    """Writes the layouts, or checks them."""
    recipe = {
        "name": "PayrollUnitedStatesWageFileLayouts",
        "displayName": "United States payroll: the layouts of state wage files",
        "description": "The positions and columns of the states' quarterly unemployment wage files, each from the agency's document. They are added when United States Payroll Filings is turned on; run the recipe to put them back.",
        "author": "CrestApps",
        "website": "https://crestapps.com",
        "version": "1.0.0",
        "issetuprecipe": False,
        "categories": ["payroll"],
        "tags": ["united states", "payroll", "wages"],
        "steps": [
            {"name": "Feature", "enable": ["CrestApps.OrchardCore.Payroll.UnitedStates"]},
            {"name": "PayrollFileLayouts", "Layouts": [layout(name, spec) for name, spec in LAYOUTS.items()]},
        ],
    }
    text = json.dumps(recipe, ensure_ascii=False, indent=2) + "\n"

    if "--check" in sys.argv:
        if not OUTPUT.exists() or OUTPUT.read_text(encoding="utf-8") != text:
            raise SystemExit(f"{OUTPUT.relative_to(ROOT)} is out of date: run python3 utilities/payroll-tax/build_wage_files.py")

        return

    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(text, encoding="utf-8")


if __name__ == "__main__":
    main()
