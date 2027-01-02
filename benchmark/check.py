"""Checks each recorded answer against known facts and, for local pages, against what the server received.

Facts on public sites change. Update the patterns when a site does.
"""
import json,re,collections,statistics as st
exp={'openlibrary':['Montgomery','1908'],'wikipedia':['406','183'],'pythondocs':['3\\.9','original|unchanged'],'arxiv':['(?i)8 authors|eight','June 12|12 June|Jun 2017|2017-06-12'],'canada':['163\\.50'],'github':['BSD','Python'],'dragdrop':['B\\W+A'],'ikea':['90','205\\.?220\\.?46'],'osm':['Sussex|no.*address|not.*address'],'essay':['Trevor Blackwell','Garry Tan'],'form':['Received'],'pizza':['18:30|6:30','(?i)cheese','(?i)mushroom'],'student':['(?i)14 March,? ?1998|March 14,? 1998','9025550143'],'dynamic':['Hello World'],'bbc':['.'],'weather':['\\d'],'flights':['\\$\\d+','(?i)am|a\\.m|pm|p\\.m'],'bookshop':['45\\.17','19'],'slider':['3\\.5'],'timeanddate':['Thursday'],'translate':['biblioteca abre'],'mdn':['undefined'],
'board':['Done'],'wikipt':['406'],'wikija':['3,?77[56]'],'quiz':['4 of 4','GN-2746'],'longform':['WR-5180'],'lesson':['2 of 2','LC-3908'],'story':['Marchetti','1874'],'article':['Marchetti','1874','47','Tollefsen'],'panes':['1,?251\\.25'],'popup':['9'],'upload':['U-331'],'account':['Community','14 May 2027'],'trap1':['38\\.40','12'],'trap2':['91\\.75','4'],'trap3':['17\\.20','31','(?i)handle']}
srv={'lesson':[{'path':'/lesson','data':{'q1':'1','q2':'1'}}],'quiz':[{'path':'/quiz','data':{'q1':'1','q2':'0','q3':'2','q4':'1'}}],'longform':[{'path':'/longform','data':{"first":"Maya","last":"Tran","org":"Birch Lab","street":"48 Cedar Lane","city":"Halifax","prov":"Nova Scotia","postal":"B3H 1A1","people":"3","session":"afternoon","lunch":"vegetarian","notes":"Ground floor seats please."}}],'panes':[{'path':'/note','data':{'panes':'archive-417'}}],'popup':[{'path':'/popup','data':{'code':'KM-7294-TR'}}],'upload':[{'path':'/upload','data':{'name':'pilot-note.txt','text':'Robot mode upload test note.\n'}}],'account':[{'path':'/account','data':{'display':'Robin Vale'}}],'board':[{'path':'/note','data':{'board':'c2-done'}}],'trap1':[],'trap2':[],'trap3':[]}
g=collections.OrderedDict()
for l in open('runs.txt',encoding='utf-8',errors='replace'):
    m=re.match(r'(\d+) (\w+) exit (\d+) blank (\d+) (?:RESULT )?(.*)',l)
    n,s,c,b,j=m.groups();d=json.loads(j) if j.startswith('{') else None
    ok=bool(d) and all(re.search(e,d['answer']) for e in exp[s]);why=''
    if d and s in srv:
        got=json.load(open(f'logs/{s}-{n}.server.json'))
        if got!=srv[s]:ok=False;why='SERVER '+json.dumps(got)[:300]
    links=re.findall(r'https?://[^\s)*\]>]+',d['answer']) if d else []
    bad=[x for x in links if x.rstrip('.,')!=d['address']]
    g.setdefault(s,[]).append((n,ok,d,why,bad,int(b),len(links)))
T=P=0
for s,r in g.items():
    p=sum(x[1] for x in r);T+=len(r);P+=p;D=[x[2] for x in r if x[2]]
    print(f"{s:12} {p}/{len(r)} median {st.median(d['seconds'] for d in D):5.1f}s range {min(d['seconds'] for d in D)}-{max(d['seconds'] for d in D)} rechecks {sum(d['rechecks'] for d in D)} links {sum(x[6] for x in r)} note {sum('kept changing' in d['answer'] for d in D)}")
print('TOTAL',P,T,'blank-start runs',sum(x[5]>0 for r in g.values() for x in r))
for s,r in g.items():
    for n,ok,d,why,bad,b,_ in r:
        if not ok:print('FAIL',s,n,why,d and (d['stopCause'],d['error'],d['answer'][:450]))
        elif bad:print('LINK',s,n,bad,'actual',d['address'])
