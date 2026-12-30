namespace DeskPilot;

// Equal-weight PT and EN digraph bands per 10,000 adjacent letters.
// Source counts, book editions and generator are in study/letter_pairs.
// A coarse prior for ordinary prose, never trained on operator input.
internal static class LetterPairs
{
    static readonly string[] Bands=[
        // abcdefghijklmnopqrstuvwxyz
        "03332120301434321444131021", // a
        "20003000110200200210200010", // b
        "40203003201100400202200010", // c
        "30014000300000400110100010", // d
        "31332221310434121443221222", // e
        "20002200200100300201100000", // f
        "20002002200101200210200000", // g
        "40004000300000300102100000", // h
        "31332220101334311344120102", // i
        "20001000000000100000100000", // j
        "00002001100001000000000000", // k
        "30023112301310300011110020", // l
        "42004000300010320210200020", // m
        "30343133201102300024110010", // n
        "12221310201234220443422000", // o
        "30003001200200320311100000", // p
        "00000000000000000000400000", // q
        "40224110300112301222110020", // r
        "30204103300010320034200000", // s
        "40004004300100400312301010", // t
        "21224020200332010333010000", // u
        "30004000300000200100000000", // v
        "30002002200001200000000000", // w
        "10101000100000010001000100", // x
        "00011000000000200011000000", // y
        "20002000100000000000000000", // z
    ];
    internal static double Factor(char first,char next){
        if(!char.IsAsciiLetterLower(first)||!char.IsAsciiLetterLower(next)||first==next)return 1;
        return Bands[first-'a'][next-'a'] switch{
            '4'=>.89, '3'=>1.00, '2'=>1.12, '1'=>1.23, _=>1.35
        };
    }
}
