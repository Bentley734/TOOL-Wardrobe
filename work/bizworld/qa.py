import re,sys,pathlib,collections,subprocess
from pathlib import Path
cwd=Path("work/bizworld")
sets=collections.defaultdict(dict)
exp=re.compile(sys.argv[1])
for l in open("work/WorldModels/world.tsv"):
 pack,n,h,name,asset,slot,shader,m=l.strip().split("\t")
 if pack.split("_")[1] not in ("props","maps","interiors"):continue
 if exp.search(name) and re.search(r'diffuse|color|emissive|name-only|albedo|^$',slot):
  sets[pack].setdefault(n,(h,name,slot))
if len(sys.argv)>3:
 for dar in sys.argv[3].split(","):
  d={"i":"interiors","p":"props","m":"maps"}[dar[0]]
  pack="ttdb_"+d+"_"+dar[1]+"_"+("7" if dar[0]=="m" else "3")+".ttpf"
  sets[pack].setdefault(dar[2:],("","manual",""))
print(sum(len(v) for v in sets.values()))
with open(cwd/(sys.argv[2]+".tsv"),"w") as target:
 for pack,rows in sorted(sets.items()):
  folder=cwd/pack
  group=pack.split("_")[1]
  g=group[0]+pack.split("_")[2]
  file=Path("../data/ttdb")/group/pack
  if not (cwd/(pack+".list")).exists():subprocess.run(["Editor/wardrobe.exe","world-list",file,cwd/(pack+".list")],check=True)
  allowed={l.split("\t")[0]:l.strip().split("\t")[1:] for l in open(cwd/(pack+".list"))}
  wanted=[]
  for k,(h,n,s) in rows.items():
   if k not in allowed:continue
   print(g+k,pack,k,h,n,s,*allowed[k],file=target,sep="\t")
   if not (folder/(k+".png")).exists():wanted.append(k)
  if wanted:subprocess.run(["Editor/wardrobe.exe","world-thumbs",file,folder,",".join(wanted)],check=True)

