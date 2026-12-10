#!/usr/bin/env python3
"""Assertions for verify-gpo-benchmark. Driven by verify-gpo-benchmark.sh (which builds the CLI).

Inputs are ONLY official Microsoft SCT baseline data bundled in the repo:
  * src/GpoBenchmark.Core/Baselines/win11-26h2-v2.json  (normalized SCT rules, always present)
  * the extracted/zipped SCT GPO backup (baselines-src/, git-ignored; optional -> SKIP if absent)
The weakened copies change two EXISTING Microsoft values to other legal DWORD values; no setting
names or values are invented.
"""
import json, os, re, shutil, socket, struct, subprocess, sys, zipfile, getpass

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CLI = sys.argv[1]           # path to gpo-benchmark.dll
WORK = sys.argv[2]          # scratch dir (evidence kept here)
DOTNET = os.environ.get("DOTNET", "dotnet")
BASELINE = "win11-26h2-v2"
RULES = os.path.join(REPO, "src/GpoBenchmark.Core/Baselines/win11-26h2-v2.json")
CATALOG = os.path.join(REPO, "src/GpoBenchmark.Core/Scoring/catalog-win11-26h2-v2.json")
REQUIRE_BACKUP = os.environ.get("GPOB_REQUIRE_BACKUP") == "1"

# Three mutations of EXISTING Microsoft DWORD values to another legal DWORD (0/1/3 style); each catalog row must go
# Weakened. Rows 1 and N4 live in GptTmpl.inf (secedit_registry); row 17 lives in registry.pol.
MUT = [
    dict(row="1", src="inf", key=r"software\microsoft\windows\currentversion\policies\system",
         val="typeofadminapprovalmode", old="2", new="1"),
    dict(row="N4", src="inf", key=r"system\currentcontrolset\control\lsa",
         val="lmcompatibilitylevel", old="5", new="3"),
    dict(row="17", src="pol", key=r"software\policies\microsoft\windows nt\terminal services",
         val="disablepasswordsaving", old="1", new="0"),
]
# Approved scoring weights (Brent): Account unscored, total renormalized over 90.
WEIGHTS = {"cred": 20, "auth": 15, "net": 15, "exp": 15, "user": 10, "rdp": 10, "data": 5, "acct": 10}
OK_STATUSES = {"Match", "MatchUnconfigured", "Unscored"}

results = []  # (name, status, detail)
def check(name, cond, detail=""):
    results.append((name, "PASS" if cond else "FAIL", detail))
    print(f"[{'PASS' if cond else 'FAIL'}] {name}" + (f"  -- {detail}" if detail else ""), flush=True)
    return cond
def skip(name, why):
    results.append((name, "SKIP", why)); print(f"[SKIP] {name}  -- {why}", flush=True)

def run_cli(args):
    p = subprocess.run([DOTNET, CLI] + args, capture_output=True, text=True, cwd=WORK)
    return p.returncode, p.stdout + p.stderr

def compare(tag, inp, ext_list=("json", "html", "pdf"), label=None):
    out = {}
    for ext in ext_list:
        path = os.path.join(WORK, f"{tag}.{ext}")
        args = ["compare", "--baseline", BASELINE, "--input", inp, "--out", path]
        if label: args += ["--label", label]
        rc, text = run_cli(args)
        if rc != 0 or not os.path.isfile(path) or os.path.getsize(path) == 0:
            check(f"{tag}: CLI compare -> .{ext} exits 0 and writes file", False, f"rc={rc} {text.strip()[:300]}")
            return None
        out[ext] = path
    return out

def load(p): return json.load(open(p, encoding="utf-8"))

def stock_assertions(tag, rep):
    rows = rep["highImpactRows"]
    bad = [(r["id"], r["status"]) for r in rows if r["status"] not in OK_STATUSES]
    fb = rep["fullBaseline"]; fr = rep["fullBaselineRows"]
    check(f"{tag}: overall score == 100", rep["overallScore"] == 100, f"overall={rep['overallScore']}")
    check(f"{tag}: every high-impact row matches (Match/MatchUnconfigured/Unscored)", not bad and len(rows) > 0,
          f"{len(rows)} rows, non-matching={bad}")
    check(f"{tag}: full baseline 100% matched", fb["matched"] == fb["total"] > 0 and fb["missing"] == 0 and fb["different"] == 0
          and all(r["status"] == "Match" for r in fr), f"{fb}")

def expected_overall(stock_rows, weakened_ids):
    pts = {}
    for r in stock_rows:
        p = r["points"]
        if r["id"] in weakened_ids: p = 1
        if p is not None: pts.setdefault(r["category"], []).append(p)
    scored = [c for c in WEIGHTS if c != "acct"]
    tot = sum(WEIGHTS[c] for c in scored)
    return round(sum(100.0 * sum(pts[c]) / (2.0 * len(pts[c])) * WEIGHTS[c] for c in scored if c in pts) / tot, 1)

def weakened_assertions(tag, rep, stock):
    byid = {r["id"]: r for r in rep["highImpactRows"]}
    sid = {r["id"]: r for r in stock["highImpactRows"]}
    for m in MUT:
        r = byid.get(m["row"])
        check(f"{tag}: row {m['row']} ({m['val']} {m['old']}->{m['new']}) goes Weakened, 1 point",
              r is not None and r["status"] == "Weakened" and r["points"] == 1 and r["actual"] == m["new"] and r["expected"] == m["old"],
              f"status={r and r['status']} pts={r and r['points']} expected={r and r['expected']} actual={r and r['actual']}")
    changed = [i for i in sid if i not in {m['row'] for m in MUT} and (byid[i]["status"], byid[i]["points"]) != (sid[i]["status"], sid[i]["points"])]
    check(f"{tag}: no other high-impact row changed", not changed, f"changed={changed}")
    exp = expected_overall(stock["highImpactRows"], {m["row"] for m in MUT})
    check(f"{tag}: overall score drops below 100 and equals approved-weights result", rep["overallScore"] < 100 and rep["overallScore"] == exp,
          f"overall={rep['overallScore']} expected={exp}")
    fb = rep["fullBaseline"]
    check(f"{tag}: full baseline shows exactly {len(MUT)} different, 0 missing", fb["different"] == len(MUT) and fb["missing"] == 0
          and fb["matched"] == fb["total"] - len(MUT), f"{fb}")

# ---------- privacy ----------
def forbidden_patterns(extra=()):
    pats = [r"/home/", r"/workspace/", r"/mnt/", r"/tmp/", r"/root/", r"/Users/", r"[A-Za-z]:\\+Users", r"[A-Za-z]:\\+Documents and Settings",
            r"AppData", r"OneDrive", r"baselines-src", r"gpo-benchmark/src", r"brent", r"sanders", r"botlabs-?2026", r"field-tests", r"_private_test",
            r"\.tailf1f11b\.ts\.net", r"janeslab"]
    for ident in {getpass.getuser(), socket.gethostname().split(".")[0], *extra}:
        if ident and len(ident) >= 3:
            pats.append(r"(?<![A-Za-z0-9_-])" + re.escape(ident) + r"(?![A-Za-z0-9_-])")
    return pats

def privacy_scan(name, text, extra=()):
    hits = []
    for p in forbidden_patterns(extra):
        for m in re.finditer(p, text, re.I):
            hits.append((p, text[max(0, m.start()-25):m.end()+25].replace("\n", " ")))
            break
    return hits

def pdf_text(path):
    if not shutil.which("pdftotext"): return None
    p = subprocess.run(["pdftotext", "-layout", path, "-"], capture_output=True, text=True)
    return p.stdout if p.returncode == 0 else None

def privacy_assertions(tag, files, extra=()):
    for kind, path in files.items():
        if kind == "pdf":
            t = pdf_text(path)
            if t is None: skip(f"{tag}: privacy PDF text", "pdftotext not installed"); continue
            check(f"{tag}: PDF has extractable text", len(t.strip()) > 200, f"{len(t)} chars")
        else:
            t = open(path, encoding="utf-8", errors="replace").read()
        hits = privacy_scan(kind, t, extra)
        check(f"{tag}: privacy .{kind} has no personal paths/identifiers", not hits, f"hits={hits[:3]}")
        if kind == "pdf":
            # PDF metadata too (Author/Creator/Producer)
            info = subprocess.run(["pdfinfo", path], capture_output=True, text=True).stdout if shutil.which("pdfinfo") else ""
            h2 = privacy_scan("pdfinfo", info, extra)
            check(f"{tag}: privacy PDF metadata clean", not h2, f"hits={h2[:3]}")

# ---------- fixtures ----------
def mutate_rules_json(dst):
    d = load(RULES); n = {m["row"]: 0 for m in MUT}
    for r in d["rules"]:
        for m in MUT:
            if re.sub(r"^hk[a-z_]+\\", "", (r.get("registry_key") or "").lower()) == m["key"] and (r.get("registry_value") or "").lower() == m["val"]:
                assert r["data"] == m["old"], f"{m['val']} is {r['data']!r} in baseline, expected {m['old']!r}"
                r["data"] = m["new"]; n[m["row"]] += 1
    assert all(v == 1 for v in n.values()), f"mutation matched {n}, expected exactly one rule each"
    json.dump(d, open(dst, "w"), indent=1)

def find_sct_root():
    cands = [os.environ.get("GPOB_SCT_ROOT")]
    ex = os.path.join(REPO, "baselines-src/extracted/Windows 11 v26H2 Security Baseline v2/Windows 11 v26H2 Security Baseline v2")
    cands.append(ex)
    for c in cands:
        if c and os.path.isdir(os.path.join(c, "GPOs")): return c
    z = os.path.join(REPO, "baselines-src/microsoft/Windows 11 v26H2 Security Baseline v2.zip")
    if os.path.isfile(z):
        dst = os.path.join(WORK, "sct-unzipped")
        shutil.rmtree(dst, ignore_errors=True)
        zipfile.ZipFile(z).extractall(dst)
        for dp, dn, _ in os.walk(dst):
            if "GPOs" in dn: return dp
    return None

def mutate_backup(src, dst):
    sys.path.insert(0, os.path.join(REPO, "scripts")); import preg
    shutil.copytree(src, dst)
    hits = {m["row"]: 0 for m in MUT}
    for dp, _, fs in os.walk(os.path.join(dst, "GPOs")):
        for f in fs:
            p = os.path.join(dp, f)
            if f.lower() == "registry.pol":
                ents = preg.read(p); out = []; changed = False
                for k, v, t, data in ents:
                    for m in (x for x in MUT if x["src"] == "pol"):
                        if k.lower() == m["key"] and v.lower() == m["val"]:
                            assert t == 4 and preg.decode(t, data) == int(m["old"]), f"{v} in pol is {preg.decode(t, data)!r}"
                            data = preg.dword(int(m["new"])); changed = True; hits[m["row"]] += 1
                    out.append((k, v, t, data))
                if changed: preg.write(p, out)
            elif f.lower() == "gpttmpl.inf":
                raw = open(p, "rb").read()
                enc = "utf-16" if raw[:2] in (b"\xff\xfe", b"\xfe\xff") else "utf-8"
                t = raw.decode(enc); changed = False
                for m in (x for x in MUT if x["src"] == "inf"):
                    pat = re.compile(r"(^MACHINE\\" + re.escape(m["key"]) + r"\\" + re.escape(m["val"]) + r"=4,)" + m["old"] + r"(?=\s*$)", re.I | re.M)
                    t, n = pat.subn(r"\g<1>" + m["new"], t)
                    if n: changed = True; hits[m["row"]] += n
                if changed: open(p, "wb").write(t.encode(enc))
    assert all(v == 1 for v in hits.values()), f"backup mutation hits {hits}, expected exactly 1 each"

def main():
    os.makedirs(WORK, exist_ok=True)
    # catalog / approved weights
    cat = load(CATALOG)
    w = {c["key"]: c["weight"] for c in cat["categories"]}
    check("scoring catalog uses approved category weights (Account unscored)", w == WEIGHTS and
          [c["key"] for c in cat["categories"] if c.get("scored") is False] == ["acct"], f"{w}")

    rc, out = run_cli(["list-baselines"])
    check("CLI list-baselines includes win11-26h2-v2", rc == 0 and BASELINE in out.split(), out.strip().replace("\n", ","))

    # ---- A0. bad --input must fail cleanly (one-line error, exit 2, no stack trace)
    bad_json = os.path.join(WORK, "bad-input.json"); open(bad_json, "w").write("{ not json")
    for label, bad in (("missing file", os.path.join(WORK, "does-not-exist.json")),
                       ("malformed JSON", bad_json),
                       ("unrecognized file", os.path.join(WORK, "result.txt-missing"))):
        if label == "unrecognized file":
            bad = os.path.join(WORK, "unrecognized.txt"); open(bad, "w").write("hello")
        rc, text = run_cli(["compare", "--baseline", BASELINE, "--input", bad, "--out", os.path.join(WORK, "bad.json")])
        check(f"A0 compare with bad input ({label}) exits 2 with a clean one-line error",
              rc == 2 and text.lstrip().startswith("error:") and "Unhandled exception" not in text and "   at " not in text,
              f"rc={rc} {text.strip()[:160]}")

    # ---- A. stock baseline vs itself (bundled rules JSON)
    stock_f = compare("A-stock-json", RULES, label="verify-stock")
    if not stock_f: return
    stock = load(stock_f["json"]); stock_assertions("A stock(json)", stock)

    # ---- B. weakened copy (bundled rules JSON mutated)
    wj = os.path.join(WORK, "weakened-rules.json"); mutate_rules_json(wj)
    wf = compare("B-weak-json", wj, label="verify-weakened")
    if not wf: return
    weakened_assertions("B weakened(json)", load(wf["json"]), stock)

    # ---- C. privacy on every artifact produced so far
    privacy_assertions("C stock(json)", stock_f); privacy_assertions("C weakened(json)", wf)
    # self-test: the scanner must catch a dirty report, or the privacy PASS means nothing
    dirty = "x /home/someone/file C:\\Users\\Someone\\x " + getpass.getuser() + " " + "brent"
    check("C privacy scanner self-test detects planted personal paths", len(privacy_scan("canary", dirty)) >= 3,
          f"detected {len(privacy_scan('canary', dirty))} of >=3 planted")

    # ---- D. same flow from a real Microsoft SCT GPO backup folder (registry.pol + GptTmpl.inf + audit.csv)
    root = find_sct_root()
    if not root:
        if REQUIRE_BACKUP: check("D SCT GPO backup available (GPOB_REQUIRE_BACKUP=1)", False, "baselines-src/ not present")
        else: skip("D stock/weakened GPO-backup assertions", "SCT backup not present (baselines-src/ is git-ignored); set GPOB_SCT_ROOT or run in the dev checkout")
        return
    # copy under a canary parent dir so a leaked input path is detectable
    canary = os.path.join(WORK, "canary-parent-9f3a1c", "backup-root")
    shutil.copytree(root, canary)
    sf = compare("D-stock-backup", canary)             # no --label: default label comes from the folder name
    if not sf: return
    sb = load(sf["json"]); stock_assertions("D stock(backup)", sb)
    wb = os.path.join(WORK, "canary-parent-9f3a1c", "weak-backup-root"); mutate_backup(root, wb)
    wbf = compare("D-weak-backup", wb)
    if not wbf: return
    weakened_assertions("D weakened(backup)", load(wbf["json"]), sb)
    ex = ("canary-parent-9f3a1c", "weak-backup-root")
    privacy_assertions("D stock(backup)", sf, ex[:1]); privacy_assertions("D weakened(backup)", wbf, ex[:1])

if __name__ == "__main__":
    try: main()
    except AssertionError as e: check("fixture setup", False, str(e))
    print()
    f = [r for r in results if r[1] == "FAIL"]; s = [r for r in results if r[1] == "SKIP"]
    print(f"SUMMARY: {len([r for r in results if r[1]=='PASS'])} pass, {len(f)} fail, {len(s)} skip")
    for n, _, d in f: print(f"  FAILED: {n} -- {d}")
    json.dump([dict(name=n, status=st, detail=d) for n, st, d in results], open(os.path.join(WORK, "result.json"), "w"), indent=1)
    sys.exit(1 if f or not results else 0)
