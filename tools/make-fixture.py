# usage: python -I tools/make-fixture.py <pc-catalog.json> <out.json>
# Cuts the 11 MB RecompLauncher catalog down to the apps the parser tests rely on.
import json
import sys

KEEP = [
    "zelda64recomp", "2ship2harkinian", "ghostship", "super-mario-64-recomp", "sm64coopdx",
    "sm64coopdx-2", "skate3recomp", "opentricky", "gen1recomp", "athelas", "projectcane", "dbz1",
    "crashott-pc", "xerenge", "rerac-launcher", "razdor",
    # tolerance cases: assets as an empty list, launcher start.program as a bare string
    "brawl",
]

BARE_APP = {
    "id": "bare-app",
    "name": "Bare App",
    "game": "Bare Game",
    "origin": "n64",
    "repo": "example/bare-app",
    "systems": ["windows"],
    "assets": {"windows": "bare-*.zip"},
}


def main(src, out):
    with open(src, encoding="utf-8") as f:
        cat = json.load(f)

    apps = [a for a in cat["apps"] if a["id"] in KEEP]
    # a launcher manifest whose start.program is a bare string
    string_program = next(
        a for a in cat["apps"]
        if isinstance((a.get("launcher") or {}).get("start", {}).get("program"), str)
    )
    if string_program not in apps:
        apps.append(string_program)
    kept = {a["id"] for a in apps}
    apps.append(BARE_APP)
    kept.add(BARE_APP["id"])

    titles = [
        t for t in cat["titles"]
        if set(t.get("pc") or []) & kept or t.get("pick", "").replace("pc:", "", 1) in kept
    ]
    replaced = {k: v for k, v in cat["replaced"].items() if v in kept}

    sample = {
        "catalogVersion": cat["catalogVersion"],
        "platform": cat.get("platform"),
        "updated": cat.get("updated"),
        "apps": apps,
        "origins": cat["origins"],
        "titles": titles,
        "replaced": replaced,
    }
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(sample, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("apps", len(apps), "titles", len(titles), "replaced", len(replaced),
          "missing", sorted(set(KEEP) - {a["id"] for a in apps}))


main(sys.argv[1], sys.argv[2])
