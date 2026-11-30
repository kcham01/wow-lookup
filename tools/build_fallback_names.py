#!/usr/bin/env python3
"""Build the fallback name list the app uses when ForeverDB refers to something without naming it.

ForeverDB's addon asks the game for item and NPC names while you play, so its files leave many out
(raid loot, for example). QuestieDB (https://github.com/Questie/QuestieDB, GPL-3.0) has them.
This reads QuestieDB's Classic and Forever item, NPC and object tables and writes one gzip'd file:

    <kind>\t<id>\t<name>      kind: i item, n npc, o object

Forever names win over Classic names. Items also get their kind from the same tables:

    ic\t<item>\t<class>:<subclass>:<required level>

(Quest rewards are not taken from here: Forever changed many, and ForeverDB's quest guide has Forever's own.)
 Season of Discovery's names (QuestieDB's src/corrections/Sod
base tables) are written separately, as si / sn / so, because the app only uses them for things that
are still Season of Discovery leftovers in Forever's files. Usage:

    python3 tools/build_fallback_names.py /path/to/QuestieDB src/WowLookup.Core/Data/FallbackNames.tsv.gz
"""
import gzip
import re
import unicodedata
import subprocess
import sys
from pathlib import Path

# Names are quoted with ' in the item and NPC tables and with " in the object table.
ROW = re.compile(r"""^\[(\d+)\] = \{(?:'((?:[^'\\]|\\.)*)'|"((?:[^"\\]|\\.)*)")""", re.M)


def read(path: Path) -> dict[int, str]:
    text = path.read_text(encoding="utf-8")
    names = {}
    for match in ROW.finditer(text):
        raw = match.group(2) if match.group(2) is not None else match.group(3)
        name = re.sub(r"\\(.)", r"\1", raw).strip()
        if name:
            names[int(match.group(1))] = name
    return names


# QuestieDB's hand-written Forever fixes name new NPCs and objects in comments, with a Wowhead link:
#   [250618] = { -- Skeleton : https://wowhead.com/forever/npc=250618/skeleton
# A name is only taken when the link's ID matches and the link's page name agrees with it.
COMMENT = re.compile(
    r"\[(\d+)\]\s*=\s*\{\s*--\s*([^:\n]+?)\s*:\s*https?://(?:www\.)?wowhead\.com/forever/(npc|object|item)=(\d+)/([a-z0-9-]+)\s*$",
    re.M,
)


def slug(name: str) -> str:
    plain = unicodedata.normalize("NFKD", name).encode("ascii", "ignore").decode().lower()
    plain = plain.replace("'", "")
    return re.sub(r"[^a-z0-9]+", "-", plain).strip("-")


def read_comments(questie: Path) -> dict[str, dict[int, str]]:
    found: dict[str, dict[int, str]] = {"npc": {}, "object": {}, "item": {}}
    for path in sorted((questie / "src" / "corrections" / "Forever").rglob("*.lua")):
        for m in COMMENT.finditer(path.read_text(encoding="utf-8")):
            id_, name, kind, link_id, link_slug = int(m.group(1)), m.group(2).strip(), m.group(3), int(m.group(4)), m.group(5)
            if id_ != link_id or slug(name) != link_slug:
                continue
            found[kind].setdefault(id_, name)
    return found


# Season of Discovery base tables:  [id] = {\n  [itemKeys.name] = "Name",
SOD_ROW = re.compile(r'^\s*\[(\d+)\] = \{\s*\[(?:item|npc|object)Keys\.name\] = "((?:[^"\\]|\\.)*)"', re.M)


def read_sod(path: Path) -> dict[int, str]:
    names = {}
    for match in SOD_ROW.finditer(path.read_text(encoding="utf-8")):
        name = re.sub(r"\\(.)", r"\1", match.group(2)).strip()
        if name:
            names[int(match.group(1))] = name
    return names


def split_fields(body: str) -> list[str]:
    """A Lua row's top-level fields: commas inside {...} or quotes don't split."""
    fields, depth, quote, start, i = [], 0, None, 0, 0
    while i < len(body):
        ch = body[i]
        if quote:
            if ch == "\\":
                i += 1
            elif ch == quote:
                quote = None
        elif ch in "'\"":
            quote = ch
        elif ch == "{":
            depth += 1
        elif ch == "}":
            depth -= 1
        elif ch == "," and depth == 0:
            fields.append(body[start:i].strip())
            start = i + 1
        i += 1
    fields.append(body[start:].strip())
    return fields


ITEM_ROW = re.compile(r"^\[(\d+)\] = \{(.*)\},?\s*$", re.M)


def read_item_kinds(path: Path) -> dict[int, str]:
    """item -> "class:subclass:required level" """
    extras = {}
    for match in ITEM_ROW.finditer(path.read_text(encoding="utf-8")):
        f = split_fields(match.group(2))
        def at(i):
            return f[i - 1] if len(f) >= i else "nil"
        def num(i):
            v = at(i)
            return v if re.fullmatch(r"-?\d+", v) else ""
        extras[int(match.group(1))] = f"{num(12)}:{num(13)}:{num(10)}"
    return extras


def main() -> None:
    questie = Path(sys.argv[1])
    out = Path(sys.argv[2])
    rows = []
    comments = read_comments(questie)
    for kind, stem, comment_kind, sod_stem in (("i", "Item", "item", "Items"), ("n", "Npc", "npc", "NPCs"), ("o", "Object", "object", "Objects")):
        names = read(questie / "data" / "Classic" / f"classic{stem}DB.lua")
        names.update(read(questie / "data" / "Forever" / f"forever{stem}DB.lua"))
        for id_, name in comments[comment_kind].items():
            names.setdefault(id_, name)
        for id_, name in sorted(names.items()):
            if "\t" in name or "\n" in name:
                continue
            rows.append(f"{kind}\t{id_}\t{name}")
        print(f"{stem}: {len(names)} names")
        sod = read_sod(questie / "src" / "corrections" / "Sod" / f"sodBase{sod_stem}.lua")
        for id_, name in sorted(sod.items()):
            if "\t" in name or "\n" in name:
                continue
            rows.append(f"s{kind}\t{id_}\t{name}")
        print(f"{stem} (Season of Discovery): {len(sod)} names")

    kinds = read_item_kinds(questie / "data" / "Classic" / "classicItemDB.lua")
    kinds.update(read_item_kinds(questie / "data" / "Forever" / "foreverItemDB.lua"))
    for id_, kind in sorted(kinds.items()):
        if kind != "::":
            rows.append(f"ic\t{id_}\t{kind}")
    print(f"Item kinds: {len(kinds)}")

    commit = subprocess.run(["git", "-C", str(questie), "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip()
    header = f"# QuestieDB {commit} (GPL-3.0, https://github.com/Questie/QuestieDB)\n"
    out.parent.mkdir(parents=True, exist_ok=True)
    with gzip.GzipFile(out, "wb", mtime=0) as f:
        f.write((header + "\n".join(rows) + "\n").encode("utf-8"))
    print(f"wrote {out} ({out.stat().st_size // 1024} KB)")


if __name__ == "__main__":
    main()
