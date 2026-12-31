using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static partial class Native
{
    internal static Rectangle Frame(IntPtr w)
    {
        Rect rect;
        return w != IntPtr.Zero && GetWindowRect(w, out rect) ?
            VisibleFrame(w, rect.Bounds) : Rectangle.Empty;
    }

    internal static bool Available(IntPtr w,bool allowMaximized=false)
    {
        int hidden;
        return w != IntPtr.Zero && CanMove(w) && IsWindowVisible(w) &&
            !IsIconic(w) && (allowMaximized || !IsZoomed(w)) &&
            (DwmGetWindowAttribute(w, 14, out hidden, 4) != 0 || hidden == 0);
    }

    // Some windows accept a bottom resize inside their visible frame. Require
    // one logical pixel there, or keep the full outside grip above the taskbar.
    internal static int BottomGrip(IntPtr w, Rectangle frame, int border)
    {
        if (border <= 0 || border > 64 || frame.IsEmpty || IsZoomed(w)) return border;
        int x = frame.Left + frame.Width / 2;
        int rows = (int)((Math.Max(96U, GetDpiForWindow(w)) + 95) / 96);
        for (int i = 1; i <= rows; i++)
            if (ResizeEdge(w, new Point(x, frame.Bottom - i)) != Edge.Bottom) return border;
        return 0;
    }

    // Keep external grips above the taskbar and inside the desktop on a side
    // that has no neighboring monitor.
    internal static Rectangle KeepGrip(Rectangle area, int left, int right, int bottom)
    {
        if (area.IsEmpty) return area;
        Screen screen = Screen.FromRectangle(area);
        Rectangle work = screen.WorkingArea, full = screen.Bounds;
        if (bottom > 0 && bottom <= 64)
        {
            int room = work.Bottom - area.Bottom;
            if (room >= 0 && room < bottom && area.Height > bottom)
                area.Height -= bottom - room;
        }
        int l = area.Left, r = area.Right, middle = area.Top + area.Height / 2;
        if (left > 0 && left <= 64)
        {
            int room = l - work.Left;
            if (room >= 0 && room < left && (work.Left > full.Left ||
                MonitorFromPoint(new Point(full.Left - 1, middle), 0) == IntPtr.Zero)) l += left - room;
        }
        if (right > 0 && right <= 64)
        {
            int room = work.Right - r;
            if (room >= 0 && room < right && (work.Right < full.Right ||
                MonitorFromPoint(new Point(full.Right, middle), 0) == IntPtr.Zero)) r -= right - room;
        }
        if (r - l <= left + right) return area;
        return Rectangle.FromLTRB(l, area.Top, r, area.Bottom);
    }

    // Use the visible space left after reserving resize grips. A window's
    // minimum track size is measured at its current monitor's scale.
    static Rectangle SwapArea(IntPtr w, Rectangle slot, bool maximize)
    {
        Rect raw;
        if (slot.IsEmpty || !GetWindowRect(w,out raw)) return Rectangle.Empty;
        Size min = Minimum(w);
        if (min.IsEmpty) return Rectangle.Empty;
        var screen = Screen.FromRectangle(slot);
        if (screen.DeviceName != Screen.FromHandle(w).DeviceName)
        {
            int dpi = DpiAt(screen.Bounds.Location);
            double ratio = (double)dpi / Math.Max(96U,GetDpiForWindow(w));
            min = new Size((int)Math.Ceiling(min.Width*ratio),(int)Math.Ceiling(min.Height*ratio));
        }
        if (!maximize)
        {
            Rectangle frame = VisibleFrame(w,raw.Bounds);
            slot = KeepGrip(slot,frame.Left-raw.Left,raw.Right-frame.Right,
                BottomGrip(w,frame,raw.Bottom-frame.Bottom));
        }
        return slot.Width >= min.Width && slot.Height >= min.Height ? slot : Rectangle.Empty;
    }

    internal static Rectangle SwapPreview(IntPtr w, Rectangle from, IntPtr other, Rectangle to)
    {
        if (other == IntPtr.Zero || SwapArea(other,from,IsZoomed(w)).IsEmpty) return Rectangle.Empty;
        return SwapArea(w,to,IsZoomed(other));
    }

    // EnumWindows visits top-level windows in z-order, including the moving window.
    internal static IntPtr Beneath(IntPtr moving, Point p)
    {
        IntPtr match = IntPtr.Zero;
        EnumWindows(delegate(IntPtr w, IntPtr unused) {
            Rect raw;
            int hidden;
            if (w == moving || !IsWindowVisible(w) || IsIconic(w) ||
                (GetWindowLong(w,-20) & (ToolWindow | NoActivate)) != 0 ||
                !GetWindowRect(w,out raw) || !raw.Bounds.Contains(p) ||
                !VisibleFrame(w,raw.Bounds).Contains(p) ||
                (DwmGetWindowAttribute(w,14,out hidden,4) == 0 && hidden != 0)) return true;
            // Never reach through a foreground dialog or maximized window.
            if (CanMove(w) && !IsZoomed(w)) match = w;
            return false;
        }, IntPtr.Zero);
        return match;
    }

    internal static bool CanMinimize(IntPtr window)
    {
        return (GetWindowLong(window,-16) & 0x20000)!=0; // WS_MINIMIZEBOX
    }

    internal enum MinimizeAction { None, Minimize, Restore }

    [StructLayout(LayoutKind.Sequential)]
    struct WindowPlacement
    {
        public int Length, Flags, Show;
        public Point Min, Max;
        public Rect Normal;
    }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr w,ref WindowPlacement placement);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr w,ref WindowPlacement placement);

    internal sealed class Position
    {
        internal readonly IntPtr Window;
        internal readonly Rectangle Area;
        readonly bool keepGrip;
        readonly bool restoreNormal, restoreMax;
        internal readonly MinimizeAction Minimize;
        readonly uint pid, thread;
        WindowPlacement maximizedSlot;
        internal bool IsSwapSlot {get {return maximizedSlot.Length!=0;}}

        // Preserve the OS restore rectangle in workspace coordinates. Temporarily
        // unmaximizing just to read it can resize the app on a high-DPI monitor.
        internal static Position SwapSlot(IntPtr window,IntPtr slot,bool protect)
        {
            bool max=IsZoomed(slot);
            var result=new Position(window,Frame(slot),protect,true,max);
            if(max)
            {
                result.maximizedSlot.Length=Marshal.SizeOf(typeof(WindowPlacement));
                if(!GetWindowPlacement(slot,ref result.maximizedSlot) || result.maximizedSlot.Show!=3)
                    return null;
            }
            return result;
        }

        internal Position(IntPtr window, Rectangle area, bool protectBottom=false,
            bool undoMaximize=false, bool wasMaximized=false, MinimizeAction minimize=MinimizeAction.None)
        {
            Window = window;
            Area = area;
            keepGrip = protectBottom;
            restoreNormal=undoMaximize;
            restoreMax=wasMaximized;
            Minimize=minimize;
            thread = GetWindowThreadProcessId(window, out pid);
        }

        internal bool Valid(bool allowMaximized=false)
        {
            uint current;
            if (thread == 0 || thread != GetWindowThreadProcessId(Window, out current) ||
                current != pid || Area.IsEmpty) return false;
            if (Minimize==MinimizeAction.Restore && IsIconic(Window))
                return IsWindowVisible(Window) && CanMove(Window) &&
                    MonitorFromPoint(new Point(Area.Left+Area.Width/2,Area.Top+Area.Height/2),0)!=IntPtr.Zero;
            if (Minimize==MinimizeAction.Minimize && !CanMinimize(Window))return false;
            if (!Available(Window,allowMaximized) && !((restoreNormal || restoreMax) && IsZoomed(Window) &&
                IsWindowVisible(Window) && !IsIconic(Window))) return false;
            return MonitorFromPoint(new Point(Area.Left + Area.Width/2, Area.Top + Area.Height/2),0) != IntPtr.Zero;
        }

        internal Position Rollback()
        {
            if(restoreNormal && IsZoomed(Window))return SwapSlot(Window,Window,false);
            if(Minimize==MinimizeAction.Restore && IsIconic(Window))
                return new Position(Window,Area,false,false,restoreMax,MinimizeAction.Minimize);
            return new Position(Window,Frame(Window),false,restoreMax,IsZoomed(Window),
                Minimize==MinimizeAction.Minimize ? MinimizeAction.Restore : MinimizeAction.None);
        }

        internal bool Move()
        {
            Rect raw;
            if (!Valid())return false;
            if (Minimize==MinimizeAction.Minimize)
            {
                ShowWindow(Window,6); // SW_MINIMIZE
                return IsIconic(Window);
            }
            if (Minimize==MinimizeAction.Restore && IsIconic(Window))
            {
                ShowWindow(Window,restoreMax?3:9);
                if(IsIconic(Window))return false;
            }
            if(maximizedSlot.Length!=0)
            {
                string screen=Screen.FromRectangle(Area).DeviceName;
                if(IsZoomed(Window) && Screen.FromHandle(Window).DeviceName==screen)return true;
                var placement=maximizedSlot;
                placement.Show=1; // Place the normal window on the destination first.
                if(!SetWindowPlacement(Window,ref placement))return false;
                placement.Show=3;
                return SetWindowPlacement(Window,ref placement) && IsZoomed(Window) &&
                    Screen.FromHandle(Window).DeviceName==screen;
            }
            if (restoreNormal && IsZoomed(Window)) ShowWindow(Window,9);
            if (restoreMax && IsZoomed(Window)) return true;
            if (!GetWindowRect(Window, out raw)) return false;
            Rectangle frame = VisibleFrame(Window, raw.Bounds);
            int l = frame.Left - raw.Left, t = frame.Top - raw.Top;
            int r = raw.Right - frame.Right, b = raw.Bottom - frame.Bottom;
            // Re-evaluate after a monitor change, since the border may change with DPI.
            var target = keepGrip ? KeepGrip(Area,l,r,BottomGrip(Window,frame,b)) : Area;
            if (frame == target && !restoreMax) return true;
            if (Math.Max(Math.Max(Math.Abs(l),Math.Abs(t)), Math.Max(Math.Abs(r),Math.Abs(b))) > 64)
                return false;
            bool ok=SetWindowPos(Window, IntPtr.Zero, target.Left-l, target.Top-t,
                target.Width+l+r, target.Height+t+b, 0x0014 | 0x0200 | (restoreMax ? 0U : 0x4000U));
            if (ok && restoreMax)ShowWindow(Window,3);
            return ok;
        }
    }
}

// Keep the exact set of windows shown in the preview until the click.
internal sealed class Arrangement
{
    internal enum Choice { Tile, Exclude, Minimize }
    internal Rectangle Work;
    internal Native.Position[] Before;
    internal Rectangle[] Targets;
    internal bool Maximized;
    internal Choice[] Choices;
    readonly Stack<int> changes=new Stack<int>();
    Rectangle[] limits;
    Size[] minimum;
    int spacing;
    internal bool CanRevert { get { return changes.Count>0; } }
    internal int Count(Choice choice) { return Array.FindAll(Choices,c=>c==choice).Length; }

    // Keep original indices stable even when the source window is removed.
    bool Reflow()
    {
        var keep=new List<int>();
        for(int i=0;i<Before.Length;i++)
        {
            if(Choices[i]!=Choice.Tile)continue;
            keep.Add(i);
            if(!minimum[i].IsEmpty)continue;
            var item=Before[i];
            Native.Rect raw;
            var min=Native.Minimum(item.Window);
            if(min.IsEmpty || !Native.GetWindowRect(item.Window,out raw))return false;
            minimum[i]=new Size(Math.Max(160,min.Width),Math.Max(100,min.Height));
            int bottom=Native.BottomGrip(item.Window,item.Area,raw.Bottom-item.Area.Bottom);
            limits[i]=Native.KeepGrip(Work,item.Area.Left-raw.Left,raw.Right-item.Area.Right,bottom);
        }
        var next=new Rectangle[Before.Length];
        if(keep.Count==1 && Before.Length==1)next[0]=Before[0].Area;
        else if(keep.Count==1)
        {
            int i=keep[0];
            if(limits[i].Width<minimum[i].Width || limits[i].Height<minimum[i].Height)return false;
            next[i]=limits[i];
        }
        else if(keep.Count>1)
        {
            var cells=Layout.Arrange(Work,keep.ConvertAll(i=>Before[i].Area).ToArray(),
                keep.ConvertAll(i=>minimum[i]).ToArray(),keep.ConvertAll(i=>limits[i]).ToArray(),spacing);
            if(cells==null)return false;
            for(int i=0;i<keep.Count;i++)next[keep[i]]=cells[i];
        }
        Targets=next;
        return true;
    }

    internal bool Remove(int index,Choice choice)
    {
        if(Choices[index]!=Choice.Tile || choice==Choice.Tile)return false;
        Choices[index]=choice;
        if(!Reflow()){Choices[index]=Choice.Tile;return false;}
        changes.Push(index);
        return true;
    }

    internal void Revert()
    {
        if(!CanRevert)return;
        Choices[changes.Pop()]=Choice.Tile;
        // Before a direct minimize the original windows might only fit overlapped.
        if(!Reflow())Targets=Array.ConvertAll(Before,item=>item.Area);
    }

    internal static Arrangement Create(IntPtr source,Rectangle original,bool zoomed,Rectangle work,
        List<Native.Position> windows,int gap,bool minimizeSource=false)
    {
        var items=new List<Native.Position>{new Native.Position(source,original,false,false,zoomed)};
        foreach(var item in windows)
        {
            if(item.Window!=source && item.Valid() && Screen.FromHandle(item.Window).WorkingArea==work &&
                Native.GetAncestor(item.Window,3)==item.Window) items.Add(item);
        }
        if(items.Count<2 && !minimizeSource)return null;
        var plan=new Arrangement{Work=work,Before=items.ToArray(),Maximized=zoomed,
            limits=new Rectangle[items.Count],minimum=new Size[items.Count],spacing=gap,Choices=new Choice[items.Count]};
        if(minimizeSource)return plan.Remove(0,Choice.Minimize)?plan:null;
        return plan.Reflow()?plan:null;
    }
}

internal sealed partial class DeskFit
{
    readonly List<Native.Position[]> history = new List<Native.Position[]>();
    readonly ToolStripMenuItem undoItem = new ToolStripMenuItem(Ui.T("元に戻す","Undo"));
    readonly Timer correction = new Timer { Interval = 190 };
    Native.Position[] pending, pendingSwapUndo;

    void Notice(string message)
    {
        tray.ShowBalloonTip(2400, "DeskFit", message, ToolTipIcon.Info);
    }

    void Place(IntPtr w, Rectangle from, Rectangle to, IntPtr other, bool wasMaximized=false)
    {
        if (from.IsEmpty || to.IsEmpty) return;
        var previous = new List<Native.Position> { new Native.Position(w,from,false,false,wasMaximized) };
        var next = new List<Native.Position> { new Native.Position(w,to,true) };
        if (other != IntPtr.Zero)
        {
            previous.Add(new Native.Position(other,to));
            next.Add(new Native.Position(other,from,true));
            Exchange(previous.ToArray(),next.ToArray());
            return;
        }
        if (!MoveTogether(next.ToArray())) return;
        Remember(previous.ToArray());
    }

    void SwapMaximized(IntPtr first,IntPtr second)
    {
        var before=new[]{Native.Position.SwapSlot(first,first,false),Native.Position.SwapSlot(second,second,false)};
        var next=new[]{Native.Position.SwapSlot(first,second,true),Native.Position.SwapSlot(second,first,true)};
        if(Array.Exists(before,p=>p==null) || Array.Exists(next,p=>p==null))return;
        Exchange(before,next);
        Native.SetForegroundWindow(first);
    }

    void Exchange(Native.Position[] before,Native.Position[] next)
    {
        if(Native.SwapPreview(before[0].Window,before[0].Area,before[1].Window,before[1].Area).IsEmpty)
        {
            // Alt-drag has already moved the first window to the drop point.
            if(Native.Frame(before[0].Window)!=before[0].Area)before[0].Move();
            Notice(Ui.T("両方の窓が収まることを確認できません","Can't confirm that both windows fit"));
            return;
        }
        if(!MoveTogether(next))return;
        Remember(before);
        pendingSwapUndo=before;
    }

    void Remember(Native.Position[] previous)
    {
        history.Add(previous);
        if (history.Count > 10) history.RemoveAt(0);
    }

    void Arrange(Arrangement plan)
    {
        if(plan==null)return;
        var source=plan.Before[0].Window;
        var previous=new List<Native.Position>();
        var next=new List<Native.Position>();
        for(int i=0;i<plan.Before.Length;i++)
        {
            if(plan.Choices[i]==Arrangement.Choice.Exclude)continue;
            var item=plan.Before[i];
            if(!item.Valid() || Native.Frame(item.Window)!=item.Area ||
               Native.IsZoomed(item.Window)!=(i==0 && plan.Maximized) ||
               (plan.Choices[i]==Arrangement.Choice.Minimize && !Native.CanMinimize(item.Window)) ||
               Screen.FromHandle(item.Window).WorkingArea!=plan.Work)
            {
                Notice(Ui.T("窓の状態が変わりました。ミニマップを開き直してください。",
                    "Windows changed. Reopen the minimap to arrange them."));
                return;
            }
        }
        bool restoreSource=plan.Maximized && plan.Choices[0]==Arrangement.Choice.Tile;
        if(restoreSource)Native.ShowWindow(source,9);
        IntPtr focus=IntPtr.Zero;
        for(int i=0;i<plan.Before.Length;i++)
        {
            if(plan.Choices[i]!=Arrangement.Choice.Tile)continue;
            var item=plan.Before[i];
            if(focus==IntPtr.Zero)focus=item.Window;
            if(i==0 && restoreSource)
                item=new Native.Position(source,Native.Frame(source),false,false,true);
            else if(item.Area==plan.Targets[i])continue;
            previous.Add(item);
            next.Add(new Native.Position(item.Window,plan.Targets[i],true));
        }
        // Apply minimizes last, in the same undo group as the tiled windows.
        for(int i=0;i<plan.Before.Length;i++)
        {
            if(plan.Choices[i]!=Arrangement.Choice.Minimize)continue;
            var item=plan.Before[i];
            bool max=i==0 && plan.Maximized;
            previous.Add(new Native.Position(item.Window,item.Area,false,false,max,Native.MinimizeAction.Restore));
            next.Add(new Native.Position(item.Window,item.Area,false,false,max,Native.MinimizeAction.Minimize));
        }
        if(next.Count>0 && MoveTogether(next.ToArray()))Remember(previous.ToArray());
        else if(restoreSource)Native.ShowWindow(source,3);
        if(focus!=IntPtr.Zero)Native.SetForegroundWindow(focus);
    }

    bool MoveTogether(Native.Position[] targets)
    {
        correction.Stop();
        foreach (var item in targets) if (!item.Valid()) return false;
        var rollback = new List<Native.Position>();
        foreach (var item in targets)
        {
            var current = item.Rollback();
            if (current==null || !item.Move())
            {
                if(current!=null && item.IsSwapSlot)current.Move();
                foreach (var old in rollback) old.Move();
                Notice(Ui.T("位置を変更できませんでした。ウィンドウの状態を確認してください。","Couldn't move the window. Check its state."));
                return false;
            }
            rollback.Add(current);
        }
        pending = targets;
        pendingSwapUndo = null;
        correction.Start();
        RefreshSoon();
        return true;
    }

    void CorrectFrames(object sender, EventArgs e)
    {
        correction.Stop();
        // Different monitor scale factors can change the invisible border after the move.
        if (held || Native.Pressed(1) || Native.Pressed(2)) return;
        foreach (var target in pending)
            if(target.Minimize==Native.MinimizeAction.None)target.Move();
        // Some apps enforce a different size after a DPI change, even though
        // SetWindowPos succeeded. Roll back the pair instead of leaving an overlap.
        var undo=pendingSwapUndo;
        if(undo==null || history.Count==0 || history[history.Count-1]!=undo)return;
        foreach(var target in pending)
        {
            if(target.IsSwapSlot || !target.Valid())continue;
            var actual=Native.Frame(target.Window);
            if(actual.IsEmpty || Rectangle.Inflate(target.Area,1,1).Contains(actual))continue;
            if(MoveTogether(undo))
            {
                history.RemoveAt(history.Count-1);
                Notice(Ui.T("窓が枠に収まらないため交換を取り消しました","Swap undone because a window did not fit"));
            }
            break;
        }
    }

    void Undo()
    {
        if (held || settle.Enabled) return;
        if (history.Count == 0) { Notice(Ui.T("元に戻せる配置はありません。","Nothing to undo.")); return; }
        int last = history.Count-1;
        var previous = history[last];
        foreach (var item in previous)
        {
            if (!item.Valid())
            {
                history.RemoveAt(last);
                Notice(Ui.T("対象のウィンドウが閉じているか、現在の状態では復元できません。","The window is closed or can't be restored in its current state."));
                return;
            }
        }
        if (MoveTogether(previous)) history.RemoveAt(last);
    }
}
