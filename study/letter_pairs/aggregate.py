# Offline controller calibration only. Reads public-domain books into memory
# and writes 676 aggregate counts per language. Never reads device input.
from pathlib import Path
import hashlib, json, re, urllib.request,unicodedata,collections
root=Path(__file__).parent
def counts(number):
    url=f'https://www.gutenberg.org/cache/epub/{number}/pg{number}.txt'
    with urllib.request.urlopen(url,timeout=15) as source:
        data=source.read(3000000)
    content=data.decode('utf-8-sig')
    body=re.split(r'^\*\*\* (?:START|END) OF [^\n]+',content,flags=re.M)[1]
    tokens=re.findall('[a-z]+',''.join(c for c in unicodedata.normalize('NFD',body.casefold()) if not unicodedata.combining(c)))
    counts=collections.Counter(t[i:i+2] for t in tokens for i in range(len(t)-1))
    assert sum(counts.values())>100000
    print(number,len(tokens),counts.total(),counts.most_common(10))
    return dict(url=url,sha256=hashlib.sha256(data).hexdigest(),pairs=counts)
if __name__=='__main__':
    tables=[counts(n) for n in (55752,1342)]
    (root/'counts.json').write_text(json.dumps(tables,sort_keys=True),encoding='utf-8')
