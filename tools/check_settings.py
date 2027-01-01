#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-only
"""Check data/settings.json for Rockchip Tools.

Usage: check_settings.py data/settings.json [--wddm-mali DIR] [--woa DIR]

Without repo directories only the structure is checked. With them, each
setting's source file must exist and contain the registry value name, and
where a default can be parsed from the source it must match the data.
"""
import argparse
import json
import os
import re
import sys

CHIPS = {"rk3566", "rk3576", "rk3588"}
PAGES = {"overview", "display", "graphics", "audio", "cooling", "network",
         "video_ai", "boot", "update", "diagnostics"}
LOCATIONS = {"device_parameters", "service_parameters", "hklm"}
REG_TYPES = {"dword"}
TYPES = {"bool", "enum", "int"}
RESTARTS = {"none", "app", "device", "reboot"}
REPOS = {"wddm-mali": "wddm_mali", "woa-rockchip": "woa"}
# Test and debug tools, settings marked "do not test yet", settings with a
# known bug and settings that need special firmware. Compared lowercase.
DENY = {"hitchms", "laststep", "crashstep", "traceflush", "glstats",
        "wddmprobe", "hdmiaudiojack", "hdmijack", "hdmiduplicate",
        "displays4"}
DASHES = ("\u2013", "\u2014")
ID_RE = re.compile(r"^[a-z0-9]+\.[a-z0-9_]+$")
KEYS = {"id", "page", "driver", "registry", "type", "chips", "defaults",
        "restart", "experimental", "title", "description", "source"}


def is_int(v):
    return isinstance(v, int) and not isinstance(v, bool)


def check_text(err, sid, name, obj):
    if not isinstance(obj, dict) or set(obj) != {"en", "zh"}:
        err(sid, "%s must have exactly en and zh" % name)
        return
    for lang in ("en", "zh"):
        s = obj[lang]
        if not isinstance(s, str) or not s.strip():
            err(sid, "%s.%s is empty" % (name, lang))
    if isinstance(obj["zh"], str) and not re.search(r"[\u4e00-\u9fff]", obj["zh"]):
        err(sid, "%s.zh has no Chinese text" % name)


def check_defaults(err, sid, s, allowed):
    chips = s.get("chips")
    defaults = s.get("defaults")
    if not isinstance(defaults, list) or not defaults:
        err(sid, "defaults must be a non-empty list")
        return
    ranges = {c: [] for c in chips}
    for d in defaults:
        if not isinstance(d, dict) or set(d) != {"chips", "min_build", "max_build", "value"}:
            err(sid, "default entry needs chips, min_build, max_build, value")
            return
        lo, hi = d["min_build"], d["max_build"]
        if not is_int(lo) or lo < 0 or not (hi is None or (is_int(hi) and hi >= lo)):
            err(sid, "bad build range %r..%r" % (lo, hi))
            return
        if not allowed(d["value"]):
            err(sid, "default %r is not an allowed value" % (d["value"],))
        if not isinstance(d["chips"], list) or not d["chips"]:
            err(sid, "default entry has no chips")
            return
        for c in d["chips"]:
            if c not in ranges:
                err(sid, "default for chip %r that is not in chips" % (c,))
            else:
                ranges[c].append((lo, hi))
    for c, rs in ranges.items():
        rs.sort(key=lambda r: r[0])
        want = 0
        for lo, hi in rs:
            if want is None or lo != want:
                err(sid, "%s: build ranges overlap or leave a gap at build %s"
                    % (c, lo if want is None else want))
                break
            want = None if hi is None else hi + 1
        else:
            if want is not None:
                err(sid, "%s: no default from build %d up" % (c, want))


def check_structure(doc, err):
    if not isinstance(doc, dict) or doc.get("schema") != 1:
        err("-", "schema must be 1")
        return []
    settings = doc.get("settings")
    if set(doc) != {"schema", "settings"} or not isinstance(settings, list) or not settings:
        err("-", "top level must be schema and a non-empty settings list")
        return []
    seen = set()
    good = []
    for i, s in enumerate(settings):
        sid = s.get("id") if isinstance(s, dict) else None
        if not isinstance(sid, str) or not ID_RE.match(sid):
            err("#%d" % i, "bad id %r" % (sid,))
            continue
        if sid in seen:
            err(sid, "duplicate id")
        seen.add(sid)
        want = KEYS | ({"min", "max"} if s.get("type") == "int" else {"values"})
        # What the driver says it runs with: a value below Device Parameters\\maliwddm.
        r = s.get("in_force")
        if r is not None and (not isinstance(r, dict) or set(r) != {"value", "map"} or not re.match(r"^[A-Za-z0-9_]+$", str(r["value"]))
                or not r["map"] or not all(isinstance(p, list) and len(p) == 2 and all(is_int(x) for x in p) for p in r["map"])):
            err(sid, "in_force needs value and map")
        n = s.get("not_with")
        if n is not None and (not isinstance(n, dict) or set(n) != {"value", "is"} or not re.match(r"^[A-Za-z0-9_]+$", str(n["value"])) or not is_int(n["is"])):
            err(sid, "not_with needs value and is")
        if set(s) - {"in_force", "not_with"} != want:
            err(sid, "keys differ: missing %s, extra %s"
                % (sorted(want - set(s)), sorted(set(s) - want)))
            continue
        if s["page"] not in PAGES:
            err(sid, "bad page %r" % (s["page"],))
        if not isinstance(s["driver"], str) or not s["driver"]:
            err(sid, "driver is empty")
        if s["type"] not in TYPES:
            err(sid, "bad type %r" % (s["type"],))
            continue
        if s["restart"] not in RESTARTS:
            err(sid, "bad restart %r" % (s["restart"],))
        if not isinstance(s["experimental"], bool):
            err(sid, "experimental must be true or false")
        reg = s["registry"]
        if not isinstance(reg, dict) or set(reg) != {"location", "path", "value", "type"}:
            err(sid, "registry needs location, path, value, type")
            continue
        if reg["location"] not in LOCATIONS:
            err(sid, "bad registry location %r" % (reg["location"],))
        if reg["type"] not in REG_TYPES:
            err(sid, "bad registry type %r" % (reg["type"],))
        if not isinstance(reg["value"], str) or not re.match(r"^[A-Za-z0-9_]+$", reg["value"]):
            err(sid, "bad registry value name")
            continue
        if not isinstance(reg["path"], str) or (reg["location"] == "hklm") != bool(reg["path"]):
            err(sid, "registry path must be set for hklm and empty otherwise")
        src = s["source"]
        if not isinstance(src, dict) or set(src) != {"repo", "file", "symbol"}:
            err(sid, "source needs repo, file, symbol")
            continue
        if src["repo"] not in REPOS:
            err(sid, "unknown source repo %r" % (src["repo"],))
        if not isinstance(src["file"], str) or src["file"].startswith("/") or ".." in src["file"]:
            err(sid, "source file must be a path inside the repo")
        for name in (reg["value"], src["symbol"]):
            if str(name).lower() in DENY:
                err(sid, "%s is on the deny list" % name)
        chips = s["chips"]
        if (not isinstance(chips, list) or not chips or len(set(chips)) != len(chips)
                or not set(chips) <= CHIPS):
            err(sid, "bad chips %r" % (chips,))
            continue
        if s["type"] == "int":
            lo, hi = s["min"], s["max"]
            if not is_int(lo) or not is_int(hi) or lo > hi:
                err(sid, "bad min/max")
                continue
            allowed = lambda v, lo=lo, hi=hi: is_int(v) and lo <= v <= hi
        else:
            vals = s["values"]
            if not isinstance(vals, list) or len(vals) < 2:
                err(sid, "values needs at least two entries")
                continue
            nums = []
            for v in vals:
                if not isinstance(v, dict) or set(v) != {"value", "en", "zh"} or not is_int(v["value"]):
                    err(sid, "value entry needs integer value, en, zh")
                    continue
                nums.append(v["value"])
                check_text(err, sid, "values[%d]" % v["value"], {"en": v["en"], "zh": v["zh"]})
            if len(set(nums)) != len(nums):
                err(sid, "duplicate value")
            if s["type"] == "bool" and sorted(nums) != [0, 1]:
                err(sid, "bool values must be 0 and 1")
            allowed = lambda v, nums=nums: is_int(v) and v in nums
        check_defaults(err, sid, s, allowed)
        check_text(err, sid, "title", s["title"])
        check_text(err, sid, "description", s["description"])
        good.append(s)
    return good


def parse_int(tok):
    tok = tok.strip().rstrip("uUlL")
    try:
        return int(tok, 0)
    except ValueError:
        return None


def source_defaults(text, name):
    """Return (found, defaults, unparsed). defaults: literal defaults seen."""
    esc = re.escape(name)
    found = re.search(r"(?<![A-Za-z0-9_])%s(?![A-Za-z0-9_])" % esc, text) is not None
    defaults, unparsed = set(), 0
    # INF: HKR,[subkey],Name,0x00010001,N  (also %REG_DWORD%)
    for m in re.finditer(
            r"(?im)^\s*HKR\s*,[^,\n]*,\s*\"?%s\"?\s*,\s*(?:0x00010001|%%REG_DWORD%%)\s*,\s*([^\s;,]+)"
            % esc, text):
        v = parse_int(m.group(1))
        if v is None:
            unparsed += 1
        else:
            defaults.add(v)
    # C: MwSetting(A, L"Name", default)
    for m in re.finditer(r"MwSetting\s*\(\s*\w+\s*,\s*L\"%s\"\s*,\s*([^;]*?)\)\s*(?:[;!=&|?:)]|$)"
                         % esc, text, re.M):
        v = parse_int(m.group(1))
        if v is None:
            unparsed += 1
        else:
            defaults.add(v)
    return found, defaults, unparsed


# Defaults the driver has as a name, not as a number: the file and the name.
DEFINES = {"gpu.vulkan": ("include/maliwddm_abi.h", "MW_G610_VULKAN_DEFAULT")}


def defined(base, sid):
    file, name = DEFINES[sid]
    path = os.path.join(base, file)
    if not os.path.isfile(path):
        return None
    with open(path, encoding="utf-8", errors="replace") as f:
        m = re.search(r"(?m)^\s*#\s*define\s+%s\s+(\w+)" % name, f.read())
    return parse_int(m.group(1).rstrip("uUlL")) if m else None


def check_sources(settings, dirs, err):
    verified, name_only = [], []
    for s in settings:
        sid, src = s["id"], s["source"]
        base = dirs.get(src["repo"])
        if base is None:
            continue
        path = os.path.join(base, src["file"])
        if not os.path.isfile(path):
            err(sid, "source file not found: %s/%s" % (src["repo"], src["file"]))
            continue
        with open(path, encoding="utf-8", errors="replace") as f:
            text = f.read()
        for name in {s["registry"]["value"], src["symbol"]}:
            if not source_defaults(text, name)[0]:
                err(sid, "%s not found in %s" % (name, src["file"]))
        for what in (s[k]["value"] for k in ("in_force", "not_with") if k in s):
            folder = os.path.dirname(path)
            if not any('L"%s"' % what in open(os.path.join(folder, f), encoding="utf-8", errors="replace").read()
                       for f in os.listdir(folder) if f.endswith(".c")):
                err(sid, "the driver writes no %s" % what)
        found, defaults, unparsed = source_defaults(text, src["symbol"])
        if not found:
            continue
        if sid in DEFINES:
            v = defined(base, sid)
            if v is None:
                err(sid, "%s not found in %s" % (DEFINES[sid][1], DEFINES[sid][0]))
                continue
            defaults, unparsed = {v}, 0
        if not defaults or unparsed:
            name_only.append(sid)
            continue
        data = {d["value"] for d in s["defaults"]}
        if data != defaults:
            err(sid, "default mismatch: data %s, source %s"
                % (sorted(data), sorted(defaults)))
        else:
            verified.append(sid)
    return verified, name_only


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("json")
    ap.add_argument("--wddm-mali", metavar="DIR")
    ap.add_argument("--woa", metavar="DIR")
    args = ap.parse_args()

    errors = []

    def err(sid, msg):
        errors.append("%s: %s" % (sid, msg))

    with open(args.json, encoding="utf-8") as f:
        raw = f.read()
    for d in DASHES:
        if d in raw:
            err("-", "file contains an em or en dash (U+%04X)" % ord(d))
    try:
        doc = json.loads(raw)
    except ValueError as e:
        print("error: not valid JSON: %s" % e)
        return 1
    good = check_structure(doc, err)
    print("structure: %d settings checked" % len(good))

    dirs = {}
    if args.wddm_mali:
        dirs["wddm-mali"] = args.wddm_mali
    if args.woa:
        dirs["woa-rockchip"] = args.woa
    if dirs:
        verified, name_only = check_sources(good, dirs, err)
        skipped = [s["id"] for s in good if s["source"]["repo"] not in dirs]
        print("default verified (%d): %s" % (len(verified), ", ".join(verified) or "none"))
        print("name only (%d): %s" % (len(name_only), ", ".join(name_only) or "none"))
        if skipped:
            print("not checked, repo not given (%d): %s" % (len(skipped), ", ".join(skipped)))

    for e in errors:
        print("error: " + e)
    print("FAIL: %d error(s)" % len(errors) if errors else "OK")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
