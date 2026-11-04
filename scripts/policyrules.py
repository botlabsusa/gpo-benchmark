"""Generate PolicyAnalyzer .PolicyRules lines from a GPO backup folder (registry.pol, GptTmpl.inf, audit.csv)."""
import os,re,csv,io,glob
from xml.sax.saxutils import escape
import preg
def _gpname(gdir):
    t=open(os.path.join(gdir,'bkupInfo.xml'),encoding='utf-8').read()
    return re.search(r'<GPODisplayName><!\[CDATA\[(.*?)\]\]>',t).group(1)
def _regdata(t,d):
    v=preg.decode(t,d)
    if isinstance(v,list): return ''.join(s+'\\0' for s in v) if False else ','.join(v)
    return str(v)
def lines_for(gdir,srcprefix):
    gid=os.path.basename(gdir.rstrip('/')); name=_gpname(gdir); out=[]
    sp=lambda rel: escape(srcprefix+'\\'+gid+'\\'+rel.replace('/','\\'))
    for side,tag in (('Machine','ComputerConfig'),('User','UserConfig')):
        p=os.path.join(gdir,'DomainSysvol/GPO',side,'registry.pol')
        if os.path.exists(p):
            for k,v,t,d in preg.read(p):
                out.append(f'<{tag}><Key>{escape(k)}</Key><Value>{escape(v)}</Value><RegType>{preg.TYPES.get(t,t)}</RegType><RegData>{escape(_regdata(t,d))}</RegData><SourceFile>{sp("DomainSysvol/GPO/"+side+"/registry.pol")}</SourceFile><PolicyName>{escape(name)}</PolicyName></{tag}>')
    p=os.path.join(gdir,'DomainSysvol/GPO/Machine/microsoft/windows nt/SecEdit/GptTmpl.inf')
    if os.path.exists(p):
        sec=None
        for l in open(p,'rb').read().decode('utf-16').splitlines():
            l=l.strip()
            if not l: continue
            m=re.match(r'^\[(.*)\]$',l)
            if m: sec=m.group(1); continue
            if sec in ('Unicode','Version'): continue
            if '=' in l and sec!='Service General Setting':
                a,b=l.split('=',1); l=a.strip()+'='+b.strip()
            out.append(f'<SecurityTemplate Section="{escape(sec)}"><LineItem>{escape(l,{chr(34):"&quot;"})}</LineItem><SourceFile>{sp("DomainSysvol/GPO/Machine/microsoft/windows nt/SecEdit/GptTmpl.inf")}</SourceFile><PolicyName>{escape(name)}</PolicyName></SecurityTemplate>')
    p=os.path.join(gdir,'DomainSysvol/GPO/Machine/microsoft/windows nt/Audit/audit.csv')
    if os.path.exists(p):
        raw=open(p,'rb').read()
        txt=raw.decode('utf-16') if raw[:2] in (b'\xff\xfe',b'\xfe\xff') else raw.decode('utf-8-sig')
        for r in csv.DictReader(io.StringIO(txt)):
            if not r.get('Subcategory GUID'): continue
            out.append(f'<AuditSubcategory><GUID>{r["Subcategory GUID"]}</GUID><Name>{escape(r["Subcategory"])}</Name><Setting>{r["Setting Value"]}</Setting><SourceFile>{sp("DomainSysvol/GPO/Machine/microsoft/windows nt/Audit/audit.csv")}</SourceFile><PolicyName>{escape(name)}</PolicyName></AuditSubcategory>')
    return out
