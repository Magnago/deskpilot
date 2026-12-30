using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace DeskPilot;

// Local-only evidence. No pixels, paths, field labels or text are added to
// planner receipts. Exact comparison is deliberately limited to native scale.
internal sealed class PasteEvidence
{
    internal enum Count { None, One, Multiple, Inconclusive }
    readonly int width,height,anchor;
    readonly byte[] pixels;
    internal PasteEvidence(Bitmap source):this(source,default){}
    internal PasteEvidence(Bitmap source,CancellationToken stop){
        width=checked(source.Width*3);
        height=source.Height;
        pixels=Rgb(source,stop);
        // Start with a visually distinctive row. Uniform margins are common.
        int best=-1;
        for(int y=0;y<height;y++){
            stop.ThrowIfCancellationRequested();
            int score=0;
            for(int i=y*width+3;i<(y+1)*width;i+=3)
                if(!pixels.AsSpan(i,3).SequenceEqual(pixels.AsSpan(i-3,3)))score++;
            if(score>best){best=score;anchor=y;}
        }
        // A header, footer or separator may be the only contrast. When
        // every row is solid, start with the less common group of rows.
        if(best==0){
            int same=1,other=0;
            for(int y=1;y<height;y++){
                stop.ThrowIfCancellationRequested();
                if(pixels.AsSpan(y*width,3).SequenceEqual(pixels.AsSpan(0,3)))same++;
                else other=y;
            }
            if(same>height/2)anchor=other;
        }
    }
    static byte[] Rgb(Bitmap image,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        int row=checked(image.Width*3);
        var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{return CopyRows(data,row,stop);}
        finally{image.UnlockBits(data);}
    }
    static byte[] CopyRows(BitmapData data,int row,CancellationToken stop){
        var result=new byte[checked(row*data.Height)];
        for(int y=0;y<data.Height;y++){
            stop.ThrowIfCancellationRequested();
            Marshal.Copy(data.Scan0+(nint)y*data.Stride,result,y*row,row);
        }
        return result;
    }
    internal Count Find(Bitmap field,CancellationToken stop=default)=>Find(field,out _,stop);
    internal Count Find(Bitmap field,out Rectangle match,CancellationToken stop=default){
        match=Rectangle.Empty;
        stop.ThrowIfCancellationRequested();
        int stride=checked(field.Width*3);
        if(width>stride||height>field.Height)return Count.None;
        int size=checked(stride*field.Height);
        var data=field.LockBits(new Rectangle(Point.Empty,field.Size),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try{return Scan(data,stride,size,out match,stop);}
        finally{field.UnlockBits(data);}
    }
    Count Scan(BitmapData data,int stride,int size,out Rectangle match,CancellationToken stop){
        match=Rectangle.Empty;
        Rectangle candidate=Rectangle.Empty;
        var line=pixels.AsSpan(anchor*width,width);
        // Keep only two rows in managed memory in the common case. The
        // bounded fallback copies from the same locked frame, never a repaint.
        var buffer=new byte[stride];
        var candidateRow=new byte[width];
        // Switch early when repeating bands force the same rows to be
        // copied many times. Even two disjoint matches fit this budget.
        long budget=2L*size+1_000_000;
        bool found=false;
        for(int y=0;y<=data.Height-height;y++){
            stop.ThrowIfCancellationRequested();
            Marshal.Copy(data.Scan0+(nint)(y+anchor)*data.Stride,buffer,0,stride);
            var row=buffer.AsSpan();
            for(int x=0;x<=stride-width;){
                int next=row[x..].IndexOf(line);
                if(next<0)break;
                x+=next;
                if((budget-=width)<0)return FindTiles(CopyRows(data,stride,stop),stride,out match,stop);
                if(x%3==0){
                    bool equal=true;
                    for(int j=0;j<height;j++){
                        if(j==anchor)continue;
                        if((j&63)==0)stop.ThrowIfCancellationRequested();
                        if((budget-=width)<0)return FindTiles(CopyRows(data,stride,stop),stride,out match,stop);
                        Marshal.Copy(data.Scan0+(nint)(y+j)*data.Stride+x,candidateRow,0,width);
                        if(!candidateRow.AsSpan().SequenceEqual(pixels.AsSpan(j*width,width))){
                            equal=false;break;
                        }
                    }
                    if(equal){
                        if(found)return Count.Multiple;
                        candidate=new Rectangle(x/3,y,width/3,height);
                        found=true;
                    }
                }
                x+=3-x%3;
            }
        }
        if(found)match=candidate;
        return found?Count.One:Count.None;
    }
    // Scan each row once using rolling column and rectangle sums. Overflow
    // wraps identically for both bitmaps. These sums only reject candidates.
    // A match always requires exact native-size bytes for every row.
    Count FindTiles(byte[] area,int stride,out Rectangle match,CancellationToken stop){
        match=Rectangle.Empty;
        const ulong vertical=1000003,horizontal=1000033;
        static ulong Power(ulong factor,int n){
            ulong value=1;
            for(int i=0;i<n;i++)value=unchecked(value*factor);
            return value;
        }
        static ulong Pixel(byte[] data,int i)=>(uint)(data[i]|data[i+1]<<8|data[i+2]<<16);
        int w=width/3,columns=stride/3;
        ulong dropY=Power(vertical,height),dropX=Power(horizontal,w);
        ulong wanted=0;
        for(int j=0;j<height;j++){
            stop.ThrowIfCancellationRequested();
            ulong row=0;
            for(int i=j*width;i<(j+1)*width;i+=3)row=unchecked(row*horizontal+Pixel(pixels,i));
            wanted=unchecked(wanted*vertical+row);
        }
        var sums=new ulong[columns];
        long budget=8L*area.Length+1_000_000;
        Rectangle candidate=Rectangle.Empty;
        for(int bottom=0;bottom<area.Length/stride;bottom++){
            stop.ThrowIfCancellationRequested();
            int top=bottom-height+1;
            ulong tile=0;
            for(int x=0;x<columns;x++){
                int i=bottom*stride+x*3;
                ulong col=unchecked(sums[x]*vertical+Pixel(area,i));
                if(top>0)col=unchecked(col-dropY*Pixel(area,i-height*stride));
                sums[x]=col;
                if(top<0)continue;
                tile=unchecked(tile*horizontal+col);
                if(x>=w)tile=unchecked(tile-dropX*sums[x-w]);
                if(x+1<w||tile!=wanted)continue;
                int left=x+1-w;
                bool equal=true;
                for(int j=0;j<height;j++){
                    if((j&63)==0)stop.ThrowIfCancellationRequested();
                    if((budget-=width)<0)return Count.Inconclusive;
                    if(!area.AsSpan((top+j)*stride+left*3,width).SequenceEqual(pixels.AsSpan(j*width,width))){
                        equal=false;
                        break;
                    }
                }
                if(!equal)continue;
                if(!candidate.IsEmpty)return Count.Multiple;
                candidate=new Rectangle(left,top,w,height);
            }
        }
        match=candidate;
        return match.IsEmpty?Count.None:Count.One;
    }
}

internal sealed partial class Desktop
{
    // Inspect accessible text only in the focused, verified draft. Discard
    // the bounded local sample on return. Do not put its contents in receipts.
    // Windows text providers need not count UTF-16 code units as characters.
    // Compare provider distances separately from the exact text projections.
    // Neither the digest nor the local sample leaves this operation.
    internal readonly record struct DraftSide(int Units,string? Digest){
        // Some providers omit embedded units from the projection. Compare
        // what is available, without describing that reading as complete.
        internal bool ShortProjection {get;init;}
        internal bool Complete=>Digest!=null&&!ShortProjection;
    }
    internal enum ImagePosition { Unknown, Before, Selected, After }
    internal sealed record DraftText(string Left,string Selected,string Right,bool Local=false){
        // Long drafts are normalized to the unit containing the image.
        // Keep the actual provider selection too, for the second observation.
        internal ImagePosition Position {get;init;}
        internal DraftSide? Prefix {get;init;}
        internal DraftSide? Suffix {get;init;}
        internal bool Complete=>!Local||Prefix is {Complete:true}&&Suffix is {Complete:true};
        internal bool MatchesLocal(DraftText sample,bool oneUnit,bool embeddedSpace=false)=>Local&&sample.Local&&
            Prefix.HasValue&&Suffix.HasValue&&
            Prefix==sample.Prefix&&Suffix==sample.Suffix&&Left==sample.Left&&Right==sample.Right&&
            (oneUnit?embeddedSpace&&sample.Selected==" "||sample.Selected=="\ufffc"||sample.Selected.Length is >1 and <=256:sample.Selected.Length==0);
        internal bool Preserved(string current,string? objectText=null,bool embeddedSpace=false){
            if(current.Length<Left.Length+Right.Length||
                !current.StartsWith(Left,StringComparison.Ordinal)||!current.EndsWith(Right,StringComparison.Ordinal))
                return false;
            string middle=current[Left.Length..^Right.Length];
            // RichEdit represents an embedded object as U+FFFC. Some
            // providers omit the object entirely from the text projection.
            return middle is "" or "\ufffc"||middle==objectText&&(middle.Length>1||embeddedSpace&&middle==" ");
        }
    }
    // Some RichEdit providers expose an image as a plain space. Accept that
    // representation only for a single embedded child over the unique pixels.
    static bool EmbeddedSpace(TextPatternRange unit,Rectangle? expected){
        if(expected is not {Width:>0,Height:>0} image||unit.GetText(2)!=" ")return false;
        var children=unit.GetChildren();
        if(children.Length!=1)return false;
        var box=children[0].Current.BoundingRectangle;
        // RichEdit can include a four-pixel descender below an inline image.
        return !box.IsEmpty&&Math.Abs(box.Left-image.Left)<=1&&Math.Abs(box.Right-image.Right)<=1&&
            Math.Abs(box.Top-image.Top)<=1&&box.Bottom-image.Bottom is >=-1 and <=4;
    }
    // A long draft still has a checkable insertion point. Read a local window
    // in provider character units. Never treat a clipped sample as full proof.
    static DraftSide MeasureSide(TextPatternRange middle,TextPatternRange document,bool before,string nearby,bool trailingObject=false){
        const int maxUnits=1_048_576;
        var side=middle.Clone();
        var edge=before?TextPatternRangeEndpoint.Start:TextPatternRangeEndpoint.End;
        var fixedEdge=before?TextPatternRangeEndpoint.End:TextPatternRangeEndpoint.Start;
        side.MoveEndpointByRange(fixedEdge,middle,edge);
        int moved=side.MoveEndpointByUnit(edge,TextUnit.Character,before?-maxUnits:maxUnits);
        int offset=side.CompareEndpoints(edge,document,edge);
        // At the very end of RichEdit a selected object can expose an
        // extra trailing affinity. Accept only an independently located
        // child with zero projected characters and no remaining movement.
        bool terminal=!before&&offset==1&&trailingObject&&moved==0&&nearby.Length==0&&
            side.GetText(1).Length==0;
        if((offset!=0&&!terminal)||moved is < -maxUnits or > maxUnits||
           (before?moved>0:moved<0)||moved==0&&nearby.Length!=0)
            throw new Handoff("Cannot verify the position in this long draft.");
        int units=Math.Abs(moved);
        // One bounded read per side avoids repeated provider scans during Ctrl.
        // A projection may include several UTF-16 units per character. Refuse
        // overflow rather than comparing only a possibly identical prefix.
        var text=side.GetText(maxUnits+1);
        if(text.Length>maxUnits)throw new Handoff("Draft text exceeds the verification limit.");
        // RichEdit can order the two affinities beside an inline object
        // differently. Compare actual projected neighbors, not affinity.
        if(!(before?text.EndsWith(nearby,StringComparison.Ordinal):text.StartsWith(nearby,StringComparison.Ordinal)))
            throw new Handoff("Inconsistent text beside the insertion point.");
        return new(units,Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan())))){
            ShortProjection=text.Length<units
        };
    }
    static DraftText LocalNeighbors(TextPatternRange selection,TextPatternRange document,DraftText? original,Rectangle? expected){
        static string Text(TextPatternRange range){
            var result=range.GetText(8193);
            if(result.Length>8192)throw new Handoff("The selection exceeds the verification limit.");
            return result;
        }
        DraftText Inspect(TextPatternRange middle){
            var left=middle.Clone();
            left.MoveEndpointByRange(TextPatternRangeEndpoint.End,middle,TextPatternRangeEndpoint.Start);
            left.MoveEndpointByUnit(TextPatternRangeEndpoint.Start,TextUnit.Character,-512);
            var right=middle.Clone();
            right.MoveEndpointByRange(TextPatternRangeEndpoint.Start,middle,TextPatternRangeEndpoint.End);
            right.MoveEndpointByUnit(TextPatternRangeEndpoint.End,TextUnit.Character,512);
            var sample=new DraftText(Text(left),Text(middle),Text(right),true);
            var window=left.Clone();
            window.MoveEndpointByRange(TextPatternRangeEndpoint.End,right,TextPatternRangeEndpoint.End);
            if(window.GetText(24577)!=sample.Left+sample.Selected+sample.Right)
                throw new Handoff("Draft changed during local verification.");
            // A caret can be before or after the new object. Measure distant
            // sides only for plausible locations, never for a local mismatch.
            if(original!=null&&(sample.Left!=original.Left||sample.Right!=original.Right))return sample;
            return sample with{
                Prefix=MeasureSide(middle,document,true,sample.Left),
                Suffix=MeasureSide(middle,document,false,sample.Right,
                    original!=null&&sample.Right.Length==0&&sample.Selected==" "&&EmbeddedSpace(middle,expected))
            };
        }
        if(original==null)return Inspect(selection);
        // Editors can select the object or leave the caret on either side.
        bool Matches(TextPatternRange unit,DraftText sample)=>
            original.MatchesLocal(sample,true,sample.Selected==" "&&EmbeddedSpace(unit,expected));
        var unit=selection.Clone();
        bool caret=selection.CompareEndpoints(TextPatternRangeEndpoint.Start,selection,TextPatternRangeEndpoint.End)==0;
        if(caret){
            var direct=Inspect(selection);
            if(original.MatchesLocal(direct,false))return direct;
            if(unit.MoveEndpointByUnit(TextPatternRangeEndpoint.End,TextUnit.Character,1)==1){
                var following=Inspect(unit);
                if(Matches(unit,following))return following with{Position=ImagePosition.Before};
            }
            unit=selection.Clone();
            if(unit.MoveEndpointByUnit(TextPatternRangeEndpoint.Start,TextUnit.Character,-1)!=-1)
                throw new Handoff("No image at the insertion point.");
        }else{
            unit.MoveEndpointByRange(TextPatternRangeEndpoint.End,selection,TextPatternRangeEndpoint.Start);
            if(unit.MoveEndpointByUnit(TextPatternRangeEndpoint.End,TextUnit.Character,1)!=1||
               unit.CompareEndpoints(TextPatternRangeEndpoint.End,selection,TextPatternRangeEndpoint.End)!=0)
                throw new Handoff("Unexpected selection after insertion.");
        }
        var around=Inspect(unit);
        if(!Matches(unit,around))throw new Handoff("Surrounding text changed at the image.");
        return around with{Position=caret?ImagePosition.After:ImagePosition.Selected};
    }

    internal static DraftText ReadDraft(TextPattern pattern,DraftText? original=null,Rectangle? expected=null){
        var selection=pattern.GetSelection();
        if(selection.Length!=1)throw new Handoff("The draft needs one insertion point.");
        var initial=selection[0].Clone();
        var sample=ReadSelection(pattern,selection[0],original,expected);
        // Check both endpoints again after the expensive provider reads.
        var current=pattern.GetSelection();
        if(current.Length!=1||
            initial.CompareEndpoints(TextPatternRangeEndpoint.Start,current[0],TextPatternRangeEndpoint.Start)!=0||
            initial.CompareEndpoints(TextPatternRangeEndpoint.End,current[0],TextPatternRangeEndpoint.End)!=0)
            throw new Handoff("The selection moved during verification.");
        return sample;
    }
    static DraftText ReadSelection(TextPattern pattern,TextPatternRange selected,DraftText? original,Rectangle? expected){
        if(original is {Local:true})return LocalNeighbors(selected,pattern.DocumentRange,original,expected);
        int limit=original==null?8192:8448;
        var whole=pattern.DocumentRange.GetText(limit+1);
        if(whole.Length>limit){
            if(original!=null)throw new Handoff("The draft grew unexpectedly after insertion.");
            return LocalNeighbors(selected,pattern.DocumentRange,null,null);
        }
        var left=pattern.DocumentRange;
        left.MoveEndpointByRange(TextPatternRangeEndpoint.End,selected,TextPatternRangeEndpoint.Start);
        var right=pattern.DocumentRange;
        right.MoveEndpointByRange(TextPatternRangeEndpoint.Start,selected,TextPatternRangeEndpoint.End);
        var sample=new DraftText(left.GetText(limit+1),selected.GetText(limit+1),right.GetText(limit+1));
        if(sample.Left+sample.Selected+sample.Right!=whole)
            throw new Handoff("Text changed during selection verification.");
        if(original==null)return sample;
        // Derive the image unit from the *current* selection. Searching for
        // the original prefix elsewhere would accept an unrelated caret.
        bool caret=selected.CompareEndpoints(TextPatternRangeEndpoint.Start,selected,TextPatternRangeEndpoint.End)==0;
        if(caret&&sample.Left==original.Left&&sample.Right==original.Right&&sample.Selected.Length==0)
            return sample; // provider omitted the object from its text projection
        var unit=selected.Clone();
        ImagePosition position;
        if(!caret){
            position=ImagePosition.Selected;
            unit.MoveEndpointByRange(TextPatternRangeEndpoint.End,selected,TextPatternRangeEndpoint.Start);
            if(sample.Left!=original.Left||sample.Right!=original.Right||
               unit.MoveEndpointByUnit(TextPatternRangeEndpoint.End,TextUnit.Character,1)!=1||
               unit.CompareEndpoints(TextPatternRangeEndpoint.End,selected,TextPatternRangeEndpoint.End)!=0)
                throw new Handoff("Unexpected selection after insertion.");
        }else if(sample.Left==original.Left){
            position=ImagePosition.Before;
            if(unit.MoveEndpointByUnit(TextPatternRangeEndpoint.End,TextUnit.Character,1)!=1)
                throw new Handoff("No image following the caret.");
        }else if(sample.Right==original.Right){
            position=ImagePosition.After;
            if(unit.MoveEndpointByUnit(TextPatternRangeEndpoint.Start,TextUnit.Character,-1)!=-1)
                throw new Handoff("No image preceding the caret.");
        }else throw new Handoff("The caret moved away from the inserted image.");
        var projection=unit.GetText(257);
        if(whole!=original.Left+projection+original.Right||
           !original.Preserved(whole,projection,projection==" "&&EmbeddedSpace(unit,expected)))
            throw new Handoff("Surrounding text changed at the image.");
        return sample with{Position=position};
    }
    internal bool PasteNeighborsChecked{get;private set;}
    internal bool PasteTextChecked{get;private set;}
    async Task<DraftText?> DraftSelection(string id,DraftText? original=null,Rectangle? expected=null,bool held=false){
        try{
            return await Task.Run(()=>{
                var node=AutomationElement.FocusedElement;
                if(node==null||string.Join(".",node.GetRuntimeId()??[])!=id||node.Current.IsPassword||
                    !node.Current.IsEnabled||node.Current.IsOffscreen)
                    throw new Handoff("The draft lost focus or is unavailable.");
                if(!node.TryGetCurrentPattern(TextPattern.Pattern,out var data)||data is not TextPattern pattern)
                    return null;
                return ReadDraft(pattern,original,expected);
            },stop).WaitAsync(TimeSpan.FromMilliseconds(held?160:900),stop);
        }catch(Exception ex)when(ex is COMException or ElementNotAvailableException or TimeoutException or InvalidOperationException){
            throw new Handoff("Cannot verify the current text selection.");
        }
    }
    static Rectangle PasteArea(WindowContext ctx,Field field){
        var r=field.Area;
        if(r.IsEmpty||!double.IsFinite(r.X+r.Y+r.Width+r.Height)||r.Width<1||r.Height<1)
            throw new Handoff("Cannot locate the visible draft.");
        var rect=Rectangle.FromLTRB((int)Math.Ceiling(r.Left),(int)Math.Ceiling(r.Top),
            (int)Math.Floor(r.Right),(int)Math.Floor(r.Bottom));
        var area=Rectangle.Intersect(Frame.Rect(ctx.Window),rect);
        if(area.Width<=0||area.Height<=0||!Screen.AllScreens.Any(s=>s.Bounds.IntersectsWith(area)))
            throw new Handoff("The draft is outside the visible window.");
        return area;
    }

    async Task<(PasteEvidence.Count Count,Rectangle Region)> InspectPaste(WindowContext ctx,Rectangle area,PasteEvidence evidence){
        try{
            var count=await Task.Run(()=>{
                var hidden=ShareCheck(ctx.Window);
                if(hidden.Any(area.IntersectsWith))throw new Handoff("Protected region in the destination.");
                stop.ThrowIfCancellationRequested();
                var (_,png,_)=Frame.Snapshot(ctx,null,hidden,area);
                if(png==null)return (PasteEvidence.Count.Inconclusive,Rectangle.Empty);
                using var data=new MemoryStream(png,false);
                using var field=new Bitmap(data);
                var result=evidence.Find(field,out var bounds,stop);
                if(result==PasteEvidence.Count.One)bounds.Offset(area.Location);
                return (result,bounds);
            },stop).WaitAsync(TimeSpan.FromSeconds(3),stop);
            stop.ThrowIfCancellationRequested();
            return count;
        }catch(Exception ex)when(ex is TimeoutException or COMException or ElementNotAvailableException){
            throw new Handoff("Cannot verify the destination image.");
        }
    }

    internal enum PasteReview { Pixels, Neighbors, Full }
    // The editor can repaint or insert a second copy while UIA is checking
    // the surrounding text. Reacquire the evidence without sending more input.
    internal static async Task<PasteReview> ReviewInsertion(
        (PasteEvidence.Count Count,Rectangle Region) first,DraftText? before,
        Func<Task<DraftText?>> read,Func<Task<(PasteEvidence.Count Count,Rectangle Region)>> inspect){
        if(first.Count!=PasteEvidence.Count.One||first.Region.Width<=0||first.Region.Height<=0)
            throw new Handoff("No unique image to verify.");
        var text=before==null?null:await read();
        if(before!=null&&text==null)
            throw new Handoff("Surrounding text could not be confirmed after paste.");
        var final=await inspect();
        if(final!=first)
            throw new Handoff("The visible image changed during verification. Check the draft without pasting again.");
        if(before==null)return PasteReview.Pixels;
        // A matching image is silent about edits elsewhere in the document.
        // Bracket the final pixel check with two independent provider reads,
        // each validated against the original insertion and both neighbors.
        if(await read()!=text)
            throw new Handoff("Draft text or selection changed during image verification. Inspect without pasting again.");
        return before.Complete?PasteReview.Full:PasteReview.Neighbors;
    }

    // Once the shortcut is dispatched, no recovery path may issue it again.
    // A repaint, an image elsewhere in the window or a stale copy is insufficient.
    async Task PasteImage(WindowContext ctx,Field field,nint focus,Bitmap capture){
        PasteTextChecked=PasteNeighborsChecked=false;
        var h=ctx.Window;
        var resting=Cursor.Position;
        var area=PasteArea(ctx,field);
        var evidence=new PasteEvidence(capture,stop);
        void Check(){
            Guard(h);CheckPointer(resting);
            if(!ctx.Alive||KeyFocus(h)!=focus||AccessGate.Stuck(ctx.Pid))
                throw new Handoff("The paste destination changed.");
        }
        async Task ConfirmField(){
            Check();
            var current=await Target(ctx);
            Check();
            if(!current.Edit||current.RuntimeId!=field.RuntimeId||current.Area!=field.Area||
               current.Identity!=field.Identity||PasteArea(ctx,current)!=area)
                throw new Handoff("The paste field changed.");
        }
        Check();
        var previous=await InspectPaste(ctx,area,evidence);
        await ConfirmField();
        if(previous.Count!=PasteEvidence.Count.None)
            throw new Handoff("The draft may already contain this image. No paste sent.");
        var neighbors=await DraftSelection(field.RuntimeId);
        Check();
        Transfers.Publish(capture,true);
        await ConfirmField();
        if(neighbors!=await DraftSelection(field.RuntimeId))
            throw new Handoff("The selection changed before paste.");
        Check();
        Transfers.CheckImage();
        // A draft can move the selection in response to Ctrl without
        // changing the editor or focus. Validate again before dispatch.
        // Chord checks pointer, focus and modifier ownership after this read
        // and releases any held key on cancellation or incomplete evidence.
        async Task VerifyDestination(){
            if(!ctx.Alive||AccessGate.Stuck(ctx.Pid)||Cursor.Position!=resting||
                neighbors!=await DraftSelection(field.RuntimeId,held:human!=null)||
                !ctx.Alive||AccessGate.Stuck(ctx.Pid)||Cursor.Position!=resting)
                throw new Handoff("The paste position changed before the command.");
        }
        await Chord(h,[17,86],focus,field.RuntimeId,Transfers.CheckImage,VerifyDestination);
        long end=Environment.TickCount64+1400;
        do{
            await ConfirmField();
            Transfers.CheckImage();
            var observed=await InspectPaste(ctx,area,evidence);
            await ConfirmField();
            Transfers.CheckImage();
            if(observed.Count==PasteEvidence.Count.One){
                async Task<DraftText?> ReadCurrent(){
                    Check();
                    Transfers.CheckImage();
                    var snapshot=await DraftSelection(field.RuntimeId,neighbors,observed.Region);
                    await ConfirmField();
                    Transfers.CheckImage();
                    return snapshot;
                }
                var outcome=await ReviewInsertion(observed,neighbors,ReadCurrent,async ()=>{
                        Check();
                        Transfers.CheckImage();
                        var latest=await InspectPaste(ctx,area,evidence);
                        await ConfirmField();
                        Transfers.CheckImage();
                        return latest;
                    });
                if(!Transfers.Finish())throw new Handoff("Temporary clipboard cleanup is pending.");
                PasteTextChecked=outcome==PasteReview.Full;
                PasteNeighborsChecked=outcome==PasteReview.Neighbors;
                return;
            }
            if(observed.Count!=PasteEvidence.Count.None)break;
            // A delayed editor may still be rendering. Observe again without
            // another keystroke or an unconditional settling timer.
        }while(Environment.TickCount64<end);
        throw new Handoff("No unique, native-size match in the visible editor.");
    }
}
