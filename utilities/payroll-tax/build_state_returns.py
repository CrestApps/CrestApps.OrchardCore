"""Builds the recipes of the states' payroll returns from the lines of their documents.

The form numbers, line numbers, labels and due dates come from tests/fixtures/tax/<state>/returns.json, which was read
from each agency's own document. What each line is worked out from is written here, by the line's number. Every line of a
document must be mapped, typed by a person or listed as left out with the reason, or the build stops: nothing is guessed.
A return whose lines weren't found is not built.

    python3 utilities/payroll-tax/build_state_returns.py            writes the recipes
    python3 utilities/payroll-tax/build_state_returns.py --check    fails when they are out of date
"""

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FIXTURES = ROOT / "tests" / "fixtures" / "tax"
RECIPES = ROOT / "src" / "Modules" / "CrestApps.OrchardCore.Payroll" / "Recipes"

STATES = {
    "AK": "Alaska", "AL": "Alabama", "AR": "Arkansas", "AZ": "Arizona", "CA": "California", "CO": "Colorado", "CT": "Connecticut", "DC": "District of Columbia", "FL": "Florida",
    "GA": "Georgia", "HI": "Hawaii", "IA": "Iowa", "ID": "Idaho", "IL": "Illinois", "IN": "Indiana", "KS": "Kansas", "KY": "Kentucky",
    "LA": "Louisiana", "MD": "Maryland", "ME": "Maine", "MN": "Minnesota", "MO": "Missouri", "MS": "Mississippi", "MT": "Montana", "NC": "North Carolina",
    "ND": "North Dakota", "NE": "Nebraska", "NJ": "New Jersey", "NM": "New Mexico", "NY": "New York", "OH": "Ohio", "OK": "Oklahoma",
    "OR": "Oregon", "PA": "Pennsylvania", "RI": "Rhode Island", "SC": "South Carolina", "SD": "South Dakota", "UT": "Utah", "VA": "Virginia", "VT": "Vermont", "WV": "West Virginia",
}

# What a line can be, besides a formula.
TYPED = "typed"  # a person types it: the records can't tell


def out(reason):
    """A line that isn't an amount or a count of the return, with the reason it is left out."""
    return ("out", reason)


def many(*lines):
    """One line of a document that holds several amounts: (number, label, formula) for each."""
    return ("many", lines)


MARK = out("a mark or a text, not an amount")
PERSON = out("a line of each person: the wage file or the wage list has them")
DAYS = out("the liability of each day: the employer's tax liabilities have it")
CHOICE = out("the employer's choice of what to do with an overpayment")

WITHHELD = "TAX('{0}-SIT')"
WAGES = "TAXABLE('{0}-SIT')"
PEOPLE = "PEOPLE('{0}-SIT')"
PEOPLE_WITHHELD = "PEOPLEWITHHELD('{0}-SIT')"
PAID = "DEPOSITS('{0}', 'Withholding')"
UI_PAID = "DEPOSITS('{0}', 'Unemployment')"
UI_WAGES = "SUBJECT('{0}-SUI')"
UI_TAXABLE = "TAXABLE('{0}-SUI')"

MONTHS = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"]


def month(number, codes="'{0}-SIT'"):
    """The tax of a month of the period: 1 is its first."""
    return f"MONTHTAX({number}, {codes})"


def quarter(number, codes="'{0}-SIT'"):
    """The tax of a quarter of a yearly return."""
    return " + ".join(month(value, codes) for value in range((number * 3) - 2, (number * 3) + 1))


def paid_in(*numbers):
    """The deposits for months of the period: 1 is its first."""
    return " + ".join(f"MONTHDEPOSITS({value}, '{{0}}', 'Withholding')" for value in numbers)


def quarter_wages(number, codes="'{0}-SIT'"):
    """The wages of a quarter of a yearly return."""
    return " + ".join(f"MONTHTAXABLE({value}, {codes})" for value in range((number * 3) - 2, (number * 3) + 1))


def workers(number):
    """The people paid for the pay period with the 12th of a month of the quarter."""
    return f"WORKERS({number}, '{{0}}-SUI')"


def workers_by_month(prefix, label="Covered workers"):
    """A line with the people of each month of the quarter."""
    return many(*[(f"{prefix}.{number}", f"{label} in month {number} of the quarter", workers(number)) for number in (1, 2, 3)])


def due(first, second):
    """What is owed, never below zero."""
    return f"GREATEST(0, {first} - {second})"


def tax_at(line, code):
    """The tax of a line's wages at the employer's rate."""
    return f"ROUND([{line}] * COALESCE(RATE('{code}'), 0) / 100, 2)"


# The returns: state -> [(name, index in the fixture, {options}, {line: what it is})].
RETURNS = {
    "AK": [
        ("TQ01C", 0, {"rates": ["US-AK-SUI"]}, {"1": workers_by_month("1"), "2": UI_WAGES, "3": "[2] - [4]", "4": UI_TAXABLE, "5": tax_at("4", "US-AK-SUI"), "6": tax_at("4", "US-AK-SUI-EE"), "7": "[5] + [6]", "8": out("the amount the employer pays"), "9": MARK,
            **{str(n): PERSON for n in range(10, 15)}, "15": MARK, "16": "[2]"}),
    ],
    "AL": [
        ("A1", 0, {}, {"1": MARK, "2": PEOPLE_WITHHELD, "3": WITHHELD, "4": paid_in(1, 2), "5": TYPED, "6": TYPED, "7": TYPED, "8": "[3] - [4] - [5] + [6] + [7]", "9": out("the amount the employer pays")}),
        ("A3", 2, {}, {"Number": ("as", "Statements", PEOPLE), "January to December": many(*[(f"M{n}", f"{MONTHS[n - 1]}: tax withheld", month(n)) for n in range(1, 13)]), "1": PAID, "2": WITHHELD, "3": "[2] - [1]", "4": MARK}),
    ],
    "AR": [
        ("ARK209B", 4, {"rates": ["US-AR-SUI"]}, {"1": workers_by_month("1"), "2": UI_WAGES, "3": "[2] - [4] - [5]", "4": TYPED, "5": UI_TAXABLE, "6": "COALESCE(RATE('US-AR-SUI'), 0)", "7": tax_at("5", "US-AR-SUI"), "8": TYPED, "9": TYPED, "10": TYPED, "11": "[7] + [8] + [9] + [10]", "12": out("the amount the employer pays"), "Part B": PERSON}),
    ],
    "AZ": [
        ("A1QRT", 0, {}, {"E": WAGES, "F": PEOPLE, "A1": "[B4]", "B1": month(1), "B2": month(2), "B3": month(3), "B4": "[B1] + [B2] + [B3]", "3.1": "[A1]", "3.2": PAID, "3.3": "[3.1] - [3.2]", "Part 4 A, B, C": DAYS}),
        ("A1R", 1, {}, {"1": WITHHELD, "2": WAGES, "3": PEOPLE, "4": PEOPLE, "5": TYPED, "6": quarter(1), "7": quarter(2), "8": quarter(3), "9": quarter(4), "10": "[6] + [7] + [8] + [9]"}),
    ],
    "CA": [
        ("DE9", 0, {"rates": ["US-CA-SUI"], "note": "The letters are those of the adjustment form DE 9ADJ, which follows the amounts of the DE 9: the agency's guide no longer prints the lines of the DE 9 itself."}, {
            "": many(
                ("A", "Total subject wages", "SUBJECT('US-CA-SUI')"),
                ("B", "UI taxable wages", UI_TAXABLE),
                ("C", "SDI taxable wages", "TAXABLE('US-CA-SDI')"),
                ("D", "Employer's UI contributions", tax_at("B", "US-CA-SUI")),
                ("E", "Employment training tax", tax_at("B", "US-CA-ETT")),
                ("F", "SDI withheld", "TAX('US-CA-SDI')"),
                ("G", "PIT withheld", WITHHELD),
                ("H", "Subtotal", "[D] + [E] + [F] + [G]"),
                ("I", "Contributions and withholdings paid for the quarter", "DEPOSITS('US-CA')"),
                ("J", "Total taxes due or overpaid", "[H] - [I]"))}),
    ],
    "CO": [
        ("DR1094", 0, {"note": "For employers who file by the quarter. A monthly filer sends the same lines for each month."}, {"1": WITHHELD, "2": TYPED, "3": "[1] - [2]", "4": TYPED, "5": TYPED, "6": "[3] + [4] + [5]"}),
        ("DR1093", 1, {}, {"1": WITHHELD, "2": PAID, "3A": due("[1]", "[2]"), "3B": due("[2]", "[1]"), "4": TYPED, "5": TYPED, "6": "[3A] + [4] + [5]"}),
    ],
    "CT": [
        ("CT941", 0, {"whole": True}, {"1": "WAGES('IncomeTax')", "2": WAGES, "3": WITHHELD, "4": TYPED, "5": PAID, "6": "[4] + [5]", "7": "[3] - [6]", "8a": TYPED, "8b": TYPED, "8": "[8a] + [8b]", "9": CHOICE, "10": CHOICE, "11": "[7] + [8]", "Section 2, 1-6": DAYS,
            "Section 2, 7": many(("S2.7A", "Liability of the first month", month(1)), ("S2.7B", "Liability of the second month", month(2)), ("S2.7C", "Liability of the third month", month(3))), "Section 2, 8": ("as", "S2.8", "[S2.7A] + [S2.7B] + [S2.7C]")}),
        ("CTW3", 1, {"whole": True}, {"1": WITHHELD, "2": WAGES, "3": PEOPLE, "Section 2": many(*[(f"Q{n}", f"Tax withheld in quarter {n}", quarter(n)) for n in range(1, 5)])}),
        ("PaidLeave", 2, {"title": "Paid Leave return", "note": "The program takes the return as a file with one row for each employer: this page has its amounts, not the file."}, {
            **{str(n): MARK for n in (*range(1, 8), *range(9, 30), 32, 33, 34, 39, 40)}, "8": out("the total of every employer in the file"),
            "30": "TAXABLE('US-CT-PFML')", "31": "ROUND([30] * COALESCE(RATE('US-CT-PFML'), 0) / 100, 2)", "35": "PEOPLE('US-CT-PFML')", "36": "SUBJECT('US-CT-PFML')", "37": TYPED, "38": TYPED}),
    ],
    "DC": [
        ("FR900Q", 0, {}, {"1": WITHHELD, "2": PAID, "3": due("[1]", "[2]"), "4": due("[2]", "[1]")}),
        ("FR900A", 1, {}, {"1": WITHHELD, "2": PAID, "3": due("[1]", "[2]"), "4": due("[2]", "[1]")}),
        ("UC30", 2, {"rates": ["US-DC-SUI"]}, {"1": workers_by_month("1"), "2": UI_WAGES, "3": "[2] - [4]", "4": UI_TAXABLE, "5": tax_at("4", "US-DC-SUI"), "6": tax_at("4", "US-DC-ADMIN"), "7": TYPED, "8": TYPED, "9": TYPED, "10": "[5] + [6] + [7] + [8] - [9]", "11": MARK, "12": MARK, "13": MARK, "14": PERSON}),
    ],
    "FL": [
        ("RT6", 0, {"rates": ["US-FL-SUI"]}, {"1": workers_by_month("1"), "2": UI_WAGES, "3": "[2] - [4]", "4": UI_TAXABLE, "5": tax_at("4", "US-FL-SUI"), "6": TYPED, "7": TYPED, "8": TYPED, "9a": "[5] + [6] + [7] + [8]", "9b": out("the amount the employer pays"),
            "10": PERSON, "11": PERSON, "12a": PERSON, "12b": PERSON, "13a": PERSON, "13b": PERSON}),
    ],
    "GA": [
        ("G7", 0, {"note": "A quarterly payer reports only the total of the three months."}, {"A": MARK, "B": many(("B1", "Tax withheld, first month", month(1)), ("B2", "Tax withheld, second month", month(2)), ("B3", "Tax withheld, third month", month(3)), ("B", "Tax withheld, total", "[B1] + [B2] + [B3]")), "C": TYPED, "D": "[B] + [C]", "E": PAID}),
    ],
    "HI": [
        ("HW14", 0, {}, {"A": WAGES, "B": WITHHELD, "C": due("[B]", PAID)}),
        ("HW30", 1, {}, {"2": WAGES}),
    ],
    "IA": [
        ("44095", 0, {}, {"1": WITHHELD, "2": PAID, "3a": TYPED, "3b": TYPED, "3c": TYPED, "3d": TYPED, "3": "[3a] + [3b] + [3c] + [3d]", "4": "[1] - [2] - [3]", "5": TYPED, "6": TYPED, "7": "[4] + [5] + [6]", "8": due("0", "[7]"),
            "Month 1, 2, 3": many(*[(f"Month.{n}", f"Tax liability of month {n}", month(n)) for n in (1, 2, 3)])}),
    ],
    "ID": [
        ("967", 1, {"whole": True}, {"1": WAGES, "2": WITHHELD, "3": PAID, "4": "[2] - [3]", "5": TYPED, "6": TYPED, "7": "[4] + [5] + [6]", "8": PEOPLE, "9": TYPED, "10": "[8] + [9]", "11": TYPED, "12a": "GREATEST(0, [7] + [11])", "12b": "GREATEST(0, 0 - [7] - [11])"}),
    ],
    "IL": [
        ("IL941", 0, {}, {"A1": TYPED, "A2": TYPED, "B": MARK, "1": WAGES, "2a": month(1), "2b": "[2a]", "2c": month(2), "2d": month(3), "2": "[2b] + [2c] + [2d]", "3": TYPED, "4": PAID, "5": "[3] + [4]", "6": due("[2]", "[5]")}),
        ("UI340", 1, {"rates": ["US-IL-SUI"]}, {"1": workers_by_month("1"), "2": UI_WAGES, "3": "[2] - [4]", "4": UI_TAXABLE,
            "5A": "IF([2] < 50000, ROUND([4] * LEAST(COALESCE(RATE('US-IL-SUI'), 0), 5.4) / 100, 2), 0)", "5B": "IF([2] < 50000, 0, ROUND([4] * COALESCE(RATE('US-IL-SUI'), 0) / 100, 2))", "6A": TYPED, "6B": TYPED, "6C": TYPED, "6D": TYPED, "7": "[5A] + [5B] + [6A] + [6B] + [6C] - [6D]", "8": PERSON, "9": PERSON, "10": PERSON, "11": PERSON}),
    ],
    "IN": [
        ("WH3", 1, {"note": "The return also asks for the county tax of each county: the employer's tax liabilities list them."}, {"TaxWithheld": WITHHELD, "CountyTaxWithheld": "TAX('US-IN-CIT')", "CountyWithheldAmt": out("one amount for each county"), "SubtotAmountDue": "[TaxWithheld] + [CountyTaxWithheld]"}),
    ],
    "KS": [
        ("KW3", 1, {}, {"A": WITHHELD, "B": PAID, "C": TYPED, "D": "[B] + [C]", "E": "[A] - [D]", "F": TYPED, "G": TYPED, "H": "[E] + [F] + [G]"}),
    ],
    "KY": [
        ("K3", 1, {"note": "The three amounts of the last filing period of the year are typed: they depend on how often the employer files."}, {"K-3, a": ("as", "K3.a", TYPED), "K-3, b": ("as", "K3.b", TYPED), "K-3, c": ("as", "K3.c", TYPED), "Annual, a": ("as", "Annual.a", PEOPLE), "Annual, b": ("as", "Annual.b", WAGES), "Annual, c": ("as", "Annual.c", WITHHELD)}),
    ],
    "LA": [
        ("L1", 0, {}, {"A": many(("A1", "Tax withheld, first month", month(1)), ("A2", "Tax withheld, second month", month(2)), ("A3", "Tax withheld, third month", month(3))), "B": "[A1] + [A2] + [A3]", "C": PAID, "D": due("[B]", "[C]"), "E": due("[C]", "[B]"), "F": MARK}),
        ("L3", 1, {}, {"Quarters": many(
            *[(f"Q{n}.wages", f"Wages paid in quarter {n}", quarter_wages(n)) for n in range(1, 5)],
            *[(f"Q{n}.tax", f"Tax withheld in quarter {n}", quarter(n)) for n in range(1, 5)],
            ("Total.wages", "Wages paid in the year", "[Q1.wages] + [Q2.wages] + [Q3.wages] + [Q4.wages]"),
            ("Total.tax", "Tax withheld in the year", "[Q1.tax] + [Q2.tax] + [Q3.tax] + [Q4.tax]")),
            "Number of W-2, W-2G and 1099 forms": ("as", "Statements", PEOPLE), "Schedule": PERSON}),
    ],
    "MD": [
        ("MW508", 0, {"note": "Line 3 of the form is the tax of line 3a."}, {
            **{key: MARK for key in ("RV 10-13", "RV 14-22", "RV 23-30", "RV 31-87", "RV 88-109", "RV 110-131", "RV 132-133", "RV 134-138", "RV 139-142", "RV 269-296", "RV 297-311", "RV 312-319", "RV 320-329", "RV 330-330", "RV 331-331", "RV 332-332", "RV 333-338", "RV 497-504", "RV 505-512")},
            "RV 143-148": ("as", "1a", PEOPLE), "RV 149-160": ("as", "2", WITHHELD), "RV 161-172": ("as", "3a", WITHHELD), "RV 173-184": ("as", "3c", PAID), "RV 185-196": ("as", "3d", TYPED),
            "RV 197-208": ("as", "4", "GREATEST(0, [3a] - [3c] - [3d])"), "RV 209-220": ("as", "5", "GREATEST(0, [3c] + [3d] - [3a])"), "RV 221-232": ("as", "6", TYPED), "RV 233-244": ("as", "7", "[5] - [6]"), "RV 245-256": ("as", "Payroll", WAGES), "RV 257-268": ("as", "Pickup", TYPED)}),
    ],
    "ME": [
        ("941ME", 0, {}, {"1": WITHHELD, "2a": PAID, "2b": TYPED, "2c": "[2a] - [2b]", "3a": due("[1]", "[2c]"), "3b": due("[2c]", "[1]"), "4": MARK, "A": MARK, "B": MARK, "C": MARK, "5": "[2a]", "6": "[1]", "7": out("amended returns only")}),
        ("UC1", 2, {"rates": ["US-ME-SUI"]}, {"1": workers_by_month("1"), "2": MARK, "3": UI_WAGES, "4": "[3] - [5]", "5": UI_TAXABLE, "6a": "COALESCE(RATE('US-ME-SUI'), 0)", "6b": tax_at("5", "US-ME-SUI"), "7a": "COALESCE(RATE('US-ME-CSSF'), 0)", "7b": tax_at("5", "US-ME-CSSF"), "7c": "COALESCE(RATE('US-ME-UPAF'), 0)", "7d": tax_at("5", "US-ME-UPAF"), "8": "[6b] + [7b] + [7d]",
            **{str(n): PERSON for n in range(11, 16)}}),
    ],
    "MN": [
        ("Quarter", 0, {"title": "withholding tax return"}, {"1": WAGES, "2": PEOPLE, "3": WITHHELD, "4": PAID, "5": "[3] - [4]", "6a": CHOICE, "6b": CHOICE}),
        ("Year", 1, {"title": "withholding tax return"}, {"1": WAGES, "2": PEOPLE, "3": WITHHELD, "4": PAID, "5": "[3] - [4]", "6a": CHOICE, "6b": CHOICE}),
    ],
    "MO": [
        ("MO941", 0, {"note": "For employers who file by the quarter. A monthly filer sends the same lines for each month."}, {"1": WITHHELD, "2": TYPED, "3": TYPED, "4": "[1] - [2] - [3]", "5": TYPED, "6": TYPED, "7": "[4] + [5] + [6]"}),
        ("MODES4", 1, {"rates": ["US-MO-SUI"]}, {"1": MARK, "2": MARK, "3": MARK, "4": UI_WAGES, "5": "[4] - [6]", "6": UI_TAXABLE, "7": tax_at("6", "US-MO-SUI"), "8": TYPED, "9": TYPED, "10": TYPED, "11": TYPED, "12": "[7] + [8] + [9] + [10] + [11]", "13": workers_by_month("13"), "14": MARK, "15": MARK, **{str(n): PERSON for n in range(16, 22)}}),
    ],
    "MS": [
        ("89140", 1, {}, {"1": MARK, "2": PEOPLE, "3": WAGES, "4": WITHHELD, "5": PAID}),
    ],
    "MT": [
        ("MW3", 0, {}, {"1": PEOPLE, "2": TYPED, "3": WAGES, "4": WITHHELD, "5": PAID, "6": "[4] - [5]", **{letter: out("a row of each deposit period: the employer's tax liabilities have them") for letter in "ABCDE"}}),
        ("UI5", 2, {"rates": ["US-MT-SUI"], "note": "Line 7 uses the rate of US-MT-SUI. When the rate notice gives the administrative fund tax apart, add it."}, {"1": MARK, "2": workers_by_month("2", "Employees"), "3": PERSON, "4": UI_WAGES, "5": "[4] - [6]", "6": UI_TAXABLE, "7": tax_at("6", "US-MT-SUI")}),
    ],
    "NC": [
        ("NC3", 0, {"note": "Lines 1 to 12 are the tax withheld in each month: compare them with what the employer's returns reported, by the lines its filing frequency uses."}, {"1-12": many(*[(str(n), f"{MONTHS[n - 1]}: tax reported as withheld", month(n)) for n in range(1, 13)]), "13": " + ".join(f"[{n}]" for n in range(1, 13)), "14": WITHHELD, "15": TYPED, "16": "[13]", "17": "[14] + [15]", "18": due("[16]", "[17]"), "19": due("[17]", "[16]"), "20": TYPED, "21a": TYPED, "21b": TYPED, "21c": "[21a] + [21b]", "22": due("[18]", "[21c]"), "23": "GREATEST(0, [19] + [20] + [21c] - [18])"}),
    ],
    "ND": [
        ("306", 0, {}, {"1": WITHHELD, "1a": out("amended returns only"), "2": "[1]", "3": TYPED, "4": "[2] + [3]"}),
    ],
    "NE": [
        ("941N", 0, {}, {"1": WAGES, "2": WITHHELD, "3": TYPED, "4": "[2] + [3]", "5": TYPED, "6": "[4] - [5]", "7": ("typed", paid_in(1)), "8": ("typed", paid_in(2)), "9": "[6] - [7] - [8]", "10": TYPED, "11": TYPED, "12": TYPED, "13": "[9] + [10] + [11] + [12]"}),
        ("UI11T", 1, {"rates": ["US-NE-SUI"]}, {"1": workers_by_month("1"), "2": UI_WAGES, "3": "[2] - [4]", "4": UI_TAXABLE, "5": "COALESCE(RATE('US-NE-SUI'), 0)", "6": "ROUND([4] * [5] / 100, 2)", "7": TYPED, "8": TYPED, "9": "[6] - [7] + [8]", "10": MARK}),
        ("W3N", 3, {"note": "An employer who files yearly enters what was paid for the whole year on line 12 and leaves lines 9 to 11 empty."}, {"1": PEOPLE, "2": WAGES, "3": TYPED, "4": TYPED, "5": TYPED, "6": "[2] + [3] + [4] + [5]", "7": WITHHELD, "8": TYPED, "9": ("typed", paid_in(1, 2, 3)), "10": ("typed", paid_in(4, 5, 6)), "11": ("typed", paid_in(7, 8, 9)), "12": ("typed", paid_in(10, 11, 12)), "13": "[8] + [9] + [10] + [11] + [12]", "14": due("[7]", "[13]"), "15": TYPED, "16": TYPED, "17": "[14] + [15] + [16]", "18": due("[13]", "[7]")}),
    ],
    "NJ": [
        ("NJW3M", 1, {}, {"1": PEOPLE, "2": WAGES, "3": WITHHELD}),
    ],
    "NM": [
        ("TRD41431", 0, {"note": "Lines 3 and 4 count the people employed on the last working day of the quarter: change them when someone left before it."}, {**{f"Column {n}": PERSON for n in range(1, 6)}, "1": out("totals of a page"),
            "2": many(("2.wages", "Total quarterly gross wages", WAGES), ("2.tax", "Total state income tax withheld", WITHHELD), ("2.fee", "Total workers' compensation fee due", "[6]")),
            "3": ("typed", "PEOPLE('US-NM-WCFEE-*')"), "4": TYPED, "5": "COALESCE(RULE('US-NM-WCFEE-EE', 'QuarterlyAmount'), 0) + COALESCE(RULE('US-NM-WCFEE-ER', 'QuarterlyAmount'), 0)", "6": "[3] * [5]", "7": "DEPOSITS('US-NM-WCFEE')", "8": due("[6]", "[7]"), "9": TYPED, "10": TYPED, "11": "[8] + [9] + [10]", "12": due("[7]", "[6]")}),
    ],
    "NY": [
        ("NYS45", 0, {"rates": ["US-NY-SUI"], "note": "The employer's rate on file is the normal rate plus the subsidiary rate, without the re-employment service fund, which line 5 adds."}, {
            "a, b, c": many(*[(letter, f"Number of employees, month {n}", workers(n)) for n, letter in enumerate("abc", 1)]), "1": UI_WAGES, "2": "[1] - [3]", "3": UI_TAXABLE, "4": tax_at("3", "US-NY-SUI"), "5": "ROUND([3] * COALESCE(RULE('US-NY-RSF', 'Rate'), 0) / 100, 2)", "6": "[4] + [5]", "7": TYPED, "8": "[6] + [7]", "9": TYPED, "10": due("[8]", "[9]"), "11": due("[9]", "[8]"), "12": MARK, "1a-6a, 1b-3b": out("amended returns only"),
            "13": "[24]", "14": TYPED, "15": PAID, "16": out("amended returns only"), "17": "[14] + [15]", "18": out("amended returns only"), "19": "[17]", "20": due("[13]", "[19]"), "21": due("[19]", "[13]"), "22": "[10] + [20]",
            "C a-d": PERSON, "C e": PERSON, "C f": PERSON, "C g": PERSON, "C h": PERSON, "C i": PERSON, "C j": PERSON,
            "23": many(("23f", "Total UI remuneration paid this quarter", "[1]"), ("23g", "Gross federal wages or distribution", "WAGES('IncomeTax')"), ("23h", "Total NYS tax withheld", WITHHELD), ("23i", "Total NYC tax withheld", "TAX('US-NY-NYC-*')"), ("23j", "Total Yonkers tax withheld", "TAX('US-NY-YON-*')")), "24": "[23h] + [23i] + [23j]"}),
    ],
    "OH": [
        ("IT501", 0, {"note": "For employers who file by the quarter."}, {"WHTotalTax": WITHHELD}),
        ("IT941", 1, {}, {"PriorYearPaid": TYPED,
            "CurrentYearWithheld": many(*[(f"Withheld.{n}", f"Ohio tax withheld, {MONTHS[n - 1]}", month(n)) for n in range(1, 13)], ("Withheld", "Ohio tax withheld, year", " + ".join(f"[Withheld.{n}]" for n in range(1, 13)))),
            "CurrentYearPaid": many(*[(f"Payroll.{n}", f"Ohio gross payroll, {MONTHS[n - 1]}", f"MONTHTAXABLE({n}, '{{0}}-SIT')") for n in range(1, 13)], ("Payroll", "Ohio gross payroll, year", " + ".join(f"[Payroll.{n}]" for n in range(1, 13)))), "RefundElect": MARK}),
    ],
    "OK": [
        ("Quarter", 0, {"title": "withholding tax return"}, {"A": PEOPLE, "B": WAGES, "C": WITHHELD}),
    ],
    "OR": [
        ("OQ", 0, {"rates": ["US-OR-SUI"], "note": "Each program has a liability and deposits of its own: lines 3a, 3b, 8a, 8b, 20a, 20b and 30 are those recorded for each."}, {
            "1a": WAGES, "2a": WITHHELD, "3a": ("typed", PAID), "4a": due("[2a]", "[3a]"), "1b": "TAXABLE('US-OR-STT')", "2b": "TAX('US-OR-STT')", "3b": ("typed", "DEPOSITS('US-OR-STT')"), "4b": due("[2b]", "[3b]"),
            "5a": "TAXABLE('US-OR-TRIMET')", "6a": "COALESCE(RATE('US-OR-TRIMET'), 0) / 100", "7a": "FLOOR([5a] * [6a] * 100) / 100", "8a": "DEPOSITS('US-OR-TRIMET')", "9a": due("[7a]", "[8a]"),
            "5b": "TAXABLE('US-OR-LANE')", "6b": "COALESCE(RATE('US-OR-LANE'), 0) / 100", "7b": "FLOOR([5b] * [6b] * 100) / 100", "8b": "DEPOSITS('US-OR-LANE')", "9b": due("[7b]", "[8b]"), "10": "[4a] + [4b] + [9a] + [9b]",
            "11a-11c": many(("11a", "State tax withheld in the first month", month(1)), ("11b", "State tax withheld in the second month", month(2)), ("11c", "State tax withheld in the third month", month(3))), "11d": "[11a] + [11b] + [11c]",
            "12a-12c": many(*[(f"12{letter}", f"Workers covered for unemployment insurance, month {n}", workers(n)) for n, letter in enumerate("abc", 1)]), "12d": "[12a] + [12b] + [12c]",
            "13a": UI_WAGES, "14a": "[13a] - [15a]", "15a": UI_TAXABLE, "16a": "COALESCE(RATE('US-OR-SUI'), 0) / 100", "19a": "ROUND([15a] * [16a], 2)", "20a": ("typed", UI_PAID), "21a": TYPED, "22a": "GREATEST(0, [19a] - [20a] + [21a])",
            "13b": "SUBJECT('US-OR-PFML-EE')", "14b": "[13b] - [15b]", "15b": "TAXABLE('US-OR-PFML-EE')", "16b": "(COALESCE(RULE('US-OR-PFML-EE', 'Rate'), 0) + COALESCE(RULE('US-OR-PFML-ER', 'Rate'), 0)) / 100", "17": "TAX('US-OR-PFML-ER')", "18": "ROUND([15b] * [16b] * 0.6, 2)", "19b": "[17] + [18]", "20b": ("typed", "DEPOSITS('US-OR-PFML')"), "21b": TYPED, "22b": "GREATEST(0, [19b] - [20b] + [21b])",
            "23": TYPED, "24": TYPED, "25": out("the state works it out: it is never added to the tax"), "26": out("the state works it out with line 25"), "27": "FLOOR(HOURSWORKED('US-OR-WBF-*'))", "28": "COALESCE(RULE('US-OR-WBF-EE', 'HourlyAmount'), 0) + COALESCE(RULE('US-OR-WBF-ER', 'HourlyAmount'), 0)", "29": "FLOOR([27] * [28] * 100) / 100", "30": ("typed", "DEPOSITS('US-OR-WBF')"), "31": due("[29]", "[30]"), "32": "[10] + [22a] + [22b] + [31]"}),
    ],
    "PA": [
        ("W3", 0, {}, {"Period Withholding 1 to 27": out("the tax of each pay period: the employer's tax liabilities have it"), "Compensation": WAGES, "Withholding Tax": ("as", "WithholdingTax", WITHHELD), "Deposits": PAID, "Payment": due("[WithholdingTax]", "[Deposits]")}),
        ("REV1667", 1, {}, {"1a": PEOPLE, "1b": TYPED, "2": WAGES, "3": WITHHELD, "Part II, 1st to 4th Quarter": many(
            *[(f"Q{n}.wages", f"Wages paid subject to PA withholding, quarter {n}", quarter_wages(n)) for n in range(1, 5)], *[(f"Q{n}.tax", f"PA tax withheld, quarter {n}", quarter(n)) for n in range(1, 5)]),
            "Part II, TOTAL": many(("Total.wages", "Total wages", "[Q1.wages] + [Q2.wages] + [Q3.wages] + [Q4.wages]"), ("Total.tax", "Total PA tax withheld", "[Q1.tax] + [Q2.tax] + [Q3.tax] + [Q4.tax]"))}),
        ("UC2", 2, {"rates": ["US-PA-SUI"]}, {"1": many(*[(f"1.{n}", f"Number of workers, month {n}", workers(n)) for n in (1, 2, 3)]), "2": UI_WAGES, "3": "ROUND([2] * COALESCE(RATE('US-PA-SUI-EE'), 0) / 100, 2)", "4": UI_TAXABLE, "5": tax_at("4", "US-PA-SUI"), "6": "[3] + [5]", "7": TYPED, "8": TYPED, "9": "[6] + [7] + [8]", "10": MARK, "11": MARK, "12": MARK}),
    ],
    "RI": [
        ("941", 0, {}, {"Table": many(*[(f"Month.{n}", f"Tax withheld in month {n} of the quarter", month(n)) for n in (1, 2, 3)]), "1": "[Month.1] + [Month.2] + [Month.3]", "2": PAID, "3": "[1] - [2]", "4": PEOPLE, "5": WAGES}),
        ("W3", 2, {}, {"1": MARK, "2": MARK, "3": MARK, "4": MARK, "5": many(*[(f"Q{n}", f"Tax withheld in quarter {n}", quarter(n)) for n in range(1, 5)]), "6": "[Q1] + [Q2] + [Q3] + [Q4]", "7": PAID, "8": "[6] - [7]", "9": WAGES, "10": PEOPLE, "11": MARK}),
    ],
    "SC": [
        ("WH1605", 0, {"note": "For the first three quarters only: the fourth quarter goes on Form WH-1606.", "checks": [("FILINGQUARTER() < 4", "Form WH-1605 is never used for the fourth quarter: file Form WH-1606.")]}, {"1": WITHHELD, "2": PAID, "3": due("[2]", "[1]"), "4": due("[1]", "[2]"), "5": TYPED, "6": "[4] + [5]"}),
        ("WH1606", 1, {}, {"1": quarter(4), "2": paid_in(10, 11, 12), "3": due("[2]", "[1]"), "4": due("[1]", "[2]"), "5": TYPED, "6": "[4] + [5]", "7": many(*[(f"7.{n}", f"South Carolina tax withheld in quarter {n}", quarter(n)) for n in range(1, 5)], ("7", "South Carolina tax withheld by quarter, total", "[7.1] + [7.2] + [7.3] + [7.4]")), "8": WITHHELD, "9": WAGES, "10": PEOPLE}),
    ],
    "SD": [
        ("21", 0, {"rates": ["US-SD-SUI"]}, {"1": workers_by_month("1"), "2": MARK, "3": UI_WAGES, "4": "[3] - [5]", "5": UI_TAXABLE, "6": tax_at("5", "US-SD-SUI"), "7": tax_at("5", "US-SD-ADMFEE"), "8": tax_at("5", "US-SD-INVFEE"), "9": "[6] + [7] + [8]", "10": TYPED, "11": TYPED, "12": TYPED, "13": TYPED, "14": "[9] + [10] + [11] + [12] + [13]", "15": MARK, **{str(n): PERSON for n in range(16, 24)}}),
    ],
    "UT": [
        ("33H", 0, {"rates": ["US-UT-SUI"]}, {"Employees": workers_by_month("Employees", "Employees"), "Wage list": PERSON, "1": UI_WAGES, "2": "[1] - [3]", "3": UI_TAXABLE, "4": "COALESCE(RATE('US-UT-SUI'), 0)", "5": tax_at("3", "US-UT-SUI"), "6": TYPED, "7": TYPED, "8": "[5] + [6] + [7]"}),
    ],
    "VA": [
        ("VA5", 0, {"note": "For employers who file by the quarter. A monthly filer sends the same lines for each month."}, {"1": WITHHELD, "2": TYPED, "3": "[1] + [2]", "4": TYPED, "5": TYPED, "6": "[3] + [4] + [5]"}),
        ("VA16", 2, {}, {"1": WITHHELD, "2": TYPED, "3": "[1] + [2]", "4": PAID, "5": "[3] - [4]", "6": TYPED, "7": TYPED, "8": TYPED, "9": "[5] + [6] + [7] + [8]"}),
        ("VA6", 3, {"note": "Lines 1 to 12 are what was paid for each month, by the lines the employer's filing frequency uses: line 13 is every payment of the year."}, {"1-12": out("the payments of each month: the employer's deposits list them"), "13": PAID, "14": WITHHELD, "15": due("[14]", "[13]"), "16": PEOPLE}),
    ],
    "VT": [
        ("WHT434", 0, {}, {"A": MARK, "B": TYPED, "C": TYPED, "1": PEOPLE, "2": WAGES, "3": WITHHELD, "4": TYPED, "5": TYPED, "6": TYPED, "7": "[3] + [6]"}),
        ("WHT436", 1, {"note": "Line A counts the people paid in the quarter: the form asks for those employed on its last day. Work out line 12 on Form HC-1 and type it."}, {"A": ("typed", "RECIPIENTS()"), "1": WAGES, "2": WITHHELD, "3": TYPED, "4": TYPED, "5": "[2] + [4]", "6": MARK, "7": "TAXABLE('US-VT-CCC-ER')", "8": "ROUND([7] * (COALESCE(RULE('US-VT-CCC-EE', 'Rate'), 0) + COALESCE(RULE('US-VT-CCC-ER', 'Rate'), 0)) / 100, 2)", "9": "TAX('US-VT-CCC-EE')", "10": MARK, "11": TYPED, "12": TYPED, "13": "[5] + [8] + [12]", "14": PAID, "15": due("[14]", "[13]"), "16": due("[13]", "[14]")}),
        ("C101", 3, {"rates": ["US-VT-SUI"]}, {**{str(n): PERSON for n in range(1, 8)}, "8": workers_by_month("8", "Workers"), "9": MARK, "10": UI_WAGES, "11": "[10] - [12]", "12": UI_TAXABLE, "13": tax_at("12", "US-VT-SUI"), "14": TYPED, "15": due("[13]", "[14]")}),
    ],
    "WV": [
        ("IT101Q", 0, {}, {"1": PEOPLE, "2": WAGES, "3": WITHHELD, "4": month(1), "5": month(2), "6": month(3), "7": "[4] + [5] + [6]", "8": PAID, "9": due("[7]", "[8]"), "10": due("[8]", "[7]")}),
        ("IT103", 1, {}, {"First to fourth quarter": many(*[(f"Q{n}", f"Tax of quarter {n}", f"ROUND({quarter(n)}, 0)") for n in range(1, 5)]), "A": "[Q1] + [Q2] + [Q3] + [Q4]", "Number of W-2": ("as", "Statements", PEOPLE), "Number of 1099": ("as", "Contractors", TYPED), "B": WITHHELD}),
    ],
}

# Figures the lines read that no tax rule holds, from the document the return's fixture names.
VALUES = {("PA", "UC2"): [{"Name": "CreditWeekWages", "Year": 2026, "Amount": 116}]}


# Lines whose text in the document holds a figure of one year only.
LABELS = {("IL", "UI340", "3"): "Less wages in excess of the year's wage base per covered worker"}


# Lines that count something and that the formula doesn't show as a count, because a person types them or it rounds hours.
COUNTS = {
    ("ID", "967"): {"9"}, ("IL", "IL941"): {"A1", "A2"}, ("KY", "K3"): {"K3.a"}, ("MT", "MW3"): {"2"}, ("NM", "TRD41431"): {"4"}, ("OR", "OQ"): {"23", "24", "27"},
    ("PA", "REV1667"): {"1b"}, ("VT", "WHT434"): {"4"}, ("WV", "IT103"): {"Contractors"},
}


def field(number, label, what, state, whole):
    """Gets a line of the form."""
    typed = what == TYPED or isinstance(what, tuple)
    formula = "" if what == TYPED else what[1] if isinstance(what, tuple) else what
    formula = formula.replace("{0}", f"US-{state}")

    # The amounts are rounded to whole dollars where the form asks for it: those read from the records, so the sums agree.
    if whole and "'" in formula and not formula.startswith("PEOPLE"):
        formula = f"ROUND({formula}, 0)"

    return {"Number": number, "Label": f"{number} {label}", "Level": "Filing", "Formula": formula, "AddToFiling": False, "AcceptsReportedAmounts": False, "Print": "Never", "CanBeCorrected": typed}


def fields(state, name, lines, spec, whole):
    """Gets the lines of the form, in the document's order."""
    numbers = [line["number"] for line in lines] or [""]
    unknown = set(spec) - set(numbers)
    missing = [number for number in numbers if number not in spec]

    if unknown or missing:
        raise SystemExit(f"{state} {name}: not in the document {sorted(unknown)}; not mapped {missing}")

    labels = {line["number"]: LABELS.get((state, name, line["number"]), line["label"]) for line in lines}
    result = []

    for number in numbers:
        what = spec[number]
        kind = what[0] if isinstance(what, tuple) else None

        if kind == "out":
            continue

        if kind == "many":
            result.extend(field(*line, state, whole) for line in what[1])
        elif kind == "as":
            result.append(field(what[1], labels[number], what[2], state, whole))
        else:
            result.append(field(number, labels[number], what, state, whole))

    return result


def sentence(text):
    """Ends a text with a period."""
    text = text.strip()

    return text if text.endswith((".", "!", "?")) else text + "."


# A due date these rules name is the last day of the month after the period: what the site takes when a form names none.
LAST_DAY = re.compile(r"last day of (?:the month (?:after|following)|that month|the following month|January|April)|January 31|April 30")

# The documents of these returns print no due date.
NO_PRINTED_DATE = re.compile(r"no printed rule|not printed on the return|Not printed on the form|A field of the form")

MONTH_AFTER = re.compile(r"(\d+)(?:st|nd|rd|th) day of the month after the quarter|^April (\d+), July (?!31)")
FEBRUARY = re.compile(r"no later than February (\d+)")


# Who files a return, when the state has another one for the other employers: "whoFiles" in the facts of the returns. An
# employer's deposit schedule says which of them it files.
SCHEDULES = ("Monthly", "SemiWeekly", "Quarterly", "QuarterlyMidMonth", "TwiceMonthly", "FourTimesMonthly", "EighthMonthly", "Weekly", "EarlyMonthly", "WithinThreeDays", "WithinFiveDays", "Federal", "Annual")
YEARLY = ("Annual",)
SEMI_WEEKLY = ("SemiWeekly", "WithinThreeDays", "Federal")
FILED_BY = {
    ("DC", "FR900Q"): [name for name in SCHEDULES if name not in YEARLY],
    ("DC", "FR900A"): list(YEARLY),
    ("MN", "Quarter"): [name for name in SCHEDULES if name not in YEARLY],
    ("MN", "Year"): list(YEARLY),
    ("VA", "VA5"): [name for name in SCHEDULES if name not in SEMI_WEEKLY],
    ("VA", "VA16"): list(SEMI_WEEKLY),
}
# The fourth quarter of South Carolina's is on the yearly return.
QUARTERS = {("SC", "WH1605"): [1, 2, 3]}


def filed_by(state, name):
    """Gets the employers and the quarters a return is for, when it isn't for all."""
    settings = {}
    if schedules := FILED_BY.get((state, name)):
        settings["DepositSchedules"] = schedules
    if quarters := QUARTERS.get((state, name)):
        settings["Quarters"] = quarters
    return settings


def due_date(state, name, rule):
    """Gets the due day of a return when it isn't the last day of the month after the period."""
    if found := FEBRUARY.search(rule):
        return {"DueMonths": 2, "DueDay": int(found[1])}

    if found := MONTH_AFTER.search(rule):
        return {"DueMonths": 1, "DueDay": int(found[1] or found[2])}

    if LAST_DAY.search(rule) or NO_PRINTED_DATE.search(rule):
        return {}

    raise SystemExit(f"{state} {name}: the due date isn't understood: {rule}")


def form(state, name, index, options, spec):
    """Gets a return as a tax form."""
    fixture = json.loads((FIXTURES / f"US-{state}" / "returns.json").read_text(encoding="utf-8"))
    source = fixture["returns"][index]
    document = next(item for item in fixture["sources"] if item["id"] == source["cites"][0]["source"])
    yearly = source["period"].startswith(("yearly", "fourth quarter and year", "last period of the year"))
    number = f"Form {source['form']}" if source["form"] else options["title"]
    instructions = [f"Due: {sentence(source['dueDate']['rule'])}"]

    if source.get("electronic"):
        instructions.append(f"Electronic filing: {sentence(source['electronic'])}")

    if options.get("note"):
        instructions.append(options["note"])

    built = fields(state, name, source["lines"], spec, options.get("whole", False))
    typed = [item["Number"] for item in built if item["CanBeCorrected"]]
    counts = COUNTS.get((state, name), set())

    if missing := counts - {item["Number"] for item in built}:
        raise SystemExit(f"US-{state}-{name} has no line {', '.join(sorted(missing))} to count.")

    for item in built:
        if item["Number"] in counts:
            item["IsCount"] = True

    if typed:
        instructions.append(f"Type these lines when they apply, because the records can't tell them: {', '.join(typed)}.")

    checks = [{"Condition": condition, "Note": note, "PerRecipient": False, "Field": None} for condition, note in options.get("checks", [])]
    checks += [{"Condition": f"NOT ISNULL(RATE('{code}'))", "Note": f"The employer has no rate for {code} on the last day of the period: add it on the employer before filing.", "PerRecipient": False, "Field": None} for code in options.get("rates", [])]

    return {
        "Name": f"US-{state}-{name}",
        "DisplayName": f"{STATES[state]} {number} ({'year' if yearly else 'quarter'})",
        "Description": f"{sentence(source['title'])} Lines from: {document['agency']}, {document['title']}" + (f", {document['edition']}" if document.get("edition") else "") + ".",
        "Source": "Payroll",
        "Jurisdiction": f"US-{state}",
        "Period": "Year" if yearly else "Quarter",
        "HasRecipientStatements": False,
        "StatementPerJurisdiction": False,
        "RecipientCondition": None,
        "MissingTaxIdNote": None,
        "Enabled": True,
        "Values": VALUES.get((state, name), []),
        "FilingInstructions": " ".join(instructions),
        "FilingUrl": document["url"],
        "Checks": checks,
        "Fields": built,
        "Statement": {},
        "Properties": {"PayrollTaxFormSettings": {"Workers": "Employees", "PeopleJurisdiction": f"US-{state}", "ListJurisdictionAmounts": False, "PayCodeFieldPrefix": None, **due_date(state, name, source["dueDate"]["rule"]), **filed_by(state, name)}},
    }


def recipe(state, returns):
    """Gets a state's recipe."""
    name = STATES[state]

    return {
        "name": f"PayrollTaxFormsUS{state}",
        "displayName": f"Payroll tax forms: {name}",
        "description": f"Adds the payroll returns of {name} to the tax forms, with each line's formula. Compare them with the agency's current form before filing.",
        "author": "CrestApps",
        "website": "https://crestapps.com",
        "version": "1.0.0",
        "issetuprecipe": False,
        "categories": ["payroll"],
        "tags": ["payroll", "taxes"],
        "steps": [{"name": "Feature", "enable": ["CrestApps.OrchardCore.Taxation.TaxForms", "CrestApps.OrchardCore.Payroll.UnitedStates"]}, {"name": "TaxForms", "Forms": [form(state, *item) for item in returns]}],
    }


def main():
    """Writes the recipes, or checks them."""
    built = {RECIPES / f"payroll-tax-forms-us-{state.lower()}.recipe.json": json.dumps(recipe(state, returns), ensure_ascii=False, indent=2) + "\n" for state, returns in RETURNS.items()}
    stale = [path for path in RECIPES.glob("payroll-tax-forms-us-??.recipe.json") if path not in built]

    if "--check" in sys.argv:
        old = [path.name for path, text in built.items() if not path.exists() or path.read_text(encoding="utf-8") != text] + [path.name for path in stale]

        if old:
            raise SystemExit(f"{', '.join(old)} out of date: run python3 utilities/payroll-tax/build_state_returns.py")

        return

    for path in stale:
        path.unlink()

    for path, text in built.items():
        path.write_text(text, encoding="utf-8")


if __name__ == "__main__":
    main()
