"""Builds src/WiReWrap.Core/Data/games.json from the two public game lists.

    python tools/build_gamedb.py            (downloads both pages)
    python tools/build_gamedb.py DIR        (uses DIR/vogons.json and DIR/fandom.json)

Sources: "List of games with EAX support" on vogonswiki.com (no licence stated; only facts are taken) and
list.fandom.com (CC BY-SA). The hints on single games are our own, see notes.json.
"""
import json, re, sys, unicodedata, urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
QUERY = "api.php?action=parse&page=List_of_games_with_EAX_support&prop=wikitext&format=json"
SITES = {"vogons": "https://www.vogonswiki.com/", "fandom": "https://list.fandom.com/"}


def load(site):
    if len(sys.argv) > 1:
        raw = Path(sys.argv[1], site + ".json").read_text(encoding="utf-8")
    else:
        req = urllib.request.Request(SITES[site] + QUERY, headers={"User-Agent": "WiReWrap-gamedb"})
        raw = urllib.request.urlopen(req, timeout=60).read().decode("utf-8")
    return json.loads(raw)["parse"]["wikitext"]["*"]


def plain(s):
    s = re.sub(r"\[\[(?:[^\]|]*\|)?([^\]]*)\]\]", r"\1", s)
    s = re.sub(r"\[https?://\S+\s*([^\]]*)\]", r"\1", s)
    s = re.sub(r"<[^>]*>", " ", s).replace("'''", "").replace("''", "")
    return re.sub(r"\s+", " ", s).strip()


def key(s):
    s = unicodedata.normalize("NFKD", s)
    s = "".join(c for c in s if not unicodedata.combining(c)).lower()
    s = re.sub(r"\(.*?\)", " ", s.replace("'", "").replace("’", ""))
    words = re.sub(r"[^a-z0-9]+", " ", s).split()
    roman = {"ii": "2", "iii": "3", "iv": "4", "v": "5", "vi": "6", "vii": "7", "viii": "8", "ix": "9"}
    return "".join(roman.get(w, w) for w in words if w not in ("the", "and", "of", "a"))


def rows(text):
    text = re.sub(r"<ref[^>/]*/>", "", text)
    text = re.sub(r"<ref.*?</ref>", "", text, flags=re.S)
    table = text[text.index("{|"):text.index("\n|}")]
    for row in table.split("\n|-")[1:]:
        row = row.strip()
        if not row.startswith("|"):
            continue
        # a "|" inside [[a|b]] is not a cell border: borders start a line
        yield [plain(c) for c in re.split(r"\n\s*\|", row[1:])]


games = {}
for site in ("vogons", "fandom"):
    for cells in rows(load(site)):
        cells += [""] * (7 - len(cells))
        name = cells[0].split("|")[-1].strip()
        if not name:
            continue
        eax = [i for i in range(1, 6) if cells[i].lower().startswith("x")]
        note = cells[6]
        year = re.search(r"\((\d{4})\)", name)
        name = re.sub(r"\s*\((?:\d{4}|.*video game)\)", "", name).strip()
        if re.search(r"[a-z]\.$", name):
            name = name[:-1]
        k = key(name) + (year.group(1) if year and name == "Prince of Persia" else "")
        g = games.get(k)
        if g is None:
            if site == "fandom" and not name[0].isalnum():
                continue
            g = games[k] = {"name": name, "eax": [], "api": None, "note": ""}
        g["eax"] = sorted(set(g["eax"]) | set(eax))
        if site == "vogons":
            low = note.lower()
            if "openal" in low:
                g["api"] = "openal"
            elif "eax unified" in low:
                g["api"] = "dsound"

aliases = json.loads((ROOT / "tools/aliases.json").read_text(encoding="utf-8"))
for name, extra in aliases.items():
    g = games.get(key(name))
    if g is None:
        print("alias without a game:", name)
        continue
    g["aliases"] = extra

# hints in our own words: neither the wikis' texts nor their layout are taken over
for name, note in json.loads((ROOT / "tools/notes.json").read_text(encoding="utf-8")).items():
    g = games.get(key(name))
    if g is None:
        print("note without a game:", name)
        continue
    g["note"] = note

# a later game for 64-bit Windows only has the same name
for name in "Prey", "Star Wars Battlefront 2", "Star Wars: Battlefront":
    games[key(name)]["x86"] = True

# its maker has taken EAX out of the version that GOG sells
games[key("SpellForce 2: Shadow Wars")]["gogWithoutEax"] = True

out = sorted(games.values(), key=lambda g: g["name"].lower())
for g in out:
    for k in [k for k, v in g.items() if v in (None, "", False, [])]:
        del g[k]
target = ROOT / "src/WiReWrap.Core/Data/games.json"
target.write_text("[\n" + ",\n".join(json.dumps(g, ensure_ascii=False) for g in out) + "\n]\n", encoding="utf-8", newline="\n")
print(len(out), "games")
