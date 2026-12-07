using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Xml.Linq;
using Accessibility;

partial class ListHighlighter {
    IntPtr sortWindow,sortCombo;
    string sortKey,sortNumber;
    string[] sortItems;
    Rectangle sortBounds;
    int rowHeight;
    bool movingItems;
    sealed class Drag {
        public IntPtr List,Window,Combo;
        public string Key,Number;
        public string[] Items;
        public int[] Selected;
        public Point Start;
        public int Top;
        public bool Moved;
    }
    Drag gesture,pendingDrop;
    int pendingGap;
    bool buttonWasDown;
    int orderRevision;
    Rectangle markerBounds;
    int previewRow=-1;
    bool dragHighlightVisible;
    void PositionHighlight(int index){
        int top=ListValue(trackedList,0x1027,0,0);
        var row=new Rectangle(sortBounds.Left,sortBounds.Top+(index-top)*rowHeight,sortBounds.Width,rowHeight);
        if(!sortBounds.Contains(row)){Hide();return;}
        if(Bounds!=row)Bounds=row;
        if(!Visible)Show();
        var above=GetWindow(trackedWindow,3);
        if(above!=Handle)SetWindowPos(Handle,above,0,0,0,0,0x13);
    }
    readonly System.Windows.Forms.Timer dragTimer=new System.Windows.Forms.Timer {Interval=30};
    bool pointerUpdateQueued;
    void QueuePointerUpdate(){
        if(gesture==null || pointerUpdateQueued)return;
        pointerUpdateQueued=PostMessage(insertion.Handle,DropLine.PointerUpdate,IntPtr.Zero,IntPtr.Zero);
    }
    void UpdatePointer(){
        pointerUpdateQueued=false;
        if(gesture==null)return;
        TrackDrag(0x200,Cursor.Position);
        PaintInsertion();
    }
    void UpdateDragDisplay(object sender,EventArgs e){
        FollowScroll();
        bool down=GetAsyncKeyState(1)<0;
        if(down && !buttonWasDown && gesture==null && pendingDrop==null && !movingItems)
            TrackDrag(0x201,Cursor.Position);
        buttonWasDown=down;
        if(gesture!=null){
            gesture.Top=ListValue(gesture.List,0x1027,0,0);
            TrackDrag(GetAsyncKeyState(1)<0 ? 0x200 : 0x202,Cursor.Position);
        }
        PaintInsertion();
        if(pendingDrop!=null){
            var drop=pendingDrop;pendingDrop=null;
            ApplyDrop(drop,pendingGap);
        }
    }
    void PaintInsertion(){
        if(previewRow>=0 && trackedList==listHandle && trackedList!=IntPtr.Zero){
            PositionHighlight(previewRow);dragHighlightVisible=true;
        }else if(dragHighlightVisible && pendingDrop==null && !movingItems){
            if(trackedList!=IntPtr.Zero)PositionHighlight(loadedIndex);
            dragHighlightVisible=false;
        }
        if(markerBounds.IsEmpty){if(insertion.Visible)insertion.Hide();}
        else{
            if(insertion.Bounds!=markerBounds)insertion.Bounds=markerBounds;
            if(!insertion.Visible){insertion.Show();SetWindowPos(insertion.Handle,new IntPtr(-1),0,0,0,0,0x13);}
        }
    }
    sealed class DropLine : Form {
        public const int PointerUpdate=0x8001;
        public Action OnPointerUpdate;
        protected override void WndProc(ref Message m){
            if(m.Msg==PointerUpdate){OnPointerUpdate();return;}
            base.WndProc(ref m);
        }
        public DropLine(){
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
            BackColor=Color.Gold; Opacity=0.95; StartPosition=FormStartPosition.Manual;
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{
            var p=base.CreateParams;p.ExStyle|=0x08000000|0x20|0x80;return p;
        }}
    }
    readonly DropLine insertion=new DropLine();
    void CancelDrag(){gesture=null;markerBounds=Rectangle.Empty;previewRow=-1;}
    static int ListValue(IntPtr list,int message,int first,int second){
        return SendMessage(list,message,new IntPtr(first),new IntPtr(second)).ToInt32();
    }
    static IEnumerable<int> SelectedIndices(IntPtr list){
        int last=-1;
        while(true){
            int next=ListValue(list,0x100C,last,2);
            if(next<=last)yield break;
            yield return next;last=next;
        }
    }
    void TrackDrag(int message,Point pt){
        if(movingItems)return;
        if(message==0x201){
            CancelDrag();
            var pressed=WindowFromPoint(pt);
            bool onRow=pressed==listHandle || (IsHandleCreated && pressed==Handle && sortBounds.Contains(pt));
            if(listHandle==IntPtr.Zero || !onRow || rowHeight<=0 ||
               GetAsyncKeyState(0x11)<0 || GetAsyncKeyState(0x10)<0)return;
            int index=ListValue(listHandle,0x1027,0,0)+(pt.Y-sortBounds.Top)/rowHeight;
            if(index<0 || index>=sortItems.Length)return;
            var selected=SelectedIndices(listHandle).ToArray();
            gesture=new Drag{ List=listHandle,Window=sortWindow,Combo=sortCombo,Key=sortKey,Number=sortNumber,
                Top=ListValue(listHandle,0x1027,0,0),Items=sortItems,Selected=selected.Contains(index)?selected:new[]{index},Start=pt };
            return;
        }
        var drag=gesture;
        if(drag==null)return;
        if(listHandle!=drag.List || sortKey!=drag.Key || GetAsyncKeyState(0x1B)<0){CancelDrag();return;}
        var threshold=SystemInformation.DragSize;
        if(Math.Abs(pt.X-drag.Start.X)>=threshold.Width || Math.Abs(pt.Y-drag.Start.Y)>=threshold.Height)drag.Moved=true;
        var hit=WindowFromPoint(pt);
        bool overMarker=insertion.IsHandleCreated && hit==insertion.Handle;
        bool overHighlight=IsHandleCreated && hit==Handle;
        bool inside=sortBounds.Contains(pt) && (hit==drag.List || IsChild(drag.List,hit) || overMarker || overHighlight);
        int top=drag.Top;
        int gap=Math.Max(0,Math.Min(drag.Items.Length,top+(pt.Y-sortBounds.Top+rowHeight/2)/rowHeight));
        int member=Array.IndexOf(drag.Selected,loadedIndex);
        int projected=inside && drag.Moved && member>=0 ? gap-drag.Selected.Count(i=>i<gap)+member : -1;
        previewRow=projected;
        if(message==0x202){

            CancelDrag();
            if(drag.Moved && inside){pendingDrop=drag;pendingGap=gap;previewRow=projected;}
        }else if(drag.Moved && inside){
            int y=Math.Max(sortBounds.Top,Math.Min(sortBounds.Bottom-3,sortBounds.Top+(gap-top)*rowHeight-1));
            markerBounds=new Rectangle(sortBounds.Left,y,sortBounds.Width,3);
        }else markerBounds=Rectangle.Empty;
    }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
    static IntPtr ArrowButton(Drag drag,bool down){
        // The native Marlett buttons use "5" for Up and "6" for Down.
        var list=AutomationElement.FromHandle(drag.List).Current.BoundingRectangle;
        IntPtr button=IntPtr.Zero;
        EnumChildWindows(drag.Window,(h,a)=>{
            var cls=new System.Text.StringBuilder(128);
            GetClassName(h,cls,cls.Capacity);
            if(!IsWindowVisible(h) || cls.ToString().IndexOf(".BUTTON.",StringComparison.OrdinalIgnoreCase)<0)return true;
            NativeRect screen;
            if(!GetWindowRect(h,out screen) || screen.Left<list.Right-2 || screen.Left>=list.Right+18 ||
               screen.Top<list.Top || screen.Bottom>list.Bottom)return true;
            var c=AutomationElement.FromHandle(h).Current;
            var b=c.BoundingRectangle;
            if(b.Left>=list.Right-2 && b.Left<list.Right+18 && b.Top>=list.Top && b.Bottom<=list.Bottom &&
               c.Name==(down?"6":"5")){button=h;return false;}
            return true;
        },IntPtr.Zero);
        return button;
    }
    static void SelectRow(IntPtr list,int index,bool add){
        Guid iid=typeof(IAccessible).GUID;object obj;
        if(CreateStdAccessibleObject(list,-4,ref iid,out obj)!=0)throw new InvalidOperationException("Cannot read the List selection.");
        try{
            var parent=(IAccessible)obj;object[] one=new object[1];int count;
            if(AccessibleChildren(parent,index,1,one,out count)!=0 || count!=1)throw new InvalidOperationException("Row unavailable.");
            try{var child=one[0] as IAccessible;
                (child??parent).accSelect(add?8:2,child==null?one[0]:0);
            }finally{if(one[0]!=null && Marshal.IsComObject(one[0]))Marshal.ReleaseComObject(one[0]);}
        }finally{Marshal.ReleaseComObject(obj);}
    }
    void CheckPanel(Drag drag){
        if(!IsWindowVisible(drag.List) || listHandle!=drag.List || sortKey!=drag.Key ||
           !AutomationElement.FromHandle(drag.Combo).Current.Name.StartsWith(drag.Number+" ",StringComparison.Ordinal))
            throw new InvalidOperationException("The displayed list changed.");
    }
    async Task<XElement> ReadList(string key){
        var doc=XDocument.Parse(await api.GetStringAsync("http://127.0.0.1:8088/api"));
        var input=doc.Descendants("input").First(i=>(string)i.Attribute("key")==key);
        return input;
    }
    static string[] Paths(XElement input){
        return input.Element("list").Elements("item").Select(i=>i.Value).ToArray();
    }
    // vMix repaints its ListView inside each native move. Hold a view of the
    // list above it until the batch completes, without disabling vMix redraw.
    static Rectangle InterlacedBounds(IntPtr window,Rectangle list){
        Rectangle result=Rectangle.Empty;
        EnumChildWindows(window,(h,arg)=>{
            NativeRect bounds;
            if(!IsWindowVisible(h) || !GetWindowRect(h,out bounds) || bounds.Top<list.Bottom ||
               bounds.Top>list.Bottom+list.Height/3 || bounds.Left<list.Left || bounds.Left>=list.Right)return true;
            var cls=new System.Text.StringBuilder(128);
            GetClassName(h,cls,cls.Capacity);
            if(cls.ToString().IndexOf(".BUTTON.",StringComparison.OrdinalIgnoreCase)<0 ||
               AutomationElement.FromHandle(h).Current.Name!="Interlaced")return true;
            result=Rectangle.Intersect(Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom),Screen.FromHandle(h).Bounds);
            return false;
        },IntPtr.Zero);
        return result;
    }
    sealed class SortPreview : Form {
        readonly Bitmap snapshot;
        public SortPreview(Rectangle list,Rectangle interlaced){
            var area=interlaced.IsEmpty ? list : Rectangle.Union(list,interlaced);
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual; Bounds=area;
            var visible=new Region(new Rectangle(0,0,list.Width,list.Height));
            if(!interlaced.IsEmpty){
                var button=interlaced;
                button.Offset(-area.Left,-area.Top);
                visible.Union(button);
            }
            Region=visible;
            snapshot=new Bitmap(area.Width,area.Height);
            using(var graphics=Graphics.FromImage(snapshot)){
                graphics.CopyFromScreen(area.Location,Point.Empty,area.Size);
            }
            BackgroundImage=snapshot;BackgroundImageLayout=ImageLayout.None;
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{
            var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;
        }}
        protected override void Dispose(bool disposing){
            if(disposing){BackgroundImage=null;snapshot.Dispose();}
            base.Dispose(disposing);
        }
    }
    async void ApplyDrop(Drag drag,int gap){
        if(movingItems)return;
        movingItems=true;
        SortPreview preview=null;
        try{
            int first=gap-drag.Selected.Count(i=>i<gap);
            var order=Enumerable.Range(0,drag.Items.Length).ToList();
            var targets=drag.Selected.Select((id,i)=>new {Id=id, Dest=first+i}).ToArray();
            var moves=targets.Where(t=>t.Id>t.Dest).Concat(targets.Reverse().Where(t=>t.Id<t.Dest)).ToArray();
            if(moves.Length==0)return;
            CheckPanel(drag);
            var up=ArrowButton(drag,false);var down=ArrowButton(drag,true);
            if(up==IntPtr.Zero || down==IntPtr.Zero)throw new InvalidOperationException("List move buttons unavailable.");
            preview=new SortPreview(sortBounds,InterlacedBounds(drag.Window,sortBounds));
            preview.Show();
            var above=GetWindow(drag.Window,3);
            if(above!=preview.Handle)SetWindowPos(preview.Handle,above,0,0,0,0,0x13);
            preview.Update();
            foreach(var move in moves){
                int pos=order.IndexOf(move.Id);
                while(pos!=move.Dest){
                    int step=Math.Sign(move.Dest-pos);
                    var oldOrder=order.Select(i=>drag.Items[i]).ToArray();
                    var input=await ReadList(drag.Key);
                    if(!Paths(input).SequenceEqual(oldOrder))throw new InvalidOperationException("The list order changed.");
                    CheckPanel(drag);
                    // Move the neighbouring row across the loaded clip to preserve its transport.
                    bool moveNeighbour=(int?)input.Attribute("selectedIndex")==pos+1;
                    int editRow=moveNeighbour ? pos+step : pos;
                    int editStep=moveNeighbour ? -step : step;
                    SelectRow(drag.List,editRow,false);
                    if(!SelectedIndices(drag.List).SequenceEqual(new[]{editRow}))throw new InvalidOperationException("Could not select the row.");
                    var button=editStep>0?down:up;
                    if(!AutomationElement.FromHandle(button).Current.IsEnabled)throw new InvalidOperationException("The move button is disabled.");
                    ListValue(button,0x201,1,0x000A000A);ListValue(button,0x202,0,0x000A000A);
                    order.RemoveAt(pos);pos+=step;order.Insert(pos,move.Id);
                    var expected=order.Select(i=>drag.Items[i]).ToArray();
                    bool confirmed=false;
                    for(int attempt=0;attempt<15;attempt++){
                        var observedInput=await ReadList(drag.Key);
                        var observed=Paths(observedInput);
                        if(observed.SequenceEqual(expected) && SelectedIndices(drag.List).SequenceEqual(new[]{editRow+editStep})){confirmed=true;loadedIndex=((int?)observedInput.Attribute("selectedIndex")??0)-1;break;}
                        if(!observed.SequenceEqual(oldOrder) && !observed.SequenceEqual(expected))break;
                        await Task.Delay(75);
                    }
                    if(!confirmed)throw new InvalidOperationException("vMix did not confirm the move.");
                    sortItems=expected;
                    orderRevision++;
                }
            }
            CheckPanel(drag);
            for(int i=0;i<targets.Length;i++)SelectRow(drag.List,first+i,i!=0);
        }catch(Exception ex){tray.ShowBalloonTip(4000,"List sort stopped",ex.Message,ToolTipIcon.Warning);}
        finally{
            previewRow=-1;
            if(dragHighlightVisible && loadedIndex>=0 && trackedList==drag.List){
                PositionHighlight(loadedIndex);
                referenceTop=lastScrollTop=ListValue(drag.List,0x1027,0,0);
                referenceRow=new Rectangle(0,(loadedIndex-referenceTop)*rowHeight,sortBounds.Width,rowHeight);
            }
            dragHighlightVisible=false;
            if(preview!=null)preview.Dispose();
            movingItems=false;
        }
    }
}
