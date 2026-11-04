#!/usr/bin/env python3
"""Compare a candidate rule-set JSON against a Microsoft baseline + scoring catalog.

Produces category scores with Microsoft fixed at 100, using points 0/1/1.5/2/3.
Also reports full-baseline match stats (all settings).
"""
from __future__ import annotations
import argparse, json, re, sys
from pathlib import Path
from collections import defaultdict

def norm_key(k: str) -> str:
    k = (k or '').replace('/', '\\')
    k = re.sub(r'^(HKLM|HKEY_LOCAL_MACHINE|MACHINE)\\', '', k, flags=re.I)
    k = re.sub(r'^(HKCU|HKEY_CURRENT_USER|USER)\\', '', k, flags=re.I)
    return k.lower()

def index_rules(doc: dict) -> dict:
    """Indexes: reg[(key,value)] -> rule; sec[item] -> rule; gpos set of names."""
    reg = {}
    sec = {}
    audits = {}
    gpos = set()
    for r in doc['rules']:
        if r.get('source_gpo'):
            gpos.add(r['source_gpo'])
        if r['kind'] in ('registry', 'secedit_registry'):
            key = norm_key(r.get('registry_key') or '')
            val = (r.get('registry_value') or '').lower()
            if key:
                # for secedit_registry, key already normalized with HKLM strip
                reg[(key, val)] = r
                # also index without Software/SYSTEM case
        if r['kind'] in ('secedit', 'secedit_registry'):
            item = (r.get('secedit_item') or '').split('=')[0].strip()
            # User Rights: SeXxx = ...
            if '=' in (r.get('secedit_item') or ''):
                item = (r.get('secedit_item') or '').split('=',1)[0].strip()
            elif r.get('secedit_section') == 'Privilege Rights':
                item = (r.get('secedit_item') or '').split('=',1)[0].strip()
            # also parse from setting_name / data
            sn = r.get('setting_name') or ''
            if '=' in sn:
                item = sn.split('=',1)[0].strip()
            sec[item.lower()] = r
            # Privilege Rights lines like SeDenyNetworkLogonRight=*S-1-5-113
            if r.get('secedit_section') == 'Privilege Rights' or 'Se' in (r.get('secedit_item') or '')[:3]:
                left = (r.get('secedit_item') or r.get('setting_name') or '')
                if '=' in left:
                    k,v = left.split('=',1)
                    sec[k.strip().lower()] = {**r, 'data': v.strip()}
        if r['kind'] == 'audit' and r.get('audit_guid'):
            audits[r['audit_guid'].lower()] = r
    return {'reg': reg, 'sec': sec, 'audit': audits, 'gpos': gpos, 'raw': doc}

def find_reg(idx, key: str, value: str):
    k = norm_key(key)
    v = (value or '').lower()
    hit = idx['reg'].get((k, v))
    if hit: return hit
    # try SOFTWARE vs Software already lowercased
    return None

def gpo_present(idx, needle_substr: str) -> bool:
    n = needle_substr.lower()
    return any(n in g.lower() for g in idx['gpos'])

def score_row(setting: dict, cand, ms_idx) -> dict:
    """Return points for candidate relative to MS expected, plus observed values."""
    sid = setting['id']
    exp = setting.get('ms_expected') or {}
    kind = setting['kind']
    observed = None
    ms_obs = None
    status = 'unknown'
    points = 0.0

    if kind == 'gpo_presence':
        # Credential Guard / Domain Security
        needles = {
            '8': 'Credential Guard',
            '21': 'Domain Security',
        }
        needle = needles.get(sid, '')
        present = gpo_present(cand, needle)
        ms_present = gpo_present(ms_idx, needle) or exp.get('gpo_present')
        observed = 'present' if present else 'absent'
        ms_obs = 'present' if ms_present else 'absent'
        if not setting.get('scored', True):
            return {'id':sid,'cat':setting['cat'],'points':None,'status':'unscored','observed':observed,'ms':ms_obs}
        if present:
            # Check UEFI lock variants for CG-related via child settings if present
            points = 2.0
            status = 'match'
        else:
            points = 0.0
            status = 'removed'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    if kind == 'secedit':
        item = (setting.get('secedit_item') or '').lower()
        r = cand['sec'].get(item)
        m = ms_idx['sec'].get(item)
        observed = (r or {}).get('data')
        ms_obs = (m or {}).get('data') or exp.get('contains') or exp.get('data')
        if r is None:
            points, status = 0.0, 'missing'
        elif exp.get('contains') and exp['contains'].lower() in str(observed).lower():
            # may also have extras
            points, status = 2.0, 'match'
            # stronger if also has Guests beyond MS
            if '*S-1-5-32-546' in str(observed) and exp['contains'] in str(observed):
                # MS only Local account; adding Guests is stronger STIG-style
                if str(observed).count('*') > str(ms_obs or '').count('*'):
                    points, status = 3.0, 'stronger'
        elif observed == ms_obs:
            points, status = 2.0, 'match'
        else:
            points, status = 1.0, 'weakened'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    # registry
    hit = None
    for lu in setting.get('lookups') or []:
        hit = find_reg(cand, lu['key'], lu['value'])
        if hit: break
    ms_hit = None
    for lu in setting.get('lookups') or []:
        ms_hit = find_reg(ms_idx, lu['key'], lu['value'])
        if ms_hit: break
    observed = None if not hit else str(hit.get('data'))
    ms_obs = None if not ms_hit else str(ms_hit.get('data'))
    if ms_obs is None and 'data' in exp:
        ms_obs = str(exp['data'])

    if exp.get('not_in_ms'):
        # MS leaves unconfigured; matching MS means absent (points 2), present stronger (3)
        if hit is None:
            points, status = 2.0, 'match-unconfigured'
        else:
            points, status = 3.0, 'stronger'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':'(not configured)','setting':setting['setting']}

    if exp.get('present') and sid == '14':
        # ASR: present with rules = 2; absent = 0
        if hit is None:
            points, status = 0.0, 'removed'
        else:
            points, status = 2.0, 'match'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    if hit is None:
        # missing vs MS that configures it
        if ms_hit is not None or exp.get('data') is not None:
            points, status = 0.0, 'removed'
        else:
            points, status = 2.0, 'match-unconfigured'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    # UEFI-lock aware values for DeviceGuard / RunAsPPL
    uefi_ids = {'10','11','12','13'}  # 1=with lock, 2=without lock
    if sid in uefi_ids:
        if observed == '1' or (ms_obs and observed == ms_obs and observed == '1'):
            points, status = 2.0, 'match'
        elif observed == '2':
            points, status = 1.5, 'without-uefi-lock'
        elif observed in ('0',''):
            points, status = 0.0, 'disabled'
        else:
            points, status = 1.0, 'weakened'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    if sid == '8':
        pass  # handled as gpo

    # SmartScreen: Block vs Warn
    if sid == '20':
        if observed and observed.lower() == 'block':
            points, status = 2.0, 'match'
        elif observed and observed.lower() == 'warn':
            points, status = 1.0, 'weakened'
        else:
            points, status = 0.0, 'removed'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    # LDAP: 1=negotiate (MS), 2=require (stronger)
    if sid == 'N2':
        if observed == '1':
            points, status = 2.0, 'match'
        elif observed == '2':
            points, status = 3.0, 'stronger'
        else:
            points, status = 1.0, 'weakened'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    # UAC TypeOfAdminApprovalMode: 2=MS, 1=classic
    if sid == '1':
        if observed == '2':
            points, status = 2.0, 'match'
        elif observed == '1':
            points, status = 1.0, 'weakened'
        else:
            points, status = 0.0, 'removed'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    # SMB dialect: 768=MS, 514=weaker, 785=stronger
    if sid in ('2','3'):
        try:
            n = int(observed)
        except Exception:
            n = -1
        if n == 768:
            points, status = 2.0, 'match'
        elif n >= 785:
            points, status = 3.0, 'stronger'
        elif 0 < n < 768:
            points, status = 1.0, 'weakened'
        else:
            points, status = 0.0, 'removed'
        return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}

    # generic equality to MS
    if ms_obs is not None and observed == ms_obs:
        points, status = 2.0, 'match'
    elif ms_obs is not None and observed != ms_obs:
        # numeric compare if possible
        try:
            if int(observed) > int(ms_obs) and sid not in ('5',):  # EnableNetbios 0 is stronger
                points, status = 3.0, 'stronger'
            else:
                points, status = 1.0, 'weakened'
        except Exception:
            points, status = 1.0, 'weakened'
    else:
        points, status = 2.0, 'match'
    return {'id':sid,'cat':setting['cat'],'points':points,'status':status,'observed':observed,'ms':ms_obs,'setting':setting['setting']}


def full_baseline_stats(ms_doc, cand_idx):
    """Match rate across all MS baseline rules."""
    total = matched = missing = different = 0
    for r in ms_doc['rules']:
        total += 1
        if r['kind'] in ('registry','secedit_registry'):
            hit = find_reg(cand_idx, r.get('registry_key') or '', r.get('registry_value') or '')
            if hit is None:
                missing += 1
            elif str(hit.get('data')) == str(r.get('data')):
                matched += 1
            else:
                different += 1
        elif r['kind'] == 'secedit':
            item = (r.get('secedit_item') or r.get('setting_name') or '')
            if '=' in item:
                item = item.split('=',1)[0]
            hit = cand_idx['sec'].get(item.strip().lower())
            if hit is None:
                missing += 1
            elif str(hit.get('data')) == str(r.get('data')):
                matched += 1
            else:
                different += 1
        elif r['kind'] == 'audit':
            hit = cand_idx['audit'].get((r.get('audit_guid') or '').lower())
            if hit is None:
                missing += 1
            elif str(hit.get('data')) == str(r.get('data')):
                matched += 1
            else:
                different += 1
        else:
            missing += 1
    return {'total': total, 'matched': matched, 'missing': missing, 'different': different,
            'match_pct': round(100.0 * matched / total, 1) if total else 0}


def overall(rows, categories):
    scored_cats = [c for c in categories if c.get('scored', True) and c['key'] != 'acct']
    # compute per-cat: 100 * sum(points)/sum(ms_points) where ms_points=2 per scored row
    by_cat = defaultdict(list)
    for r in rows:
        if r['points'] is None:
            continue
        by_cat[r['cat']].append(r['points'])
    cat_scores = {}
    for c in scored_cats:
        pts = by_cat.get(c['key'], [])
        if not pts:
            cat_scores[c['key']] = None
            continue
        ms_sum = 2.0 * len(pts)
        cat_scores[c['key']] = round(100.0 * sum(pts) / ms_sum, 1)
    wsum = sum(c['weight'] for c in scored_cats)
    overall = sum(cat_scores[c['key']] * c['weight'] for c in scored_cats if cat_scores[c['key']] is not None) / wsum
    return cat_scores, round(overall, 1)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--ms', required=True, help='MS baseline rules JSON')
    ap.add_argument('--candidate', required=True, help='Candidate rules JSON')
    ap.add_argument('--catalog', default='/workspace/gpo-benchmark/scoring/catalog-win11-26h2-v2.json')
    ap.add_argument('--label', default='candidate')
    ap.add_argument('--out')
    args = ap.parse_args()

    ms = json.loads(Path(args.ms).read_text())
    cand = json.loads(Path(args.candidate).read_text())
    cat = json.loads(Path(args.catalog).read_text())
    ms_idx = index_rules(ms)
    cand_idx = index_rules(cand)

    row_results = [score_row(s, cand_idx, ms_idx) for s in cat['settings']]
    cat_scores, ov = overall(row_results, cat['categories'])
    full = full_baseline_stats(ms, cand_idx)

    # MS self-score should be ~100
    report = {
        'label': args.label,
        'ms_baseline': ms.get('baseline_id'),
        'candidate': cand.get('baseline_id'),
        'high_impact': {
            'overall': ov,
            'categories': cat_scores,
            'rows': row_results,
        },
        'full_baseline_match': full,
        'candidate_gpos': sorted(cand_idx['gpos']),
        'ms_gpos': sorted(ms_idx['gpos']),
    }
    text = json.dumps(report, indent=2)
    if args.out:
        Path(args.out).write_text(text)
    # concise stdout
    print(f"=== {args.label} vs {ms.get('baseline_id')} ===")
    print(f"High-impact overall: {ov}  (MS reference = 100)")
    for k,v in cat_scores.items():
        print(f"  {k}: {v}")
    print(f"Full baseline: {full['matched']}/{full['total']} match, {full['missing']} missing, {full['different']} different ({full['match_pct']}%)")
    print('Row points:')
    for r in row_results:
        print(f"  {r['id']:>3}  pts={r['points']}  {r['status']:<22}  obs={r.get('observed')}  ms={r.get('ms')}")

if __name__ == '__main__':
    main()
