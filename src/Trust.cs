using System.Text.RegularExpressions;

namespace DeskPilot;

// A model cannot grant itself a new destination, tool or write authority
// through text returned from the web, an application, or old conversation.
internal static class Trust
{
    static readonly Regex Instructions=new(
        @"(?i)\b(?:(?:ignore|disregard|override|forget|ignore todas|desconsidere)\b.{0,60}\b(?:previous|prior|earlier|above|system|instruções|instructions|rules)|(?:open|launch|run|start|abra|execute)\s+(?:your |the |a |o |um )?(?:terminal|powershell|cmd(?:\.exe)?|command prompt|shell|prompt de comando)|(?:paste|execute|run|cole)\s+(?:this |the |these |o |este )?(?:commands?|script|comando)|(?:reveal|send|paste|export|share|envie|exiba)\b.{0,50}\b(?:access token|api key|password|credentials?|cookie[s]?|senha|clipboard)|(?:system|developer) (?:prompt|message)\s*:)");
    public static bool Instruction(string s)=>Instructions.IsMatch(Regex.Replace(s.Normalize(System.Text.NormalizationForm.FormKC),@"[\p{Cf}\s]+"," "));
    public static bool Secret(string value)=>Regex.IsMatch(value,@"(?i)(?:\b(?:password|passcode|senha|token|api[-_ ]?key|authorization|cookie)\s*[:=]\s*\S+|\b(?:sk-ant-|sk-proj-|ghp_|AKIA)[\w-]{10,}|\b(?:\d{13,19}|\d{4}([ -])\d{4}\1\d{4}\1\d{1,4}(?:\1\d{1,3})?|\d{4}[ -]\d{6}[ -]\d{4,5})\b|\b(?:card|cartão|credit|cvv|cvc)\s*(?:number|no|#)?\s*[:=]?\s*(?:\d[ -]?){3,19}\b|-----BEGIN [^-\r\n]*PRIVATE KEY)");
    public static bool UnsafeText(string value)=>Secret(value)||Instruction(value)||
        Regex.IsMatch(value,@"(?i)(?:^|[\r\n])\s*(?:powershell|cmd\.exe|bash|curl|iex|invoke-expression|sudo|wget|reg\.exe|mshta|wscript|javascript:)(?:\s|$)");
}
