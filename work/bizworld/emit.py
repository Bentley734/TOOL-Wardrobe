import re,collections,os
from pathlib import Path
root=Path('work/bizworld')
lookup={}
for f in ['first','second','third','fourth','other','extra']:
 for row in (root/(f+'.tsv')).read_text(encoding='utf-8-sig').splitlines():
  k,p,id,h,model,slot,w,y,dx,mips=row.split('\t')
  lookup[k]=(p,id,w,y,model)
spec=(root/'spec.txt').read_text(encoding='utf-8-sig').strip()
used={}
aliases={}
for s in spec.split('\n\n'):
 lines=s.strip().splitlines()
 name,*aka=lines[0].split('|')
 aliases[name]=aka
 for line in lines[1:]:
  kind,title,keys=line.split('|')
  for k in keys.split():
   if k not in lookup:print("MISSING",name,k)
   if k in used:print("DUPLICATE",name,k)
   used[k]=(name,kind,title)
print('assets:',len(used),'brands:',len(aliases))
import textwrap
from itertools import groupby
rows=[]
consts={}
quote=lambda s: '"'+s.replace('"','\\"')+'"'
for (name,kind,title),keys in groupby(used,key=used.get):
 parts=[]
 for k in keys:
  p,id,w,h,_=lookup[k]
  code=k[:2].upper()
  consts[code]=p
  parts.append(f'({code},{id},{w},{h})')
 row='        Add('+','.join(map(quote,(name,kind,title)))+','
 if len(row)+sum(len(s)+1 for s in parts)>126:row+='\n            '
 rows.append(row+','.join(parts)+');')
csharp=(root/'template.txt').read_text(encoding='utf-8-sig')
adnames=(root/'adnames.txt').read_text(encoding='utf-8-sig').strip().split('|')
ads=textwrap.fill(', '.join(map(quote,adnames)),width=112,initial_indent='            ', subsequent_indent='            ')
ads='\n'.join(['            '+','.join(map(quote,adnames[i:i+4]))+',' for i in range(0,len(adnames),4)])
for key,value in {
'ADS':ads,
'ALIASES':'\n'.join('        Register('+','.join(map(quote,[name]+labels))+');' for name,labels in aliases.items() if labels),
'CONSTS':'\n'.join('    private const string '+k+'='+quote(p)+';' for k,p in sorted(consts.items())),
'ENTRIES':'\n\n'.join('\n'.join(g) for _,g in groupby(rows,key=lambda s:s.split(',')[0]))
}.items(): csharp=csharp.replace('%%'+key+'%%',value)
for path in ('Editor/WorldBusiness.cs','../Threadline/Editor/WorldBusiness.cs'):
 Path(path).write_text(csharp.strip()+'\n',encoding='utf-8')
