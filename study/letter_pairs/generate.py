# Input contains frequency counts only. Regenerate the table without network.
from pathlib import Path
from string import ascii_lowercase as alphabet
import json
root=Path(__file__).parent
freq=json.loads((root/'counts.json').read_text(encoding='utf-8-sig'))
def band(pair):
    score=sum(d['pairs'].get(pair,0)/sum(d['pairs'].values()) for d in freq)*10000/len(freq)
    return sum(score>=threshold for threshold in (2,10,30,75))
rows=[''.join(str(band(a+b)) for b in alphabet) for a in alphabet]
table='\n'.join('        "'+row+'", // '+c for c,row in zip(alphabet,rows))
code='''namespace DeskPilot;

// Equal-weight PT and EN digraph bands per 10,000 adjacent letters.
// Source counts, book editions and generator are in study/letter_pairs.
// A coarse prior for ordinary prose, never trained on operator input.
internal static class LetterPairs
{
    static readonly string[] Bands=[
        // abcdefghijklmnopqrstuvwxyz
'''+table+'''
    ];
    internal static double Factor(char first,char next){
        if(!char.IsAsciiLetterLower(first)||!char.IsAsciiLetterLower(next)||first==next)return 1;
        return Bands[first-'a'][next-'a'] switch{
            '4'=>.89, '3'=>1.00, '2'=>1.12, '1'=>1.23, _=>1.35
        };
    }
}
'''
if __name__=='__main__':
    out=root.parent.parent/'src/LetterPairs.cs'
    if out.exists():
        assert out.read_text(encoding='utf-8')==code
        print('Verified all 676 bands')
    else:out.write_text(code,encoding='utf-8',newline='\n')
