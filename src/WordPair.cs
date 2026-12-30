namespace DeskPilot;

internal sealed partial class Desktop
{
    // Lives for exactly one planner batch. A double-click alone never grants
    // permission to type. Bind the already focused control before mouse down.
    internal sealed class WordPair
    {
        readonly WordRequest goal;
        readonly WindowContext owner;
        readonly string literal;
        Field? editor;
        nint focus;
        WordRange? original,selected;
        Point point;
        bool attempted,consumed,checkedEntry;

        WordPair(WordRequest goal,WindowContext owner,string literal){
            this.goal=goal;this.owner=owner;this.literal=literal;
        }
        internal static WordPair? Plan(WordRequest? goal,WindowContext? owner,VisualAction[] actions,bool restricted){
            if(restricted||owner==null||goal==null||
               actions is not [{Op:"doubleClick"},{Op:"type",Value:{} value}]||
               value!=goal.Replacement||value.Any(char.IsSurrogate)||!goal.Allows(actions,false))return null;
            return new(goal,owner,value);
        }
        internal bool Attempted=>attempted;
        internal bool Bound=>original!=null&&!consumed;
        internal bool Selected=>Bound&&selected!=null;
        internal bool Consumed=>consumed;
        internal void Bind(WindowContext current,nint handle,Field field,Point at,WordRange? before){
            if(attempted)throw new InvalidOperationException("Word selection already started.");
            attempted=true;
            if(current!=owner||handle==0||!WordField(field)||field.Area.IsEmpty||before==null||
                before.Line.Length>WordDocumentLimit)return;
            focus=handle;editor=field;point=at;original=before;
        }
        void SameEditor(WindowContext current,nint handle,Field? field,Point at){
            if(editor==null||current!=owner||handle!=focus||point!=at||!WordField(field)||
               field!.RuntimeId!=editor!.RuntimeId||field.Identity!=editor.Identity||field.Area!=editor.Area)
                throw new Handoff("The editor changed during selection. Check the original field before continuing.");
        }
        internal void Require(WindowContext current,nint handle,Field? field,Point at){
            if(!Bound)throw new Handoff("The selection is no longer available.");
            SameEditor(current,handle,field,at);
        }
        internal void ConfirmFirst(WindowContext current,nint handle,Field? field,Point at,EntryStatus status){
            SameEditor(current,handle,field,at);
            if(!consumed||checkedEntry||status!=EntryStatus.Present)
                throw new Handoff("Cannot confirm the same word immediately before entry. No replacement sent.");
            checkedEntry=true;
        }
        internal void Seal(WindowContext current,nint handle,Field? field,Point at,WordRange? after){
            Require(current,handle,field,at);
            if(selected!=null||after==null||after.Line!=original!.Line||after.ValueTail!=original.ValueTail)
                throw new Handoff("The content changed during selection. Inspect the original field. No replacement sent.");
            if(after.Selected.Length==0)throw new Reobserve("No word selected yet. Check the current selection.");
            selected=after;
        }
        internal void Consume(WindowContext current,nint handle,Field? field,Point at,string value,WordRange? range){
            Require(current,handle,field,at);
            if(selected==null||range!=selected||value!=literal||!goal.MatchesInput(value))
                throw new Handoff("The word or selection changed before typing. No replacement sent.");
            consumed=true;
            // NarrowSelection still checks the ordinal, word edges, separator
            // and replacement. ProbeEntry rereads the narrowed range at key 0.
        }
    }

    async Task<WordRange?> PairSelection(WindowContext ctx,nint focus,Field field,Point point,bool optional=false){
        void Check(){
            stop.ThrowIfCancellationRequested();
            Guard(ctx.Window);
            CheckPointer(point);
            if(!ctx.Valid||KeyFocus(ctx.Window)!=focus||Cursor.Position!=point||!Hits(ctx.Window,point)||
               Hidden.Length!=0||AccessGate.Stuck(ctx.Pid)||Popups(ctx.Window).Count!=0)
                throw new Handoff("Editor interrupted during selection. No automatic replacement.");
        }
        Check();
        try{
            return await Task.Run(()=>ReadSelection(field.RuntimeId),stop).WaitAsync(TimeSpan.FromMilliseconds(500),stop);
        }catch(Reobserve)when(optional){return null;}
        catch(TimeoutException){throw new Reobserve("Cannot verify the word selection. Inspect the focused field.");}
        finally{Check();}
    }

    async Task BindWordPair(WordPair pair,WindowContext ctx,Field field,Point point){
        var focus=KeyFocus(ctx.Window);
        if(!pair.Attempted){
            WordRange? initial=null;
            if(focus!=0){
                // An unfocused editor needs a separate observation after the
                // double-click. Never bind it for the first time on click two.
                initial=await PairSelection(ctx,focus,field,point,optional:true);
            }
            pair.Bind(ctx,focus,field,point,initial);
        }else if(pair.Bound)pair.Require(ctx,focus,field,point);
    }

    async Task SealWordPair(WordPair pair,WindowContext ctx,Point point){
        var focus=KeyFocus(ctx.Window);
        var field=await Target(ctx);
        pair.Require(ctx,focus,field,point);
        var range=await PairSelection(ctx,focus,field,point);
        pair.Seal(ctx,focus,field,point,range);
    }
}
