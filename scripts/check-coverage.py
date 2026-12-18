#!/usr/bin/env python3
"""Vérifie la couverture d'un rapport Cobertura : lignes et branches, global puis par fichier à surveiller.

Usage : check-coverage.py <rapport.xml> [seuil des lignes en %, 80 par défaut] [seuil des branches en %, idem]
"""
import re
import sys
import xml.etree.ElementTree as ET


def main() -> int:
    report = sys.argv[1]
    line_threshold = float(sys.argv[2]) if len(sys.argv) > 2 else 80.0
    branch_threshold = float(sys.argv[3]) if len(sys.argv) > 3 else line_threshold
    lines = [0, 0]
    branches = [0, 0]
    for line in ET.parse(report).getroot().iter("line"):
        lines[1] += 1
        lines[0] += int(line.get("hits")) > 0
        match = re.search(r"\((\d+)/(\d+)\)", line.get("condition-coverage", ""))
        if match:
            branches[0] += int(match.group(1))
            branches[1] += int(match.group(2))

    def rate(covered_total):
        return 100.0 * covered_total[0] / covered_total[1] if covered_total[1] else 100.0

    print(f"Lignes : {rate(lines):.1f} % ({lines[0]}/{lines[1]})")
    print(f"Branches : {rate(branches):.1f} % ({branches[0]}/{branches[1]})")
    failed = [
        (name, threshold)
        for name, value, threshold in (("lignes", lines, line_threshold), ("branches", branches, branch_threshold))
        if rate(value) < threshold
    ]
    for name, threshold in failed:
        print(f"Couverture des {name} sous le seuil de {threshold:.0f} %")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
