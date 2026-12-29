#!/usr/bin/env python3
"""Writes LostAndFound/items.txt: the prefabs the game's mission components spawn or accept.

    gen-items.py <aa folder> [<aa folder> ...] <out file>

An aa folder is the game's addressables folder, the one with catalog.json: SharedAssets/aa
(1.1 and newer) or <name>_Data/StreamingAssets/aa (older). Give every build at once, newest
first: the file is their union, and a prefab's name comes from the first build that has it.

After a game update, run it on the new build and the older ones, diff, commit. Lines of
kind "hand" already in the out file are carried over. Ids in items-exclude.txt are left out, and
one that no build's scan returns is an error: the out file isn't written.
Kinds: spawn, a mission spawner makes it; deliver, a PlaceItemsAll or a delivery trigger accepts it.

Needs UnityPy (tested with 1.25.4). Reads the game files only. One process, on purpose:
a pool of UnityPy workers has frozen a desktop before.
"""
import base64
import json
import os
import struct
import sys

import UnityPy

EXCLUDE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LostAndFound", "items-exclude.txt")

# Component class -> (kind, how to get the AssetReferences out of its typetree).
COMPONENTS = {
    "MissionCommonComponentTriggerSpawnItems":
        ("spawn", lambda d: [x["prefab"] for x in d["spawnItemsDatas"]]),
    "MissionCommonComponentActionInteractSpawnItemMissionDialog":
        ("spawn", lambda d: [x["prefab"] for x in d["spawnItems"]]),
    "MissionCommonComponentPlaceItemsAll":
        ("deliver", lambda d: [g for x in d["placeItemsData"] for g in x["dynamicObjectPrefabs"]]),
    "MissionCommonComponentDynamicObjectTrigger":
        ("deliver", lambda d: [g for x in d["dynamicObjectDatas"] for g in x["dynamicObjectPrefabs"]]),
}


def normalize(guid):
    return guid.replace("-", "").strip().lower()


def read_catalog(path):
    """Addressables catalog.json: key -> (bundle file name, container key)."""
    with open(path, encoding="utf-8-sig") as f:
        c = json.load(f)
    kd = base64.b64decode(c["m_KeyDataString"])
    bd = base64.b64decode(c["m_BucketDataString"])
    ed = base64.b64decode(c["m_EntryDataString"])
    ids = c["m_InternalIds"]

    def i32(b, o):
        return struct.unpack_from("<i", b, o)[0]

    def key_at(o):
        t = kd[o]
        o += 1
        if t in (0, 1):
            length = i32(kd, o)
            return kd[o + 4:o + 4 + length].decode("ascii" if t == 0 else "utf-16-le", "replace")
        return None  # numbers and types: never looked up here

    buckets = []
    o = 4
    for _ in range(i32(bd, 0)):
        key_offset, count = i32(bd, o), i32(bd, o + 4)
        o += 8
        buckets.append((key_at(key_offset), [i32(bd, o + 4 * j) for j in range(count)]))
        o += 4 * count
    # internalId, provider, dependencyKey, depHash, data, primaryKey, resourceType
    entries = [struct.unpack_from("<7i", ed, 4 + 28 * j) for j in range(i32(ed, 0))]

    by_key = {}
    for key, found in buckets:
        if key is not None:
            by_key.setdefault(key, found)

    def locate(key):
        if key not in by_key:
            return None
        entry = entries[by_key[key][0]]
        if entry[2] < 0:
            return None
        bundle_entry = entries[buckets[entry[2]][1][0]]
        return os.path.basename(ids[bundle_entry[0]].replace("\\", "/")), ids[entry[0]]

    return locate


def serialized_files(path):
    env = UnityPy.load(path)
    for bundle in env.files.values():
        for name, sf in getattr(bundle, "files", {}).items():
            if hasattr(sf, "objects"):
                yield name, sf


def scan(folder):
    """One pass over every bundle: script class names, MonoBehaviours by script, asset containers."""
    scripts = {}     # (cab, path id) -> class name
    behaviours = []  # (bundle, cab, path id, script cab, script path id)
    containers = {}  # bundle -> {container key: (cab, path id)}
    bundles = sorted(f for f in os.listdir(folder) if f.endswith(".bundle"))
    for n, bundle in enumerate(bundles, 1):
        for cab, sf in serialized_files(os.path.join(folder, bundle)):
            externals = [x.path.split("/")[-1] for x in sf.externals]
            for path_id, obj in sf.objects.items():
                kind = obj.type.name
                if kind == "MonoScript":
                    name = obj.read_typetree(check_read=False)["m_ClassName"]
                    if name in COMPONENTS:
                        scripts[(cab, path_id)] = name
                elif kind == "MonoBehaviour":
                    # m_GameObject (12 bytes), m_Enabled (4 with padding), then m_Script.
                    file_id, script_id = struct.unpack_from("<iq", obj.get_raw_data(), 16)
                    if file_id == 0:
                        script_cab = cab
                    elif file_id - 1 < len(externals):
                        script_cab = externals[file_id - 1]
                    else:
                        continue
                    behaviours.append((bundle, cab, path_id, script_cab, script_id))
                elif kind == "AssetBundle":
                    for key, value in obj.read_typetree()["m_Container"]:
                        containers.setdefault(bundle, {}).setdefault(key, (cab, value["asset"]["m_PathID"]))
        if n % 500 == 0:
            print(f"  {n}/{len(bundles)} bundles", file=sys.stderr, flush=True)
    return scripts, behaviours, containers


def read_build(aa):
    """guid -> (set of kinds, prefab name or None) for one build."""
    locate = read_catalog(os.path.join(aa, "catalog.json"))
    folder = os.path.join(aa, "StandaloneWindows64")
    scripts, behaviours, containers = scan(folder)

    missing = set(COMPONENTS) - set(scripts.values())
    if missing:
        sys.exit(f"{aa}: no script for {', '.join(sorted(missing))}")

    wanted = {}  # bundle -> [(cab, path id, class name)]
    for bundle, cab, path_id, script_cab, script_id in behaviours:
        name = scripts.get((script_cab, script_id))
        if name:
            wanted.setdefault(bundle, []).append((cab, path_id, name))

    kinds = {}
    components = dict.fromkeys(COMPONENTS, 0)
    for bundle, found in sorted(wanted.items()):
        files = dict(serialized_files(os.path.join(folder, bundle)))
        for cab, path_id, name in found:
            kind, references = COMPONENTS[name]
            components[name] += 1
            for reference in references(files[cab].objects[path_id].read_typetree()):
                guid = normalize(reference["m_AssetGUID"])
                if guid:
                    kinds.setdefault(guid, set()).add(kind)

    names = {}
    located = {}  # bundle -> [(guid, container key)]
    for guid in kinds:
        where = locate(guid)
        if where:
            located.setdefault(where[0], []).append((guid, where[1]))
    for bundle, found in sorted(located.items()):
        files = dict(serialized_files(os.path.join(folder, bundle)))
        for guid, key in found:
            if key in containers.get(bundle, {}):
                cab, path_id = containers[bundle][key]
                names[guid] = files[cab].objects[path_id].read_typetree()["m_Name"]

    for name, count in components.items():
        print(f"  {count:4d} {name}")
    return {guid: (kinds[guid], names.get(guid)) for guid in kinds}


def version_of(aa):
    folder = os.path.abspath(aa)
    for _ in range(4):
        folder = os.path.dirname(folder)
        path = os.path.join(folder, "version.txt")
        if os.path.isfile(path):
            with open(path, encoding="utf-8-sig") as f:
                text = f.read().strip()
            # STANDALONEWINDOWS64_1.2.0.0-e212af2372d
            return text.split("_")[-1].split("-")[0]
    return "unknown"


def lines_of(path):
    """(guid, rest) of every line that isn't blank or a comment."""
    if not os.path.isfile(path):
        return []
    result = []
    with open(path, encoding="utf-8-sig") as f:
        for line in f:
            parts = line.split("#")[0].split(None, 1)
            if parts:
                result.append((normalize(parts[0]), parts[1].strip() if len(parts) > 1 else ""))
    return result


def comments_of(path):
    """(guid, comment) of every line that has a guid."""
    result = []
    with open(path, encoding="utf-8-sig") as f:
        for line in f:
            code, _, comment = line.partition("#")
            if code.split():
                result.append((normalize(code.split()[0]), comment.strip()))
    return result


def main(argv):
    if len(argv) < 2:
        sys.exit(__doc__)
    folders, out = argv[:-1], argv[-1]
    excluded = {guid for guid, _ in lines_of(EXCLUDE)}
    hand = {guid: rest.split(None, 1)[1] for guid, rest in lines_of(out)
            if rest.startswith("hand ")}

    union = {}
    versions = []
    for aa in folders:
        version = version_of(aa)
        versions.append(version)
        print(f"{version}: {aa}", flush=True)
        items = read_build(aa)
        count = {"spawn": 0, "deliver": 0}
        for guid, (kinds, name) in items.items():
            if guid not in excluded:
                count["spawn" if "spawn" in kinds else "deliver"] += 1
            have_kinds, have_name = union.get(guid, (set(), None))
            union[guid] = (have_kinds | kinds, have_name or name)
        unnamed = sorted(g for g, (_, name) in items.items() if name is None)
        print(f"  {version}: {sum(count.values())} items (spawn {count['spawn']}, deliver {count['deliver']}), "
              f"{len(excluded & set(items))} excluded" + (f", NOT IN CATALOG: {' '.join(unnamed)}" if unnamed else ""),
              flush=True)

    unmatched = [(guid, name) for guid, name in comments_of(EXCLUDE) if guid not in union]
    if unmatched:
        sys.exit("\n".join(f"exclude matches nothing: {guid} {name}" for guid, name in unmatched))

    rows = {}
    for guid, (kinds, name) in union.items():
        # An item that is both spawned and accepted is listed as "spawn".
        rows[guid] = ("spawn" if "spawn" in kinds else "deliver", name or "?")
    for guid, name in hand.items():
        rows.setdefault(guid, ("hand", name))
    for guid in excluded:
        rows.pop(guid, None)

    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write("# Mission items that float and are kept: <asset guid> <kind> <prefab name>\n")
        f.write("# spawn: a mission spawner makes it. deliver: a PlaceItemsAll or a delivery trigger accepts it. hand: added by hand.\n")
        f.write("# Written by tools/gen-items.py. Only hand lines survive a rerun.\n")
        f.write(f"# Game versions: {', '.join(versions)}\n")
        for guid in sorted(rows):
            f.write(f"{guid} {rows[guid][0]} {rows[guid][1]}\n")

    total = {kind: sum(1 for k, _ in rows.values() if k == kind) for kind in ("spawn", "deliver", "hand")}
    print(f"union: {len(rows)} items (spawn {total['spawn']}, deliver {total['deliver']}, hand {total['hand']})")


if __name__ == "__main__":
    main(sys.argv[1:])
