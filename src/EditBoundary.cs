using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace DeskPilot;
internal sealed partial class Desktop
{
    internal WordRequest? RequestedWord{get;init;}
    internal bool PreserveWordEdges{get;init;}
    internal bool RequireSelectedWord{get;init;}
    internal static bool NarrowEdit(string request)=>(SessionBehavior.Classify(request)==AttentionTask.Edit||
        InputRules.Has(request,@"substituir|troque"))&&
        (InputRules.Scope(request,true).PreserveOthers||InputRules.Has(request,@"only|preserve|keep the rest|apenas|somente|preserv\w*"))&&
        !InputRules.Has(request,@"whitespace|spacing|spaces?|delimiter|espa[cç]os?|prefix|suffix|substring|prefixo|sufixo");
    internal static bool SingleWordEdit(string request)=>NarrowEdit(request)&&
        InputRules.Has(request,@"replace\s+(?:only\s+)?(?:(?:the|this|that|one|selected|first|last|second)\s+){0,3}word|(?:substitua|substituir|troque)\s+(?:(?:apenas|somente|a|esta|essa|uma|primeira|segunda|\u00faltima)\s+){0,3}palavra");
    static bool Mark(Rune rune)=>Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark
        or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
    static bool Joiner(char c)=>c is '-' or '\'' or '\u2019' or '\u2010' or '\u2011' or '_';
    internal static bool Word(string value){
        if(value.Length is 0 or >80)return false;
        bool baseSeen=false;
        foreach(var rune in value.EnumerateRunes()){
            if(Rune.IsLetterOrDigit(rune))baseSeen=true;
            else if(!baseSeen)return false;
            else if(rune.IsBmp&&Joiner((char)rune.Value))baseSeen=false;
            else if(!Mark(rune))return false;
        }
        return baseSeen;
    }
    internal static bool WordReplacement(string value)=>Word(value)||value.EndsWith(' ')&&Word(value[..^1]);
    // Never normalize the stored text. Combining marks and separators must
    // survive byte-for-byte in the UIA projection. Nothing is logged.
    internal const int WordDocumentLimit=8192;
    internal sealed record WordRange(string Left,string Selected,string Right,string ValueTail=""){
        internal string Line=>Left+Selected+Right;
        internal WordRange Narrowed=>new(Left,Selected[..^1],Selected[^1]+Right,ValueTail);
        static bool Space(char c)=>c is ' ' or '\u00a0' or '\u202f';
        static bool Edge(ReadOnlySpan<char> span,bool left,out Rune rune)=>
            (left?Rune.DecodeLastFromUtf16(span,out rune,out _):Rune.DecodeFromUtf16(span,out rune,out _))
            ==System.Buffers.OperationStatus.Done;
        static bool Attached(ReadOnlySpan<char> side,bool left){
            if(side.IsEmpty)return false;
            if(!Edge(side,left,out var rune))return true;
            // A discretionary hyphen and invisible join controls can split
            // a displayed word without being part of the requested literal.
            if(rune.Value is 0x00ad or 0x200c or 0x200d or 0x2060||
               Rune.GetUnicodeCategory(rune)==UnicodeCategory.ConnectorPunctuation)return true;
            if(rune.IsBmp&&Joiner((char)rune.Value)){
                if(side.Length==1)return false;
                if(!Edge(left?side[..^1]:side[1..],left,out rune))return true;
            }
            return Rune.IsLetterOrDigit(rune)||Mark(rune);
        }
        static bool NumericSeparator(char c)=>c is ',' or '.' or '\u066b' or '\u066c'
            or '\u00a0' or '\u202f' or '\u2007' or '\u2009' or '\uff0c' or '\uff0e';
        static bool Digit(ReadOnlySpan<char> part,bool left)=>Edge(part,left,out var r)&&Rune.IsDigit(r);
        static bool NumberEdge(ReadOnlySpan<char> left,string word,ReadOnlySpan<char> right)=>
            left.Length>1&&NumericSeparator(left[^1])&&Digit(left[..^1],true)&&Digit(word,false)||
            right.Length>1&&NumericSeparator(right[0])&&Digit(right[1..],false)&&Digit(word,true);
        internal static bool Whole(ReadOnlySpan<char> left,string word,ReadOnlySpan<char> right)=>
            !Attached(left,true)&&!Attached(right,false)&&!NumberEdge(left,word,right);
        internal string CheckedLiteral(string value){
            if(value.EndsWith(' ')){
                if(Right.Length==0||!Space(Right[0]))
                    throw new Reobserve("Use only the replacement word. No matching space was verified.");
                value=value[..^1];
            }
            if(Left.Length+value.Length+Right.Length>WordDocumentLimit)
                throw new Reobserve("The result exceeds the text verification limit. No text sent.");
            return value;
        }
        // Only shrink a verified trailing separator, one UIA unit at a time.
        // Keep punctuation and spacing in the original document throughout.
        static bool Paired(char first,char last)=>(first,last) is
            ('(',')') or ('[',']') or ('{','}') or ('“','”') or ('‘','’') or ('«','»') or ('"','"') or ('\'','\'');
        static bool Punctuation(char c)=>c is ',' or '.' or ';' or ':' or '!' or '?';
        internal int TrimCount()=>TrimCount(false);
        internal int TrimCount(bool explicitWord){
            int i=Selected.Length;
            while(i>0&&Space(Selected[i-1]))i--;
            bool outside=i>0&&Punctuation(Selected[i-1]);
            if(outside)i--;
            // Only a bound word request can narrow a matched closing
            // delimiter. Verify the candidate and its rank before any key.
            if(explicitWord&&i>0&&Left.Length>0&&Paired(Left[^1],Selected[i-1])){
                i--;
                if(!outside&&i>0&&Punctuation(Selected[i-1]))i--;
            }
            if(i==0||!Word(Selected[..i]))return -1;
            string after=Selected[i..]+Right;
            if(Selected.Length-i>4||Attached(Left,true)||Attached(after,false))
                throw new Reobserve("Select the whole word without adjoining characters. No text sent.");
            if(NumberEdge(Left,Selected[..i],after))
                throw new Reobserve("A number crosses the selection boundary. No text sent.");
            return Selected.Length-i;
        }
        internal EntryStatus Progress(WordRange current,string? replacement,int count){
            if(count==0)return current==this?EntryStatus.Present:EntryStatus.Mismatch;
            if(replacement==null||count>replacement.Length||current.ValueTail!=ValueTail)return EntryStatus.Mismatch;
            if(current==this)return EntryStatus.Pending;
            if(current.Selected.Length!=0||current.Right!=Right||!current.Left.StartsWith(Left,StringComparison.Ordinal))
                return EntryStatus.Mismatch;
            return EntryProgress(replacement,count,current.Left[Left.Length..]);
        }
    }

    internal static WordRange? ReadWord(AutomationElement node)=>ReadRange(node,false,false);
    internal static bool EmptyBrowserMarker(string actual,string line,string selection,string framework)=>
        actual==""&&line=="\ufffc"&&selection==""&&framework=="Chrome";
    // Chromium projects an empty field's hint as document text. The empty value
    // is authoritative. Range operations can clip the projection to its first
    // character, so accept the start of the declared hint and nothing else.
    internal static bool EmptyBrowserHint(string actual,string line,string selection,string framework,string? name,string? help)=>
        actual==""&&line!=""&&selection==""&&framework=="Chrome"&&
        (name?.StartsWith(line,StringComparison.Ordinal)==true||help?.StartsWith(line,StringComparison.Ordinal)==true);
    internal static WordRange? ReadRange(AutomationElement node,bool transfer,bool allowReadOnly,bool allowEmptyBrowser=false,bool allowHint=false){
        var type=node.Current.ControlType;
        if(type!=ControlType.Edit&&type!=ControlType.Document||node.Current.IsPassword||!node.Current.IsEnabled||
           !node.TryGetCurrentPattern(TextPattern.Pattern,out var raw)||raw is not TextPattern pattern||
           !node.TryGetCurrentPattern(ValuePattern.Pattern,out var data)||data is not ValuePattern value||
           !allowReadOnly&&value.Current.IsReadOnly)return null;
        const int limit=WordDocumentLimit;
        var doc=pattern.DocumentRange;
        if(transfer&&doc.GetText(limit+1).Length>limit)return null;
        var selections=pattern.GetSelection();
        if(selections.Length!=1)throw new Reobserve("A single text selection is required.");
        var selected=selections[0];
        var word=selected.GetText(transfer?limit+1:85);
        if(!transfer&&word.Length>84)throw new Reobserve("Inspect the long selection before editing.");
        var left=doc.Clone();
        left.MoveEndpointByRange(TextPatternRangeEndpoint.End,selected,TextPatternRangeEndpoint.Start);
        var right=doc.Clone();
        right.MoveEndpointByRange(TextPatternRangeEndpoint.Start,selected,TextPatternRangeEndpoint.End);
        var result=new WordRange(left.GetText(limit+1),word,right.GetText(limit+1));
        string line=result.Line;
        if(line.Length>limit||doc.GetText(limit+1)!=line)
            throw new Reobserve("The selection changed or exceeds the text verification limit.");
        var actual=value.Current.Value;
        // Some Windows providers include one terminal paragraph mark only
        // in ValuePattern. Require the same convention at each later read.
        if(actual==line+"\r")return result with{ValueTail="\r"};
        // Chromium can expose one object marker for an empty edit. Only the
        // initial insertion probe may fall back to monitored empty-field entry.
        if(allowEmptyBrowser&&transfer&&!allowReadOnly&&type==ControlType.Edit&&actual==""&&
           (EmptyBrowserMarker(actual,line,word,node.Current.FrameworkId)||
            allowHint&&EmptyBrowserHint(actual,line,word,node.Current.FrameworkId,node.Current.Name,node.Current.HelpText))&&
           selected.CompareEndpoints(TextPatternRangeEndpoint.Start,selected,TextPatternRangeEndpoint.End)==0&&
           doc.GetChildren().Length==0&&node.Current.HasKeyboardFocus&&!node.Current.IsOffscreen&&
           value.Current.Value=="")return new WordRange("","","");
        if(actual!=line)throw new Reobserve("Text and selection disagree. Check the editor.");
        return result;
    }

    static WordRange? ReadSelection(string id,bool transfer=false,bool allowReadOnly=false){
        try{
            var node=AutomationElement.FocusedElement;
            if(node==null||string.Join(".",node.GetRuntimeId()??[])!=id||node.Current.IsPassword||
               !node.Current.HasKeyboardFocus||!node.Current.IsEnabled||node.Current.IsOffscreen)
                throw new Reobserve("The selection lost focus. No text sent.");
            return ReadRange(node,transfer,allowReadOnly);
        }catch(Exception e)when(e is ElementNotAvailableException or InvalidOperationException or COMException){
            throw new Reobserve("Cannot verify the selected text. No text sent.");
        }
    }
    internal static Task<WordRange?> NarrowSelection(Func<Task<WordRange?>> read,Func<Task> shorten,bool requireWord)=>
        NarrowSelection(read,shorten,requireWord,null);
    internal static async Task<WordRange?> NarrowSelection(Func<Task<WordRange?>> read,Func<Task> shorten,bool requireWord,WordRequest? request){
        var range=await read();
        int units;
        try{units=range?.TrimCount(request!=null)??-1;}
        catch(Reobserve)when(request!=null&&range!=null){
            throw new Reobserve(request.Mismatch(range)??"Check the requested word boundaries. No edit sent.");
        }
        if(units<0){
            if(request!=null&&range!=null&&request.Mismatch(range) is {} reason)throw new Reobserve(reason);
            if(requireWord||request!=null)throw new Reobserve("Select one complete word before replacing it. No text sent.");
            return null;
        }
        if(request!=null){
            var candidate=range!;
            for(int i=0;i<units;i++)candidate=candidate.Narrowed;
            if(request.Mismatch(candidate) is {} problem)throw new Reobserve(problem);
        }
        for(int i=0;i<units;i++){
            var expected=range!.Narrowed;
            await shorten();
            long deadline=Environment.TickCount64+250;
            var check=await read();
            while(check==range&&Environment.TickCount64<deadline)check=await read();
            if(check!=expected)
                throw new Reobserve("Selection direction or text changed. Select the word alone. No text sent.");
            range=check;
        }
        return range;
    }

    async Task<WordRange?> CheckWord(WindowContext owner,Field field,nint focus,Action ready,WordPair? pair,string literal){
        var point=Cursor.Position;
        var id=field.RuntimeId;
        void Same(){
            ready();
            if(Cursor.Position!=point)throw new OperatorIntervention("Pointer moved during selection check.");
        }
        bool first=true;
        async Task<WordRange?> Read(){
            try{
                var range=await Task.Run(()=>ReadSelection(id),stop).WaitAsync(TimeSpan.FromMilliseconds(500),stop);
                if(first&&pair!=null){
                    if(!owner.Valid||Hidden.Length!=0||Popups(owner.Window).Count!=0)
                        throw new Handoff("The original editor is no longer available.");
                    pair.Consume(owner,focus,field,point,literal,range);
                }
                first=false;
                return range;
            }
            catch(TimeoutException){throw new Reobserve("Selection unavailable. Verify both word boundaries.");}
            finally{Same();}
        }
        long start=0;
        async Task Shorten(){
            if(start==0)start=InteractionTiming.Now;
            await Chord(owner.Window,Chords.All["shift+left"],focus,id,()=>{
                if(!owner.Alive||Cursor.Position!=point)throw new InteractionChangedException("Selection interrupted.");
            });
        }
        var result=await NarrowSelection(Read,Shorten,RequireSelectedWord,RequestedWord);
        if(start!=0)Metrics.Record("word-edge",start);
        return result;
    }
}
