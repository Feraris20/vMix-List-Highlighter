using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Xml.Linq;
using Accessibility;
using Microsoft.Win32;

partial class ListHighlighter : Form
{
    delegate bool EnumWindow(IntPtr hwnd, IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd, EnumWindow callback, IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindow callback,IntPtr arg);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder name,int size);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("oleacc.dll")] static extern int CreateStdAccessibleObject(IntPtr hwnd,int id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out object obj);
    [DllImport("oleacc.dll")] static extern int AccessibleChildren(IAccessible parent,int start,int count,[Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=2)]object[] children,out int obtained);

    readonly HttpClient api = new HttpClient(new HttpClientHandler { UseProxy=false }) { Timeout=TimeSpan.FromMilliseconds(900) };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval=350 };
    readonly NotifyIcon tray = new NotifyIcon();


    string filename;
    int filenameWidth;
    bool isPlaying;
    IntPtr trackedList,trackedWindow;
    Rectangle referenceRow;
    int referenceTop,lastScrollTop,loadedIndex;
    void FollowScroll(){
        if(movingItems || trackedList==IntPtr.Zero || !IsWindowVisible(trackedList) || IsIconic(trackedWindow))return;
        int top=ListValue(trackedList,0x1027,0,0);
        if(top==lastScrollTop)return;
        lastScrollTop=top;
        NativeRect view;
        if(!GetWindowRect(trackedList,out view)){Hide();return;}
        var row=referenceRow;
        row.Offset(view.Left,view.Top+(referenceTop-top)*row.Height);
        if(row.Top<view.Top || row.Bottom>view.Bottom){Hide();return;}
        Bounds=row;
        if(!Visible)Show();
        var above=GetWindow(trackedWindow,3);
        if(above!=Handle)SetWindowPos(Handle,above,0,0,0,0,0x13);
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr param,IntPtr data);
    delegate IntPtr MouseCallback(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int id,MouseCallback callback,IntPtr module,uint thread);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    readonly MouseCallback mouseCallback;
    IntPtr mouseHook;
    IntPtr listHandle;
    bool vmix29Wheel;
    int wheelRemainder;
    IntPtr wheelTarget;
    static bool UsesLegacyWheel(string value){
        Version version;
        return Version.TryParse(value,out version) && version.Major==29;
    }
    bool ScrollLegacyList(IntPtr data){
        var point=new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4));
        if(WindowFromPoint(point)!=listHandle || GetAsyncKeyState(0x11)<0 || GetAsyncKeyState(0x10)<0)return false;
        if(wheelTarget!=listHandle){wheelTarget=listHandle;wheelRemainder=0;}
        wheelRemainder+=Marshal.ReadInt32(data,8)>>16;
        int steps=wheelRemainder/120;
        wheelRemainder%=120;
        int lines=SystemInformation.MouseWheelScrollLines;
        bool page=lines<0;
        int command=page ? (steps>0 ? 2 : 3) : (steps>0 ? 0 : 1);
        int count=Math.Abs(steps)*(page ? 1 : lines);
        for(int i=0;i<count;i++){
            if(!PostMessage(listHandle,0x0115,new IntPtr(command),IntPtr.Zero))return i>0;
        }
        return true;
    }
    IntPtr TrackMouse(int code,IntPtr message,IntPtr data){
        if(code>=0 && message.ToInt64()==0x020A && vmix29Wheel && listHandle!=IntPtr.Zero && ScrollLegacyList(data))return new IntPtr(1);
        if(code>=0 && message.ToInt64()>=0x200 && message.ToInt64()<=0x202){
            try{
                if(message.ToInt64()==0x200)QueuePointerUpdate();
                else TrackDrag((int)message.ToInt64(),new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4)));
            }
            catch(Exception ex){Debug.WriteLine(ex);CancelDrag();}
        }
        return CallNextHookEx(IntPtr.Zero,code,message,data);
    }
    bool busy;
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var p=base.CreateParams; p.ExStyle |= 0x08000000 | 0x20 | 0x80; return p; }
    }
    ListHighlighter() {
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; StartPosition=FormStartPosition.Manual;
        Font=new Font(Font,FontStyle.Bold);
        BackColor=Color.Magenta; TransparencyKey=BackColor; DoubleBuffered=true;
        tray.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath); tray.Text="vMix List Highlighter";
        var startup=new MenuItem("Start with Windows");
        const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string valueName="vMix List Highlighter";
        startup.Click+=(s,e)=>{
            try {
                using(var key=Registry.CurrentUser.CreateSubKey(runKey)){
                    if(key.GetValue(valueName)!=null)key.DeleteValue(valueName);
                    else key.SetValue(valueName,"\""+Application.ExecutablePath+"\"");
                }
            } catch(Exception ex){MessageBox.Show(ex.Message,"Start with Windows");}
        };
        tray.ContextMenu=new ContextMenu(new[]{startup,new MenuItem("-"),new MenuItem("Exit highlighter",(s,e)=>Application.Exit())});
        tray.ContextMenu.Popup+=(s,e)=>{
            using(var key=Registry.CurrentUser.OpenSubKey(runKey)){
                startup.Checked=key!=null && key.GetValue(valueName)!=null;
            }
        };
        tray.Visible=true;
        timer.Tick+=async (s,e)=>{
            if(busy || gesture!=null || pendingDrop!=null || movingItems)return;
            busy=true;
            try {
                if(!PanelAvailable() && !DiscoverPanel()){
                    trackedList=listHandle=IntPtr.Zero;Hide();return;
                }
                int revision=orderRevision;
                List<XElement> videoLists=new List<XElement>();
                using(var stream=await api.GetStreamAsync("http://127.0.0.1:8088/api"))
                using(var reader=System.Xml.XmlReader.Create(stream)){
                    bool legacy=false;
                    while(reader.Read()){
                        if(reader.NodeType!=System.Xml.XmlNodeType.Element)continue;
                        if(reader.Depth==1 && reader.Name=="version"){
                            using(var subtree=reader.ReadSubtree()){
                                subtree.Read();legacy=UsesLegacyWheel(subtree.ReadElementContentAsString());
                            }
                            continue;
                        }
                        if(reader.Name!="input" || reader.GetAttribute("type")!="VideoList")continue;
                        using(var subtree=reader.ReadSubtree())videoLists.Add(XElement.Load(subtree));
                    }
                    vmix29Wheel=legacy;
                    if(!legacy)wheelRemainder=0;
                }
                if(movingItems || gesture!=null || pendingDrop!=null || revision!=orderRevision)return;
                bool playing; string currentName; int columnWidth;
                var panelWindow=sortWindow;
                var rect=FindRow(videoLists,out playing,out currentName,out columnWidth);
                if(rect.IsEmpty){trackedList=IntPtr.Zero;Hide();return;}
                if(filename!=currentName || isPlaying!=playing || filenameWidth!=columnWidth){
                    filename=currentName; isPlaying=playing; filenameWidth=columnWidth; Invalidate();
                }
                if(rect.Top<sortBounds.Top || rect.Bottom>sortBounds.Bottom){Hide();return;}
                if(Bounds!=rect)Bounds=rect;
                if(!Visible)Show();
                // Place the helper immediately above the panel in desktop stacking order.
                var above=GetWindow(panelWindow,3); // GW_HWNDPREV
                if(above!=Handle)SetWindowPos(Handle,above,0,0,0,0,0x13);
            } catch(Exception ex){trackedList=IntPtr.Zero;listHandle=IntPtr.Zero;Debug.WriteLine(ex);Hide();} finally {busy=false;}
        };
        insertion.OnPointerUpdate=UpdatePointer;
        var markerHandle=insertion.Handle;
        mouseCallback=TrackMouse;
        mouseHook=SetWindowsHookEx(14,mouseCallback,GetModuleHandle(null),0);
        if(mouseHook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        dragTimer.Tick+=UpdateDragDisplay;dragTimer.Start();
        timer.Start();
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]
    static extern IntPtr ReadText(IntPtr hwnd,int message,IntPtr capacity,System.Text.StringBuilder text);
    DateTime nextDiscovery;
    IntPtr measuredList;
    int measuredIndex,measuredTop;
    string measuredPath,measuredKey;
    Rectangle measuredRow,measuredBounds;
    uint measuredDpi;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    bool PanelAvailable(){
        return listHandle!=IntPtr.Zero && IsWindowVisible(listHandle) && IsWindowVisible(sortCombo) &&
            IsChild(sortWindow,listHandle) && IsChild(sortWindow,sortCombo) && !IsIconic(sortWindow);
    }
    bool DiscoverPanel(){
        if(DateTime.UtcNow<nextDiscovery)return false;
        nextDiscovery=DateTime.UtcNow.AddSeconds(1);
        var processes=Process.GetProcessesByName("vMix64");
        var ids=new HashSet<int>();
        foreach(var process in processes)using(process)ids.Add(process.Id);
        if(ids.Count==0)return false;
        bool found=false;
        EnumWindows((window,arg)=>{
            int pid;GetWindowThreadProcessId(window,out pid);
            if(!ids.Contains(pid) || !IsWindowVisible(window) || IsIconic(window))return true;
            var lists=new List<IntPtr>();var combos=new List<IntPtr>();
            var name=new System.Text.StringBuilder(128);
            EnumChildWindows(window,(h,unused)=>{
                if(IsWindowVisible(h)){
                    GetClassName(h,name,name.Capacity);
                    var cls=name.ToString();
                    if(cls.IndexOf("SysListView32",StringComparison.OrdinalIgnoreCase)>=0)lists.Add(h);
                    if(cls.IndexOf(".COMBOBOX.",StringComparison.OrdinalIgnoreCase)>=0)combos.Add(h);
                }return true;
            },IntPtr.Zero);
            foreach(var list in lists){
                NativeRect bounds;if(!GetWindowRect(list,out bounds))continue;
                foreach(var combo in combos){
                    NativeRect c;if(!GetWindowRect(combo,out c))continue;
                    int offset=bounds.Top-c.Top;
                    if(c.Left<bounds.Left-8 || c.Left>bounds.Left+20 || offset<=0 || offset>4*(c.Bottom-c.Top))continue;
                    if(ComboNumber(combo)==null)continue;
                    sortWindow=window;sortCombo=combo;listHandle=list;sortKey=null;measuredList=IntPtr.Zero;
                    found=true;return false;
                }
            }
            return true;
        },IntPtr.Zero);
        return found;
    }
    static string ComboNumber(IntPtr combo){
        var text=new System.Text.StringBuilder(64);
        ReadText(combo,0x000D,new IntPtr(text.Capacity),text); // WM_GETTEXT, bounded buffer
        var title=text.ToString();int space=title.IndexOf(' ');int number;
        return space>0 && int.TryParse(title.Substring(0,space),out number) ? number.ToString() : null;
    }
    Rectangle FindRow(List<XElement> inputs,out bool playing,out string currentName,out int columnWidth){
        playing=false;currentName=null;columnWidth=0;
        if(!PanelAvailable())return Rectangle.Empty;
        var list=listHandle;
        bool menuOpen=ListValue(sortCombo,0x0157,0,0)!=0;
        var number=menuOpen ? sortNumber : ComboNumber(sortCombo);
        var input=inputs.FirstOrDefault(i=>menuOpen ? (string)i.Attribute("key")==sortKey : (string)i.Attribute("number")==number);
        if(input==null){rowHeight=0;sortItems=new string[0];return Rectangle.Empty;}
        sortKey=(string)input.Attribute("key");sortNumber=(string)input.Attribute("number");
        NativeRect bounds;if(!GetWindowRect(list,out bounds))return Rectangle.Empty;
        sortBounds=Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom);
        var items=input.Elements("list").Elements("item").ToArray();
        sortItems=items.Select(x=>x.Value).ToArray();
        int index=(int?)input.Attribute("selectedIndex")??0;
        if(index<1 || index>items.Length || (string)items[index-1].Attribute("selected")!="true")return Rectangle.Empty;
        var item=items[index-1];var path=item.Value;
        currentName=System.IO.Path.GetFileName(path);
        int top=ListValue(list,0x1027,0,0);
        uint dpi=GetDpiForWindow(list);
        if(measuredList!=list || measuredKey!=sortKey || measuredIndex!=index || measuredPath!=path ||
           measuredBounds!=sortBounds || measuredDpi!=dpi || measuredRow.IsEmpty){
            measuredRow=AccessibleRow(list,index,currentName);
            if(measuredRow.IsEmpty)return Rectangle.Empty;
            measuredList=list;measuredKey=sortKey;measuredIndex=index;measuredPath=path;
            measuredTop=top;measuredBounds=sortBounds;measuredDpi=dpi;
        }
        rowHeight=measuredRow.Height;
        if(string.Equals((string)item.Attribute("enabled"),"false",StringComparison.OrdinalIgnoreCase))return Rectangle.Empty;
        var rect=measuredRow;rect.Offset(0,(measuredTop-top)*rowHeight);
        trackedList=list;trackedWindow=sortWindow;loadedIndex=index-1;
        referenceTop=lastScrollTop=top;referenceRow=rect;referenceRow.Offset(-bounds.Left,-bounds.Top);
        playing=(string)input.Attribute("state")=="Running";
        columnWidth=ListValue(list,0x101D,0,0);
        return rect;
    }
    static Rectangle AccessibleRow(IntPtr list,int index,string filename){
        Guid iid=typeof(IAccessible).GUID;object obj;
        if(CreateStdAccessibleObject(list,-4,ref iid,out obj)!=0)return Rectangle.Empty;
        try{
            var parent=(IAccessible)obj;var one=new object[1];int obtained;
            if(AccessibleChildren(parent,index-1,1,one,out obtained)!=0 || obtained!=1)return Rectangle.Empty;
            try{
                var child=one[0] as IAccessible;object id=child==null?one[0]:0;
                var item=child??parent;
                if(!String.Equals(item.get_accName(id),filename,StringComparison.OrdinalIgnoreCase))return Rectangle.Empty;
                int x,y,w,h;item.accLocation(out x,out y,out w,out h,id);
                return w>0 && h>0?new Rectangle(x,y,w,h):Rectangle.Empty;
            }finally{if(one[0]!=null && Marshal.IsComObject(one[0]))Marshal.ReleaseComObject(one[0]);}
        }finally{Marshal.ReleaseComObject(obj);}
    }
    protected override void OnPaint(PaintEventArgs e){
        var area=new Rectangle(18,0,Math.Max(0,Math.Min(Width,filenameWidth)-18),Height);
        using(var fill=new SolidBrush(isPlaying ? Color.Firebrick : Color.FromArgb(0,75,143))){
            e.Graphics.FillRectangle(fill,area);
            e.Graphics.FillRectangle(fill,0,Height-1,Width,1);
        }
        area.Inflate(-2,0);
        if(area.Width>0)TextRenderer.DrawText(e.Graphics,filename,Font,area,Color.White,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
            TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
    }
    [STAThread] static void Main(){
        using(var mutex=new Mutex(false,@"Local\vMixListHighlighter")){
            if(!mutex.WaitOne(0))return;
            SetThreadDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            using(var helper=new ListHighlighter()){
                try{Application.Run();}finally{UnhookWindowsHookEx(helper.mouseHook);helper.timer.Stop();helper.tray.Dispose();helper.api.Dispose();}
            }
        }
    }
}
