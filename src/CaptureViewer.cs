namespace DeskPilot;

// Opened only from the idle conversation drawer. The assistant has no
// path or viewer controls in its action protocol.
internal sealed class CaptureViewer:Form
{
    readonly CaptureResults items;
    readonly PictureBox preview=new(){Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,
        BackColor=Flight.Tile,Margin=new(0,10,0,10),AccessibleName="Screenshot preview",TabStop=false};
    readonly Label info=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
        ForeColor=Flight.Ink,Font=Flight.Face(12,true),AutoEllipsis=true};
    readonly Label note=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Flight.Soft,
        Font=Flight.Face(10),AutoEllipsis=true};
    readonly FlightButton back=new("Previous",soft:true),next=new("Next",soft:true),
        save=new("Save PNG"){Accent=true},copy=new("Replace clipboard",soft:true),
        discard=new("Discard",soft:true){ForeColor=Flight.Rose},done=new("Close",soft:true);
    int index;

    internal CaptureViewer(CaptureResults items){
        this.items=items;
        index=items.Count-1;
        Text="DeskPilot  ·  Robot screenshots";
        StartPosition=FormStartPosition.CenterParent;
        ShowInTaskbar=false;
        MinimizeBox=false;
        BackColor=Flight.Base;
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(820,560);
        MinimumSize=new Size(610,340);
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new(18,12,18,16)};
        grid.ColumnStyles.Add(new(SizeType.Percent,100));
        grid.RowStyles.Add(new(SizeType.Absolute,40));
        grid.RowStyles.Add(new(SizeType.Percent,100));
        grid.RowStyles.Add(new(SizeType.Absolute,36));
        grid.RowStyles.Add(new(SizeType.Absolute,44));
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Margin=Padding.Empty,WrapContents=false};
        var top=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
        top.ColumnStyles.Add(new(SizeType.Percent,100));
        top.ColumnStyles.Add(new(SizeType.Absolute,104));
        top.ColumnStyles.Add(new(SizeType.Absolute,78));
        top.Controls.Add(info,0,0);
        top.Controls.Add(back,1,0);
        top.Controls.Add(next,2,0);
        back.Dock=next.Dock=DockStyle.Fill;
        foreach(var (button,width) in new[]{(save,111),(copy,162),(discard,96),(done,84)}){
            button.Size=new Size(width,38);
            button.Margin=new Padding(6,3,0,3);
            actions.Controls.Add(button);
        }
        grid.Controls.Add(top,0,0);
        grid.Controls.Add(preview,0,1);
        grid.Controls.Add(note,0,2);
        grid.Controls.Add(actions,0,3);
        Controls.Add(grid);
        CancelButton=done;
        done.Click+=(_,_)=>Close();
        back.Click+=(_,_)=>SelectImage(index-1);
        next.Click+=(_,_)=>SelectImage(index+1);
        discard.Click+=(_,_)=>Discard();
        save.Click+=(_,_)=>Save();
        copy.Click+=(_,_)=>{
            try{
                items.Copy(index,new Transfer(new WindowsTransfer()));
                Status("Screenshot copied to the Windows clipboard.");
            }catch(Exception){Status("Copy unconfirmed. Check the clipboard before trying again.",true);}
        };
        SelectImage(index);
    }

    internal void SelectImage(int position){
        var image=items[position];
        index=position;
        info.Text=$"Screenshot  {index+1} of {items.Count}      {image.Width} × {image.Height} px";
        preview.Image=image;
        back.Enabled=index>0;
        next.Enabled=index<items.Count-1;
        Status("Session only. Save a PNG before ending the session to keep it.");
    }
    internal void Discard(){
        preview.Image=null;
        items.Remove(index);
        if(items.Count==0){Close();return;}
        SelectImage(Math.Min(index,items.Count-1));
    }
    void Status(string message,bool failure=false){
        note.ForeColor=failure?Flight.Rose:Flight.Soft;
        note.Text=message;
    }
    void Save(){
        using var chooser=new SaveFileDialog{Title="Save a new PNG",Filter="PNG image (*.png)|*.png",
            FileName=$"DeskPilot-{DateTime.Now:yyyyMMdd-HHmmss}-{index+1}.png",DefaultExt="png",
            RestoreDirectory=true,OverwritePrompt=false,AddExtension=true};
        try{
            if(chooser.ShowDialog(this)!=DialogResult.OK)return;
            items.SaveNew(index,chooser.FileName);
            Status("Saved a full-resolution PNG.");
        }catch(Exception){Status("Save failed. Choose a new PNG name in a writable folder.",true);}
    }
}
