#!/usr/bin/env python3
"""Packs the cells read from an agency's withholding tables into one file for each edition.

    python3 utilities/payroll-tax/pack_cells.py tests/fixtures/tax/US-VA/2027

Input: any number of <name>.csv files in the folder with the columns page,period,status,from,to,allowances,amount, one
cell a line, as an extraction writes them. Output: cells.csv, where a line "#period,status,<allowances>..." starts a
table and each line after it is "page,from,to,<amount>...", an empty amount being a cell the document leaves blank. The
input files are removed after the packed file was read back and holds the same cells.
"""
import collections
import csv
import pathlib
import sys

HEADER = ["page", "period", "status", "from", "to", "allowances", "amount"]


def read(path):
    with open(path, newline="") as file:
        rows = csv.reader(file)
        columns = next(rows, None) or []
        # The columns may come in another order, and a table without allowances may leave that one out.
        if not {"period", "from", "to", "amount"} <= set(columns):
            return None
        cells = []
        for row in rows:
            cell = [row[columns.index(name)] if name in columns else "" for name in HEADER]
            # The federal tables: with the box of step 2 ticked, and the ones for a form of 2019 or earlier.
            if "step2" in columns:
                cell[2] += {"true": ".Step2", "": ".2019"}.get(row[columns.index("step2")], "")
            cells.append(cell)
        return cells


def unpack(path):
    cells, header = [], None
    with open(path, newline="") as file:
        for row in csv.reader(file):
            if row[0].startswith("#"):
                header = [row[0][1:], *row[1:]]
                continue
            for allowances, amount in zip(header[2:], row[3:]):
                if amount != "":
                    cells.append([row[0], header[0], header[1], row[1], row[2], allowances, amount])
    return cells


def pack(folder):
    sources = {path: rows for path in sorted(folder.glob("*.csv")) if path.name != "cells.csv" and (rows := read(path)) is not None}
    if not sources:
        return 0
    # Files that call their rows the same (one table for each county rate) are told apart by the file's name.
    names = collections.Counter(name for rows in sources.values() for name in {(row[1], row[2]) for row in rows})
    for path, rows in sources.items():
        for row in rows:
            if names[row[1], row[2]] > 1:
                row[2] = path.stem.replace(row[1] + "-", "").strip("-")
    tables = collections.OrderedDict()
    for rows in sources.values():
        for page, period, status, start, end, allowances, amount in rows:
            table = tables.setdefault((period, status), collections.OrderedDict())
            table.setdefault((page, start, end), {})[allowances] = amount
    target = folder / "cells.csv"
    with open(target, "w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        for (period, status), lines in tables.items():
            columns = sorted({name for line in lines.values() for name in line}, key=lambda name: float(name or 0))
            writer.writerow(["#" + period, status, *columns])
            for (page, start, end), amounts in lines.items():
                writer.writerow([page, start, end, *(amounts.get(name, "") for name in columns)])
    before = sorted(row for rows in sources.values() for row in rows if row[6] != "")
    if sorted(unpack(target)) != before:
        sys.exit(f"{folder}: the packed cells differ, nothing was removed")
    for path in sources:
        path.unlink()
    return len(before)


if __name__ == "__main__":
    for argument in sys.argv[1:]:
        print(argument, pack(pathlib.Path(argument)))
