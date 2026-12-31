using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal enum MapCommand { Place, Maximize, Center, Undo, Standard, Close, Arrange }

internal sealed partial class MiniMap : Form
{
    internal delegate void Choose(IntPtr w,Point p,MapCommand command,Rectangle target,IntPtr other,Arrangement plan);
    const int ArrangeButton=(int)MapCommand.Arrange-1;
    Arrangement arrangement;
    bool checkedArrangement;
    Display editor;
    int hoverTile=-1,hoverControl=-1,downTile=-1,downControl=-1;
    Rectangle minimizeBox,keepMenu;
    sealed class MapMinimize
    {
        internal Rectangle Box;
        internal Display Screen;
        internal Native.Position Item;
        internal bool Maximized;
    }
    readonly List<MapMinimize> mapButtons=new List<MapMinimize>();
    MapMinimize overMinimize,pressedMinimize;
    int menuTile=-1;
    sealed class Display
    {
        internal Rectangle Work, Map, EmptyLabel;
        internal string Label;
        internal List<Native.Position> Windows;
        internal List<Rectangle> Blockers;
        internal Point DesktopPoint(Point p)
        {
            return new Point(Work.Left+(int)((p.X-Map.X)*(double)Work.Width/Map.Width),
                Work.Top+(int)((p.Y-Map.Y)*(double)Work.Height/Map.Height));
        }
        internal Rectangle Project(Rectangle area)
        {
            var r=Rectangle.Intersect(area,Work);
            if(r.Width<=0 || r.Height<=0)return Rectangle.Empty;
            return Rectangle.FromLTRB(Map.Left+(int)Math.Round((r.Left-Work.X)*(double)Map.Width/Work.Width),
                Map.Top+(int)Math.Round((r.Top-Work.Y)*(double)Map.Height/Work.Height),
                Map.Left+(int)Math.Round((r.Right-Work.X)*(double)Map.Width/Work.Width),
                Map.Top+(int)Math.Round((r.Bottom-Work.Y)*(double)Map.Height/Work.Height));
        }
    }
    readonly List<Display> screens=new List<Display>();
    readonly Dictionary<IntPtr,Icon> icons=new Dictionary<IntPtr,Icon>();
    readonly Dictionary<IntPtr,string> names=new Dictionary<IntPtr,string>();
    readonly List<Rectangle> actions=new List<Rectangle>();
    readonly IntPtr source;
    readonly uint process;
    readonly Point anchor;
    readonly Choose choose;
    readonly Preview preview;
    readonly Preferences settings;
    readonly Rectangle original;
    readonly bool zoomed,canUndo;
    readonly Size minimum;
    readonly int border, bottomGrip;
    readonly double scale;
    readonly Font regular,strong,small;
    readonly string[] labels;
    static string Hint{get{return Ui.T("クリックで配置・交換　／　ドラッグで範囲を指定","Click to place or swap  /  Drag to select an area");}}
    string hint=Hint;
    int hot=-1,pressed=-1;
    Point down;
    Display dragScreen;
    bool drawing;
    Rectangle selected;
    IntPtr swapTarget;
    // Reuse the preview while hovering. The click is checked again before moving.
    readonly Dictionary<IntPtr,Rectangle> swapAreas=new Dictionary<IntPtr,Rectangle>();
    int U(double v) {return (int)Math.Round(v*scale);}

    internal MiniMap(IntPtr target,Point at,Preferences options,Preview overlay,bool undo,Choose callback)
    {
        source=target;
        process=Native.ProcessOf(source);
        anchor=at;
        choose=callback;
        settings=options;
        canUndo=undo;
        preview=overlay;
        original=Native.Frame(source);
        zoomed=Native.IsZoomed(source);
        Native.Rect raw;
        border=Native.GetWindowRect(source,out raw) && !zoomed ? Math.Max(0,raw.Bottom-original.Bottom) : 0;
        bottomGrip=Native.BottomGrip(source,original,border);
        Size min=Native.Minimum(source);
        minimum=new Size(Math.Max(160,min.Width),Math.Max(100,min.Height));
        labels=new[]{zoomed?Ui.T("元のサイズ","Restore"):Ui.T("最大化","Maximize"),Ui.T("中央配置","Center"),Ui.T("元に戻す","Undo"),Ui.T("標準メニュー","Menu"),"×",Ui.T("自動整理","Arrange")};
        AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        DoubleBuffered=true;
        TopMost=true;
        KeyPreview=true;
        BackColor=Color.White;
        var local=Screen.FromPoint(at).WorkingArea;
        var all=Screen.AllScreens;
        Rectangle union=all[0].Bounds;
        foreach(var s in all)union=Rectangle.Union(union,s.Bounds);
        scale=Math.Min(Native.Scale(source,100)/100.0,Math.Min((local.Width-16)/520.0,(local.Height-16)/646.0));
        scale=Math.Max(0.55,scale);
        regular=new Font("Yu Gothic UI",U(14),FontStyle.Regular,GraphicsUnit.Pixel);
        strong=new Font("Yu Gothic UI",U(17),FontStyle.Bold,GraphicsUnit.Pixel);
        small=new Font("Yu Gothic UI",U(12),FontStyle.Regular,GraphicsUnit.Pixel);
        int width=U(508);
        double factor=Math.Min(U(462)/(double)union.Width,U(418)/(double)union.Height);
        int canvasHeight=Math.Max(U(140),(int)(union.Height*factor));
        int height=canvasHeight+U(210);
        int x=Math.Max(local.Left+6,Math.Min(at.X-U(88),local.Right-width-6));
        int y=at.Y+U(18);
        if(y+height>local.Bottom-6)y=Math.Max(local.Top+6,at.Y-height-U(14));
        Bounds=new Rectangle(x,y,width,height);
        int ox=(width-(int)(union.Width*factor))/2;
        int oy=U(69)+(canvasHeight-(int)(union.Height*factor))/2;
        int index=0;
        RememberIcon(source);
        foreach(var screen in all)
        {
            var b=screen.Bounds;
            var outer=new Rectangle(ox+(int)((b.X-union.X)*factor),oy+(int)((b.Y-union.Y)*factor),
                (int)(b.Width*factor),(int)(b.Height*factor));
            outer.Inflate(-U(5),-U(6));
            if(outer.Width<4 || outer.Height<4)continue;
            var d=new Display { Work=screen.WorkingArea, Map=outer,
                Label=(screen.Primary?Ui.T("メイン","Main"):Ui.T("サブ ","Ext. ")+(++index))+"   "+b.Width+" × "+b.Height };
            d.Windows=Native.MapWindows(source,d.Work);
            d.Blockers=new List<Rectangle>();
            foreach(var window in d.Windows)
            {
                d.Blockers.Add(Rectangle.Intersect(d.Work,window.Area));
                RememberIcon(window.Window);
            }
            var occupied=new List<Rectangle>(d.Blockers);
            if(d.Work.IntersectsWith(original))occupied.Add(Rectangle.Intersect(original,d.Work));
            var free=global::Layout.Find(d.Work,occupied,new Point(d.Work.Left+d.Work.Width/2,d.Work.Top+d.Work.Height/2),
                new Size(1,1));
            d.EmptyLabel=d.Project(free);
            screens.Add(d);
            AddMapButtons(d);
        }
        for(int i=0;i<4;i++) actions.Add(new Rectangle(U(18+i*120),height-U(61),U(112),U(42)));
        actions.Add(new Rectangle(width-U(53),U(16),U(34),U(34)));
        actions.Add(new Rectangle(width-U(177),U(16),U(114),U(34)));
    }

    Rectangle MinimizeBounds(Rectangle tile,Rectangle map)
    {
        int size=U(24),pad=U(6);
        return new Rectangle(Math.Max(map.Left,tile.Right-pad-size),
            Math.Min(tile.Top+pad,map.Bottom-size),size,size);
    }

    void AddMapButtons(Display display)
    {
        var covered=new List<Rectangle>();
        var items=new List<Native.Position>(display.Windows);
        items.Insert(0,new Native.Position(source,original,false,false,zoomed));
        foreach(var item in items)
        {
            var tile=display.Project(item.Area);
            if(tile.IsEmpty)continue;
            var box=MinimizeBounds(tile,display.Map);
            if(tile.Contains(box) && !covered.Exists(r=>r.IntersectsWith(box)) &&
                Screen.FromHandle(item.Window).WorkingArea==display.Work &&
                Native.CanMove(item.Window) && Native.CanMinimize(item.Window))
                mapButtons.Add(new MapMinimize{Box=box,Screen=display,Item=item,Maximized=Native.IsZoomed(item.Window)});
            covered.Add(tile);
        }
    }

    void StartMinimize(MapMinimize button)
    {
        var item=button.Item;
        var display=button.Screen;
        if(Native.Frame(item.Window)!=item.Area || Native.IsZoomed(item.Window)!=button.Maximized ||
            Native.IsIconic(item.Window) || !Native.CanMinimize(item.Window))return;
        var others=new List<Native.Position>(display.Windows);
        if(item.Window!=source && Screen.FromHandle(source).WorkingArea==display.Work && !zoomed)
            others.Insert(0,new Native.Position(source,original));
        // A maximized window can hide many unrelated windows behind it.
        if(button.Maximized)others.Clear();
        var plan=Arrangement.Create(item.Window,item.Area,button.Maximized,display.Work,others,settings.Gap,minimizeSource:true);
        if(plan==null)
        {
            hint=Ui.T("窓の配置を確認できませんでした","Couldn't prepare the layout");
            Invalidate();
            return;
        }
        arrangement=plan;
        overMinimize=null;
        BeginEditing();
    }

    protected override CreateParams CreateParams
    {
        get {var cp=base.CreateParams;cp.ExStyle|=0x80;cp.ClassStyle|=0x20000;return cp;}
    }

    void RememberIcon(IntPtr w)
    {
        if(names.ContainsKey(w))return;
        string name=Ui.T("ウィンドウ","Window");
        try
        {
            using(var app=Process.GetProcessById((int)Native.ProcessOf(w))) name=app.ProcessName;
        }
        catch(ArgumentException) {}
        catch(InvalidOperationException) {}
        catch(System.ComponentModel.Win32Exception) {}
        if(name=="chrome")name="Chrome";
        if(name=="explorer")name=Ui.T("エクスプローラー","File Explorer");
        if(name=="msedge")name="Edge";
        names[w]=name;
        icons[w]=Native.SmallIcon(w);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            foreach(var icon in icons.Values)icon.Dispose();
            DisposeGlass();
            regular.Dispose();strong.Dispose();small.Dispose();
        }
        base.Dispose(disposing);
    }

    Rectangle Centered()
    {
        var work=Screen.FromHandle(source).WorkingArea;
        int width=zoomed ? work.Width*2/3 : Math.Min(work.Width,original.Width);
        int height=zoomed ? work.Height*2/3 : Math.Min(work.Height,original.Height);
        return new Rectangle(work.X+(work.Width-width)/2,work.Y+(work.Height-height)/2,width,height);
    }

    bool Disabled(int i)
    {
        if(editor!=null)
            return (i==2 && !arrangement.CanRevert) ||
                (i==ArrangeButton && (arrangement.Count(Arrangement.Choice.Exclude)==arrangement.Before.Length ||
                    (arrangement.Before.Length==1 && !arrangement.CanRevert)));
        return (i==2 && !canUndo) || (i==ArrangeButton && checkedArrangement && arrangement==null);
    }

    void PreviewArrangement()
    {
        var work=Screen.FromHandle(source).WorkingArea;
        var display=screens.Find(d=>d.Work==work);
        if(!checkedArrangement)
        {
            checkedArrangement=true;
            if(display!=null)
                arrangement=Arrangement.Create(source,original,zoomed,work,display.Windows,settings.Gap);
        }
        if(arrangement==null)
            hint=Ui.T("この画面に並べられる窓が2つ以上必要です","Need at least two windows that fit on this screen");
        else
        {
            int count=arrangement.Before.Length;
            hint=Ui.T("この画面の "+count+" 枚を並べる　・　クリックで編集",
                "Arrange "+count+" windows on this screen  ·  Click to edit");
        }
    }

    void BeginEditing()
    {
        var display=screens.Find(d=>d.Work==arrangement.Work);
        var work=display.Work;
        int maxW=ClientSize.Width-U(56), maxH=ClientSize.Height-U(222);
        double factor=Math.Min((double)maxW/work.Width,(double)maxH/work.Height);
        int w=(int)(work.Width*factor),h=(int)(work.Height*factor);
        int height=Math.Max(h,U(114))+U(222);
        if(height<ClientSize.Height)
        {
            ClientSize=new Size(ClientSize.Width,height);
            using(var curve=Round(ClientRectangle,U(28)))Region=new Region(curve);
        }
        maxH=ClientSize.Height-U(222);
        editor=new Display{Work=work,Label=display.Label,
            Map=new Rectangle((ClientSize.Width-w)/2,U(75)+(maxH-h)/2,w,h)};
        actions[0]=actions[1]=Rectangle.Empty;
        int y=ClientSize.Height-U(61);
        actions[3]=new Rectangle(U(18),y,U(126),U(42));
        actions[2]=new Rectangle(U(152),y,U(146),U(42));
        actions[ArrangeButton]=new Rectangle(U(306),y,U(184),U(42));
        labels[3]=Ui.T("キャンセル","Cancel");
        labels[2]=Ui.T("1つ戻す","Undo edit");
        labels[ArrangeButton]=Ui.T("配置を確定","Apply layout");
        ResetEditor();
    }

    string EditHint()
    {
        if(Disabled(ArrangeButton) && arrangement.CanRevert)return Ui.T("1つ戻すと窓がプレビューに戻ります","Undo an edit to bring a window back");
        if(arrangement.Count(Arrangement.Choice.Tile)==0)
            return Ui.T("「配置を確定」で最小化を実行","Click Apply layout to minimize");
        return Ui.T("─  で最小化を予約　／　右クリックで今の位置に残す",
            "─  to minimize   /   Right-click to keep a window in place");
    }

    void ResetEditor()
    {
        if(surface!=null){surface.Dispose();surface=null;}
        hot=pressed=hoverTile=hoverControl=downTile=downControl=-1;
        menuTile=-1;
        minimizeBox=keepMenu=Rectangle.Empty;
        hint=EditHint();
        Cursor=Cursors.Default;
        Invalidate();
    }

    void OpenKeepMenu(Point p)
    {
        menuTile=-1;
        minimizeBox=keepMenu=Rectangle.Empty;
        Pick(p);
        if(hoverTile<0)return;
        menuTile=hoverTile;
        int w=U(248),h=U(42);
        int left=Math.Max(U(12),Math.Min(p.X,ClientSize.Width-w-U(12)));
        int top=p.Y+h+U(8)>editor.Map.Bottom?p.Y-h-U(6):p.Y+U(6);
        keepMenu=new Rectangle(left,top,w,h);
        minimizeBox=Rectangle.Empty;
        Pick(p);
    }

    void PickEditor(Point p)
    {
        hint=EditHint();
        if(menuTile>=0)
        {
            hot=-1;
            hoverTile=menuTile;
            hoverControl=keepMenu.Contains(p)?1:-1;
            hint=Ui.T(names[arrangement.Before[menuTile].Window]+" の位置とサイズを変えずに、ほかの窓を整理",
                "Keep this window's size and position and arrange the others");
            Cursor=hoverControl==1?Cursors.Hand:Cursors.Default;
            Invalidate();
            return;
        }
        // Retain the hit area when controls overhang a very small tile.
        if(!minimizeBox.Contains(p))
        {
            hoverTile=-1;
            minimizeBox=Rectangle.Empty;
            for(int i=0;i<arrangement.Targets.Length;i++)
            {
                if(arrangement.Choices[i]!=Arrangement.Choice.Tile)continue;
                var tile=editor.Project(arrangement.Targets[i]);
                if(!tile.Contains(p))continue;
                hoverTile=i;
                minimizeBox=MinimizeBounds(tile,editor.Map);
                break;
            }
        }
        hoverControl=minimizeBox.Contains(p)?0:-1;
        if(hoverTile>=0)
        {
            var window=arrangement.Before[hoverTile].Window;
            if(hoverControl==0)
            {
                if(Native.CanMinimize(window))
                    hint=Ui.T("確定時に "+names[window]+" を最小化","Minimize "+names[window]+" when you apply");
                else
                {
                    hint=Ui.T("この窓は最小化できません","This window cannot be minimized");
                    hoverControl=-1;
                }
            }
        }
        else if(hot==2 && arrangement.CanRevert)
            hint=Ui.T("直前の変更を取り消して窓を戻す","Bring the last window back into the preview");
        else if(hot==3 || hot==4)
            hint=Ui.T("変更を破棄して閉じる","Discard edits and close");
        else if(hot==ArrangeButton && !Disabled(hot))
            hint=Ui.T("配置と最小化をまとめて適用","Apply the layout and minimize marked windows");
        Cursor=hoverControl>=0 || (hot>=0 && !Disabled(hot))?Cursors.Hand:Cursors.Default;
        Invalidate();
    }

    void Pick(Point p)
    {
        shine=p;
        hot=actions.FindIndex(r=>r.Contains(p));
        if(editor!=null){PickEditor(p);return;}
        selected=Rectangle.Empty;
        swapTarget=IntPtr.Zero;
        hint=Hint;
        Display display=screens.Find(d=>d.Map.Contains(p));
        overMinimize=dragScreen==null?mapButtons.Find(b=>b.Box.Contains(p)):null;
        if(overMinimize!=null)
        {
            string name=names[overMinimize.Item.Window];
            hint=Ui.T(name+" の最小化をプレビュー","Preview minimizing "+name);
        }
        else if(dragScreen!=null && (drawing || Math.Abs(p.X-down.X)>U(4) || Math.Abs(p.Y-down.Y)>U(4)))
        {
            drawing=true;
            hot=-1;
            var box=dragScreen.Map;
            var a=dragScreen.DesktopPoint(down);
            var b=dragScreen.DesktopPoint(new Point(Math.Max(box.Left,Math.Min(p.X,box.Right)),
                Math.Max(box.Top,Math.Min(p.Y,box.Bottom))));
            var area=Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
            if(area.Width>=minimum.Width && area.Height>=minimum.Height)
            {
                selected=Native.KeepGrip(area,border,border,bottomGrip);
                hint=Ui.T("指定した範囲に配置   ","Place in selected area   ")+selected.Width+" × "+selected.Height;
            }
            else hint=Ui.T("もう少し広い範囲を指定してください","Select a slightly larger area");
        }
        else if(display!=null)
        {
            var at=display.DesktopPoint(p);
            var tile=display.Windows.Find(t=>t.Area.Contains(at));
            if(tile!=null && !original.Contains(at))
            {
                if(!settings.Swap)hint=Ui.T("設定でウィンドウの交換を有効にしてください","Enable window swapping in Settings");
                else if(!tile.Valid(true))hint=Ui.T("この窓とは交換できません","Can't swap with this window");
                else
                {
                    Rectangle area;
                    if(!swapAreas.TryGetValue(tile.Window,out area))
                        swapAreas[tile.Window]=area=Native.SwapPreview(source,original,tile.Window,tile.Area);
                    if(area.IsEmpty)hint=Ui.T("両方の窓が収まることを確認できません","Can't confirm that both windows fit");
                    else
                    {
                        selected=tile.Area;
                        swapTarget=tile.Window;
                        hint=display.Label+Ui.T("   ・   "+names[tile.Window]+" と交換","   ·   Swap with "+names[tile.Window]);
                    }
                }
            }
            else
            {
                selected=global::Layout.Find(display.Work,new List<Rectangle>(display.Blockers),at,minimum,null,settings.Gap);
                selected=Native.KeepGrip(selected,border,border,bottomGrip);
                hint=display.Label+Ui.T("   ・   ","   ·   ")+(selected.IsEmpty?Ui.T("空きなし","No free space"):selected.Width+" × "+selected.Height);
            }
        }
        else if(hot==1) {selected=Centered();hint=Ui.T("現在のモニターの中央に配置","Center on the current monitor");}
        else if(hot==2)hint=canUndo?Ui.T("直前の配置を元に戻す","Undo the last placement"):Ui.T("元に戻せる配置はありません","Nothing to undo");
        else if(hot==3)hint=Ui.T("元の右クリックメニューを表示","Show the original right-click menu");
        else if(hot==ArrangeButton)PreviewArrangement();
        Cursor= drawing ? Cursors.Cross : overMinimize!=null || !selected.IsEmpty || (hot>=0 && !Disabled(hot)) ? Cursors.Hand : Cursors.Default;
        if(selected.IsEmpty || !settings.Preview)preview.Hide();
        else
        {
            preview.Display(swapTarget!=IntPtr.Zero ? swapAreas[swapTarget] :
                Native.KeepGrip(selected,border,border,bottomGrip),swapTarget!=IntPtr.Zero);
            // Keep the chooser above the translucent preview.
            BringToFront();
        }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e) { Pick(e.Location); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left)return;
        down=e.Location;
        if(editor!=null)
        {
            if(menuTile>=0 && !keepMenu.Contains(down))
            {
                menuTile=-1;
                keepMenu=Rectangle.Empty;
                downTile=downControl=pressed=-1;
                Pick(down);
                if(hot<0)return;
            }
            Pick(down);
            downTile=hoverTile;
            downControl=hoverControl;
        }
        else
        {
            pressedMinimize=mapButtons.Find(b=>b.Box.Contains(down));
            dragScreen=pressedMinimize==null?screens.Find(d=>d.Map.Contains(down)):null;
        }
        pressed=actions.FindIndex(r=>r.Contains(down));
        drawing=false;
        Capture=true;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        Capture=false;
        if(editor!=null && e.Button==MouseButtons.Right){OpenKeepMenu(e.Location);return;}
        if(e.Button!=MouseButtons.Left)return;
        Pick(e.Location);
        if(pressedMinimize!=null)
        {
            var button=pressedMinimize;
            pressedMinimize=null;
            if(button==overMinimize)StartMinimize(button);
            return;
        }
        if(editor!=null)
        {
            if(hoverControl>=0 && hoverControl==downControl && hoverTile==downTile)
            {
                if(arrangement.Remove(hoverTile,hoverControl==0?Arrangement.Choice.Minimize:Arrangement.Choice.Exclude))
                    ResetEditor();
                else hint=Ui.T("残りの窓が収まりません","The remaining windows do not fit");
                return;
            }
            if(hot<0 || hot!=pressed || Disabled(hot))return;
            if(hot==2){arrangement.Revert();ResetEditor();return;}
            if(hot==3 || hot==4){Close();return;}
            if(hot!=ArrangeButton)return;
        }
        bool fromDisplay=dragScreen!=null;
        dragScreen=null;
        drawing=false;
        MapCommand command=MapCommand.Place;
        if(!fromDisplay)
        {
            if(hot<0 || hot!=pressed || Disabled(hot))return;
            if(hot==4){Close();return;}
            if(hot==ArrangeButton && editor==null){BeginEditing();return;}
            command=(MapCommand)(hot+1);
        }
        else if(selected.IsEmpty || hot>=0)return;
        Rectangle target=selected;
        IntPtr other=swapTarget;
        Close();
        if(Native.ProcessOf(source)==process && Native.IsWindowVisible(source) && !Native.IsIconic(source))
            choose(source,anchor,command,target,other,arrangement);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        if(ClientRectangle.Contains(PointToClient(Cursor.Position)))return;
        if(editor!=null)
        {
            hot=hoverTile=hoverControl=-1;
            minimizeBox=Rectangle.Empty;
            shine=Point.Empty;hint=EditHint();Invalidate();return;
        }
        if(dragScreen==null) {overMinimize=null;shine=Point.Empty; hot=-1; selected=Rectangle.Empty; hint=Hint; preview.Hide(); Invalidate();}
    }
    // The non-activating preview can temporarily transfer focus to the source app.
    // MapMouse handles clicks outside the chooser independently of focus.
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(keyData==Keys.Escape && menuTile>=0){ResetEditor();return true;}
        if(keyData==Keys.Escape){Close();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
}
