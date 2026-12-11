"""Compares the steps of every picture/video model in media_catalog.json with what its makers say.

Reads each model's Hugging Face page (README.md) and its file names, finds hints like "use 8 steps", "4-8 steps",
"Steps: 6" or "8stepTURBO", and lists the models whose steps in LocalMind are outside what the maker states.
A line that names the file itself wins over the rest of the page.

    python tools/check_steps.py            (reads the catalog next to the app)
    python tools/check_steps.py catalog.json

build_media_catalog.py runs it at the end. It only reports, except for models whose file names state their steps
("…-4step-…"): apply_name_fixes() sets those before the catalog is saved.
"""
import json, os, re, sys, time, urllib.request

RANGE = re.compile(r"\b(\d{1,2})\s*(?:-|–|—|to|/)\s*(\d{1,2})\s*-?\s*(?:steps?|nfe)(?![a-z])", re.I)
BEFORE = re.compile(r"\b(\d{1,2})\s*-?\s*(?:steps?|nfe)(?![a-z])", re.I)
AFTER = re.compile(r"\bsteps\s*[:=]\s*(\d{1,2})\b(?!\s*(?:-|–|to)?\s*\d)", re.I)
IN_NAME = re.compile(r"(?:^|[^0-9])(\d{1,2})[-_]?(?:steps?|nfe)", re.I)

_readmes = {}
CACHE = os.environ.get("STEPS_CACHE")     # a folder to keep the pages in between runs (optional)
def readme(repo):
    if repo not in _readmes and CACHE:
        f = os.path.join(CACHE, repo.replace("/", "__") + ".md")
        if os.path.exists(f):
            _readmes[repo] = open(f, encoding="utf-8").read()
    if repo not in _readmes:
        text = ""
        for attempt in range(3):
            try:
                req = urllib.request.Request(f"https://huggingface.co/{repo}/resolve/main/README.md",
                                             headers={"User-Agent": "LocalMind-catalog"})
                text = urllib.request.urlopen(req, timeout=60).read().decode("utf-8", "replace")
                break
            except urllib.error.HTTPError as e:
                if e.code == 429:
                    time.sleep(10 * (attempt + 1)); continue
                break
            except Exception:
                time.sleep(2)
        _readmes[repo] = text
        if CACHE:
            os.makedirs(CACHE, exist_ok=True)
            open(os.path.join(CACHE, repo.replace("/", "__") + ".md"), "w", encoding="utf-8").write(text)
    return _readmes[repo]

def ranges(text):
    """[(low, high)] step counts stated in the text."""
    out = []
    for m in RANGE.finditer(text):
        a, b = sorted((int(m.group(1)), int(m.group(2))))
        if 2 <= a and b <= 80: out.append((a, b))
    rest = RANGE.sub(" ", text)
    for rx in (BEFORE, AFTER):
        for m in rx.finditer(rest):
            n = int(m.group(1))
            if 2 <= n <= 80: out.append((n, n))
    return out

def stated(repo, path):
    """(ranges, where): from lines naming the file, else the file name, else the whole page."""
    text = readme(repo)
    name = os.path.basename(path)
    stem = os.path.splitext(name)[0]
    lines = [l for l in text.splitlines() if name in l or stem in l]
    r = ranges("\n".join(lines))
    if r: return r, "page line naming the file"
    m = IN_NAME.search(stem)
    if m: return [(int(m.group(1)), int(m.group(1)))], "file name"
    # (a page about several models: its general hints don't belong to one file)
    r = ranges(text)
    return r, "model page"

def check(catalog):
    found = []
    for r in catalog:
        steps = r.get("steps") or 0
        if steps <= 0: continue
        fast = (r.get("speed") or {}).get("steps") or 0
        for v in r.get("variants", []):
            repo, path = v.get("repo"), v.get("path")
            if not repo or not path: continue
            rs, where = stated(repo, path)
            if not rs: continue
            if any(lo <= steps <= hi for lo, hi in rs) or (fast and any(lo <= fast <= hi for lo, hi in rs)):
                continue
            # only clear differences: a fast (distilled) model run with too many steps, or the other way round.
            # Small ones (25 where the page says 20) are taste, and a page about a base model can name several counts.
            lo_all, hi_all = min(lo for lo, hi in rs), max(hi for lo, hi in rs)
            too_many = hi_all <= steps * 0.6
            too_few = lo_all >= steps * 1.8
            if not (too_many or too_few): continue
            if where == "model page" and too_few: continue
            said = ", ".join(sorted({f"{lo}" if lo == hi else f"{lo}-{hi}" for lo, hi in rs}, key=lambda s: int(s.split("-")[0])))
            found.append((r["id"], v.get("label", ""), steps, said, where, f"{repo}/{path}"))
    return found

def apply_name_fixes(catalog):
    """A model whose every file name says its steps ("…-4step-…", "…8-steps…") gets them: those are distilled models,
    and 20 steps only makes them slower and often worse. Lightning / Turbo / Hyper / distilled ones also get guidance 1."""
    changed = []
    for r in catalog:
        if (r.get("steps") or 0) <= 0 or not r.get("variants"): continue
        counts = set()
        for v in r["variants"]:
            m = IN_NAME.search(os.path.splitext(os.path.basename(v.get("path", "")))[0])
            counts.add(int(m.group(1)) if m else None)
        if len(counts) != 1 or None in counts: continue
        n = counts.pop()
        if not (2 <= n <= 16) or n == r["steps"] or n > r["steps"] * 0.6: continue
        old = (r["steps"], r.get("cfg"))
        r["steps"] = n
        if (r.get("highSteps") or 0) > n: r["highSteps"] = n      # (Wan 2.2: the high-noise expert too)
        if r.get("cfg", 1) > 1.5 and re.search(r"lightning|lighting|lightx2v|turbo|hyper|distill|lcm|dmd", " ".join(v["path"] for v in r["variants"]), re.I):
            r["cfg"] = 1.0
        changed.append((r["id"], old, (r["steps"], r.get("cfg"))))
    return changed

def main(path=None):
    path = path or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "LocalMind", "Resources", "media_catalog.json")
    catalog = json.load(open(path, encoding="utf-8"))
    found = check(catalog)
    if not found:
        print("steps: every model matches what its maker states", file=sys.stderr)
        return found
    print(f"steps: {len(found)} model version(s) differ from what the maker states:", file=sys.stderr)
    for rid, label, steps, said, where, file in found:
        print(f"  ! {rid} [{label}]: LocalMind {steps}, maker says {said} ({where}) — {file}", file=sys.stderr)
    return found

if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else None)
