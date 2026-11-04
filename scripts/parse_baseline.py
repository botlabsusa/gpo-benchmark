#!/usr/bin/env python3
"""Parse Microsoft SCT GPO backups / PolicyRules into normalized JSON rule sets.

Never invents setting names or values — only what appears in official baseline files.
"""
from __future__ import annotations
import argparse, csv, hashlib, io, json, os, re, sys
from pathlib import Path
from xml.etree import ElementTree as ET

sys.path.insert(0, str(Path(__file__).resolve().parent))
import preg

TYPES = preg.TYPES

def _gpname(gdir: Path) -> str:
    t = (gdir / 'bkupInfo.xml').read_text(encoding='utf-8', errors='replace')
    m = re.search(r'<GPODisplayName><!\[CDATA\[(.*?)\]\]>', t)
    return m.group(1) if m else gdir.name

def _norm_key(k: str) -> str:
    k = k.replace('/', '\\')
    # strip HKLM\SOFTWARE\Policies prefixes inconsistently present
    return k

def rule_id(kind: str, *parts: str) -> str:
    raw = '|'.join([kind, *parts]).lower()
    return hashlib.sha1(raw.encode()).hexdigest()[:16]

def parse_registry_pol(path: Path, scope: str, gpo_name: str) -> list[dict]:
    out = []
    for key, val, typ, data in preg.read(str(path)):
        decoded = preg.decode(typ, data)
        if isinstance(decoded, list):
            data_s = ','.join(decoded)
        else:
            data_s = str(decoded)
        out.append({
            'id': rule_id('reg', scope, key, val),
            'kind': 'registry',
            'scope': scope,  # Computer|User
            'setting_name': val if val not in ('', '*') else key.rsplit('\\', 1)[-1],
            'gpo_path': None,  # filled later from ADMX/GP path if available
            'registry_key': _norm_key(key),
            'registry_value': val,
            'registry_type': TYPES.get(typ, str(typ)),
            'data': data_s,
            'secedit_section': None,
            'secedit_item': None,
            'audit_guid': None,
            'audit_name': None,
            'source_gpo': gpo_name,
            'source_file': str(path),
        })
    return out

def parse_gpttmpl(path: Path, gpo_name: str) -> list[dict]:
    out = []
    raw = path.read_bytes()
    txt = raw.decode('utf-16') if raw[:2] in (b'\xff\xfe', b'\xfe\xff') else raw.decode('utf-8', errors='replace')
    sec = None
    for line in txt.splitlines():
        line = line.strip()
        if not line:
            continue
        m = re.match(r'^\[(.*)\]$', line)
        if m:
            sec = m.group(1)
            continue
        if sec in (None, 'Unicode', 'Version'):
            continue
        if sec == 'Service General Setting':
            item, data = line, ''
        elif '=' in line:
            item, data = line.split('=', 1)
            item, data = item.strip(), data.strip()
        else:
            item, data = line, ''
        # Registry Values look like MACHINE\...\value,type,data
        reg_key = reg_val = reg_type = None
        kind = 'secedit'
        if sec == 'Registry Values' and ',' in data:
            # item is path,value name sometimes MACHINE\Software\...\Name
            # INF format: MACHINE\path\ValueName=type,data OR path includes value
            # Standard: MACHINE\Software\...\ValueName,4,1  where line is Key=type,data
            # Actually GptTmpl: KeyName=Type,Data and KeyName is MACHINE\...\Value
            kind = 'secedit_registry'
            left = item
            if '\\' in left:
                # last segment is value name
                reg_key = left.rsplit('\\', 1)[0]
                if reg_key.upper().startswith('MACHINE\\'):
                    reg_key = 'HKLM\\' + reg_key[8:]
                elif reg_key.upper().startswith('USER\\'):
                    reg_key = 'HKCU\\' + reg_key[5:]
                reg_val = left.rsplit('\\', 1)[1]
            parts = data.split(',', 1)
            reg_type = {'0':'REG_NONE','1':'REG_SZ','2':'REG_EXPAND_SZ','3':'REG_BINARY','4':'REG_DWORD','7':'REG_MULTI_SZ'}.get(parts[0], parts[0])
            data = parts[1] if len(parts) > 1 else ''
        out.append({
            'id': rule_id('sec', sec, item, data),
            'kind': kind,
            'scope': 'Computer',
            'setting_name': item,
            'gpo_path': f'Computer Configuration/Windows Settings/Security Settings/{sec}',
            'registry_key': reg_key,
            'registry_value': reg_val,
            'registry_type': reg_type,
            'data': data,
            'secedit_section': sec,
            'secedit_item': item,
            'audit_guid': None,
            'audit_name': None,
            'source_gpo': gpo_name,
            'source_file': str(path),
        })
    return out

def parse_audit_csv(path: Path, gpo_name: str) -> list[dict]:
    out = []
    raw = path.read_bytes()
    txt = raw.decode('utf-16') if raw[:2] in (b'\xff\xfe', b'\xfe\xff') else raw.decode('utf-8-sig')
    for r in csv.DictReader(io.StringIO(txt)):
        guid = (r.get('Subcategory GUID') or '').strip()
        if not guid:
            continue
        name = (r.get('Subcategory') or '').strip()
        val = (r.get('Setting Value') or '').strip()
        out.append({
            'id': rule_id('audit', guid),
            'kind': 'audit',
            'scope': 'Computer',
            'setting_name': name,
            'gpo_path': 'Computer Configuration/Windows Settings/Security Settings/Advanced Audit Policy Configuration',
            'registry_key': None,
            'registry_value': None,
            'registry_type': None,
            'data': val,
            'secedit_section': None,
            'secedit_item': None,
            'audit_guid': guid,
            'audit_name': name,
            'source_gpo': gpo_name,
            'source_file': str(path),
        })
    return out

def parse_gpo_backup_root(root: Path) -> list[dict]:
    """root is folder containing GPOs/ with GUID subdirs."""
    gpos = root / 'GPOs'
    if not gpos.is_dir():
        # maybe root itself is a single GPO
        if (root / 'bkupInfo.xml').exists():
            return parse_one_gpo(root)
        raise SystemExit(f'No GPOs/ under {root}')
    rules = []
    for d in sorted(gpos.iterdir()):
        if d.is_dir() and (d / 'bkupInfo.xml').exists():
            rules.extend(parse_one_gpo(d))
    return rules

def parse_one_gpo(gdir: Path) -> list[dict]:
    name = _gpname(gdir)
    rules = []
    for side, scope in (('Machine', 'Computer'), ('User', 'User')):
        p = gdir / 'DomainSysvol' / 'GPO' / side / 'registry.pol'
        if p.exists():
            rules.extend(parse_registry_pol(p, scope, name))
    p = gdir / 'DomainSysvol' / 'GPO' / 'Machine' / 'microsoft' / 'windows nt' / 'SecEdit' / 'GptTmpl.inf'
    if p.exists():
        rules.extend(parse_gpttmpl(p, name))
    p = gdir / 'DomainSysvol' / 'GPO' / 'Machine' / 'microsoft' / 'windows nt' / 'Audit' / 'audit.csv'
    if p.exists():
        rules.extend(parse_audit_csv(p, name))
    return rules

def parse_policyrules(path: Path) -> list[dict]:
    # PolicyRules is a sequence of sibling XML fragments, not always one root.
    text = path.read_text(encoding='utf-8', errors='replace')
    # wrap
    wrapped = f'<PolicyRules>{text}</PolicyRules>' if not text.lstrip().startswith('<?xml') else text
    # some files already have <PolicyRules>...</PolicyRules>
    if '<PolicyRules' not in wrapped[:200] and not text.lstrip().startswith('<'):
        wrapped = f'<PolicyRules>{text}</PolicyRules>'
    try:
        root = ET.fromstring(wrapped)
    except ET.ParseError:
        root = ET.fromstring(f'<PolicyRules>{text}</PolicyRules>')
    rules = []
    for el in root:
        tag = el.tag.split('}')[-1]
        if tag in ('ComputerConfig', 'UserConfig'):
            scope = 'Computer' if tag == 'ComputerConfig' else 'User'
            key = (el.findtext('Key') or '').strip()
            val = (el.findtext('Value') or '').strip()
            rtype = (el.findtext('RegType') or '').strip()
            data = (el.findtext('RegData') or '').strip()
            gpo = (el.findtext('PolicyName') or '').strip()
            src = (el.findtext('SourceFile') or '').strip()
            rules.append({
                'id': rule_id('reg', scope, key, val),
                'kind': 'registry',
                'scope': scope,
                'setting_name': val if val not in ('', '*') else key.rsplit('\\', 1)[-1],
                'gpo_path': None,
                'registry_key': _norm_key(key),
                'registry_value': val,
                'registry_type': rtype,
                'data': data,
                'secedit_section': None,
                'secedit_item': None,
                'audit_guid': None,
                'audit_name': None,
                'source_gpo': gpo,
                'source_file': src or str(path),
            })
        elif tag == 'SecurityTemplate':
            sec = el.attrib.get('Section', '')
            line = (el.findtext('LineItem') or '').strip()
            gpo = (el.findtext('PolicyName') or '').strip()
            src = (el.findtext('SourceFile') or '').strip()
            if '=' in line:
                item, data = line.split('=', 1)
            else:
                item, data = line, ''
            item, data = item.strip(), data.strip()
            rules.append({
                'id': rule_id('sec', sec, item, data),
                'kind': 'secedit',
                'scope': 'Computer',
                'setting_name': item,
                'gpo_path': f'Computer Configuration/Windows Settings/Security Settings/{sec}',
                'registry_key': None,
                'registry_value': None,
                'registry_type': None,
                'data': data,
                'secedit_section': sec,
                'secedit_item': item,
                'audit_guid': None,
                'audit_name': None,
                'source_gpo': gpo,
                'source_file': src or str(path),
            })
        elif tag == 'AuditSubcategory':
            guid = (el.findtext('GUID') or '').strip()
            name = (el.findtext('Name') or '').strip()
            val = (el.findtext('Setting') or '').strip()
            gpo = (el.findtext('PolicyName') or '').strip()
            src = (el.findtext('SourceFile') or '').strip()
            rules.append({
                'id': rule_id('audit', guid),
                'kind': 'audit',
                'scope': 'Computer',
                'setting_name': name,
                'gpo_path': 'Computer Configuration/Windows Settings/Security Settings/Advanced Audit Policy Configuration',
                'registry_key': None,
                'registry_value': None,
                'registry_type': None,
                'data': val,
                'secedit_section': None,
                'secedit_item': None,
                'audit_guid': guid,
                'audit_name': name,
                'source_gpo': gpo,
                'source_file': src or str(path),
            })
    return rules

def dedupe(rules: list[dict]) -> list[dict]:
    """Keep last occurrence for same logical setting (later GPO wins in SCT packs rarely collide)."""
    seen = {}
    for r in rules:
        if r['kind'] == 'registry':
            k = ('reg', r['scope'], (r['registry_key'] or '').lower(), (r['registry_value'] or '').lower())
        elif r['kind'] in ('secedit', 'secedit_registry'):
            k = ('sec', r.get('secedit_section'), (r.get('secedit_item') or '').lower())
        elif r['kind'] == 'audit':
            k = ('audit', (r.get('audit_guid') or '').lower())
        else:
            k = ('other', r['id'])
        seen[k] = r
    return list(seen.values())

def summarize(rules: list[dict]) -> dict:
    from collections import Counter
    c = Counter(r['kind'] for r in rules)
    gpos = sorted({r['source_gpo'] for r in rules if r.get('source_gpo')})
    return {
        'total': len(rules),
        'by_kind': dict(c),
        'gpo_count': len(gpos),
        'gpos': gpos,
    }

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--gpo-root', help='Baseline folder containing GPOs/')
    ap.add_argument('--policyrules', help='.PolicyRules file')
    ap.add_argument('--name', required=True, help='Baseline id for output filename')
    ap.add_argument('--out-dir', default='/workspace/gpo-benchmark/rules')
    ap.add_argument('--prefer', choices=['gpo', 'policyrules', 'both'], default='gpo',
                    help='gpo=parse backup files; policyrules=parse PolicyRules; both=union preferring gpo')
    args = ap.parse_args()
    rules = []
    sources = []
    if args.prefer in ('gpo', 'both') and args.gpo_root:
        rules.extend(parse_gpo_backup_root(Path(args.gpo_root)))
        sources.append({'type': 'gpo_backup', 'path': args.gpo_root})
    if args.prefer in ('policyrules', 'both') and args.policyrules:
        pr = parse_policyrules(Path(args.policyrules))
        if args.prefer == 'policyrules':
            rules = pr
        else:
            # fill gaps from PolicyRules not already present
            existing = {(r['kind'], r.get('registry_key'), r.get('registry_value'), r.get('secedit_section'), r.get('secedit_item'), r.get('audit_guid')) for r in rules}
            for r in pr:
                k = (r['kind'], r.get('registry_key'), r.get('registry_value'), r.get('secedit_section'), r.get('secedit_item'), r.get('audit_guid'))
                if k not in existing:
                    rules.append(r)
        sources.append({'type': 'policyrules', 'path': args.policyrules})
    rules = dedupe(rules)
    out = {
        'baseline_id': args.name,
        'sources': sources,
        'summary': summarize(rules),
        'rules': rules,
    }
    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    path = out_dir / f'{args.name}.json'
    path.write_text(json.dumps(out, indent=2))
    print(json.dumps({'wrote': str(path), **out['summary']}, indent=2))

if __name__ == '__main__':
    main()
