#!/usr/bin/env python3
"""Gathers the documents every figure was read from into one register.

    python3 utilities/payroll-tax/build_source_register.py [--check]

Reads the "sources" of each file under tests/fixtures/tax and writes tests/fixtures/tax/sources.json: one entry for each
document with its agency, title, edition, address, SHA-256, day it was fetched, pages and the jurisdictions that use it.
It also writes the short list the product shows beside a rule (title, agency and address of the documents the shipped
rules name) to src/Core/CrestApps.OrchardCore.Taxation.Core/Resources/income-tax-sources.json. --check writes nothing and
fails when a file on disk isn't what would be written.
"""
import json
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
FIXTURES = ROOT / "tests" / "fixtures" / "tax"
REGISTER = FIXTURES / "sources.json"
SHOWN = ROOT / "src" / "Core" / "CrestApps.OrchardCore.Taxation.Core" / "Resources" / "income-tax-sources.json"
RECIPES = ROOT / "src" / "Modules" / "CrestApps.OrchardCore.Taxation" / "Recipes"
FIELDS = ("agency", "title", "edition", "url", "permanentUrl", "sha256", "fetched", "pages", "effectiveFrom", "effectiveTo", "note")


def register():
    entries = {}
    for path in sorted(FIXTURES.rglob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        listed = data.get("sources") if isinstance(data, dict) and path != REGISTER else None
        if not isinstance(listed, list):
            continue
        jurisdiction = path.relative_to(FIXTURES).parts[0]
        for source in listed:
            if not isinstance(source, dict):
                continue
            entry = {"id": source["id"], "jurisdictions": []}
            for field in FIELDS:
                value = source.get(field)
                if field == "agency":
                    value = value or source.get("publisher")
                if field == "edition":
                    value = value or source.get("taxYear")
                if value not in (None, ""):
                    entry[field] = value
            known = entries.setdefault(source["id"], entry)
            if known.get("sha256") != entry.get("sha256"):
                sys.exit(f"{source['id']} names two documents: {known.get('url')} and {entry.get('url')} ({path})")
            for field, value in entry.items():
                known.setdefault(field, value)
            if jurisdiction not in known["jurisdictions"]:
                known["jurisdictions"].append(jurisdiction)
    return [entries[key] for key in sorted(entries)]


def named():
    ids = set()
    for path in RECIPES.glob("income-tax-*.recipe.json"):
        for step in json.loads(path.read_text(encoding="utf-8-sig"))["steps"]:
            ids.update(rule["SourceId"] for rule in step.get("Rules", []) if rule.get("SourceId"))
    for path in RECIPES.glob("payroll-tax-*.recipe.json"):
        for step in json.loads(path.read_text(encoding="utf-8-sig"))["steps"]:
            ids.update(record["SourceId"] for records in step.values() if isinstance(records, list) for record in records if isinstance(record, dict) and record.get("SourceId"))
    return ids


def main():
    entries = register()
    ids = named()
    missing = ids - {entry["id"] for entry in entries}
    if missing:
        sys.exit("The recipes name sources that aren't in the register: " + ", ".join(sorted(missing)))
    shown = [{"id": entry["id"], "agency": entry.get("agency"), "title": entry.get("title"), "edition": None if entry.get("edition") is None else str(entry["edition"]), "url": entry.get("url")} for entry in entries if entry["id"] in ids]
    changed = []
    for path, data in ((REGISTER, {"sources": entries}), (SHOWN, shown)):
        text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
        if path.exists() and path.read_text(encoding="utf-8") == text:
            continue
        changed.append(str(path.relative_to(ROOT)))
        if "--check" not in sys.argv:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8")
    print(f"{len(entries)} sources, {len(shown)} named by shipped rules")
    if "--check" in sys.argv and changed:
        sys.exit("Run utilities/payroll-tax/build_source_register.py: " + ", ".join(changed))


if __name__ == "__main__":
    main()
