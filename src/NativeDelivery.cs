namespace DeskPilot;

internal sealed partial class Desktop
{
    internal sealed class ReleaseFailure(Exception inner):InvalidOperationException(
        "Windows could not confirm release of a key or button. Check the input device before continuing.",inner);

    // Single writer on the controller thread. Remember only releases still
    // owed by this request. Never infer ownership from system key state.
    internal sealed class NativeDelivery(CancellationToken stop,Func<Input[],uint> write)
    {
        readonly List<Input> owed=[];
        bool failed;
        internal int Held=>owed.Count;
        static bool Up(Input e)=>e.Kind==1?(e.KeyFlags&2)!=0:e.Kind==0&&e.MouseFlags is 4 or 16;
        static bool Match(Input a,Input b)=>a.Kind==b.Kind&&(a.Kind==1?
            a.Key==b.Key&&a.Character==b.Character&&a.KeyFlags==b.KeyFlags:a.MouseFlags==b.MouseFlags);

        void Delivered(Input e){
            if(Up(e)){
                int index=owed.FindLastIndex(u=>Match(u,e));
                if(index>=0)owed.RemoveAt(index);
                return;
            }
            if(e.Kind==1)e.KeyFlags|=2;
            else if(e.Kind==0&&e.MouseFlags is 2 or 8)e.MouseFlags*=2;
            else return;
            owed.Add(e);
        }
        internal void Send(Input[] batch){
            if(failed||stop.IsCancellationRequested){
                // A finally block may request more releases than the OS
                // accepted presses. Never release the operator's keys.
                if(!Array.TrueForAll(batch,Up)){
                    stop.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("Native delivery interrupted.");
                }
                var pending=new List<Input>(owed);
                var cleanup=new List<Input>();
                foreach(var e in batch){
                    int index=pending.FindLastIndex(u=>Match(u,e));
                    if(index<0)continue;
                    cleanup.Add(e);
                    pending.RemoveAt(index);
                }
                if(cleanup.Count==0)return;
                batch=cleanup.ToArray();
            }
            uint sent=write(batch);
            for(int i=0;i<batch.Length&&i<sent;i++)Delivered(batch[i]);
            if(sent!=batch.Length){
                failed=true;
                throw new InvalidOperationException("Windows blocked the input. Inspect partial work.");
            }
        }
        internal void Release(){
            if(owed.Count==0)return;
            failed=true;
            try{Send(Enumerable.Reverse(owed).ToArray());}
            catch(InvalidOperationException e){throw new ReleaseFailure(e);}
        }
    }
}
