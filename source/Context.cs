using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace Assistant {
 internal sealed class WindowRef {
    internal IntPtr Hwnd;
    internal uint Pid;
    internal string Name, Title;
    public override string ToString() { return Name + "   ·   " + Title; }
 }
 internal sealed class Frame {
    internal byte[] Jpeg, Sample;
    internal bool Changed(Frame last) {
        if(last==null) return true;
        int changed=0;
        for(int i=0;i<Sample.Length;i++) if(Math.Abs(Sample[i]-last.Sample[i])>16) changed++;
        return changed>Sample.Length/65;
    }
 }
 internal static class Desktop {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint size,time; }
    delegate bool EnumProc(IntPtr h, IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc fn, IntPtr param);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
    static readonly int Self=Process.GetCurrentProcess().Id;
    static readonly Regex Private=new Regex(@"keepass|1password|bitwarden|lastpass|authenticator|protonpass|credentialui|password|passcode|private browsing|inprivate|incognito|sign[ -]?in|log[ -]?in|online banking|two.factor|verification code|api keys|secret key",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static uint Id(IntPtr h) {uint p; GetWindowThreadProcessId(h,out p); return p;}
    internal static bool Idle() {
        var i=new LastInput{size=8};
        return !GetLastInputInfo(ref i) || unchecked((uint)Environment.TickCount-i.time)>90000;
    }
    static string App(uint id) {
        try {using(var p=Process.GetProcessById((int)id))return p.ProcessName;}
        catch{return "";}
    }
    internal static string ForegroundApp() {
        uint p=Id(GetForegroundWindow());
        return p==Self || p==0 ? "" : App(p);
    }
    internal static bool OwnForeground() {return Id(GetForegroundWindow())==Self;}
    internal static string Caption(IntPtr h) {
        var s=new StringBuilder(512); GetWindowText(h,s,s.Capacity); return s.ToString().Trim();
    }
    internal static bool Allowed(string name,string title) {
        return name.Length>0 && title.Length>0 && title!="Program Manager" && !Private.IsMatch(name+" "+title);
    }
    static bool Visible(IntPtr h) {
        int cloaked;
        return h!=IntPtr.Zero && IsWindowVisible(h) && !IsIconic(h) &&
            (DwmGetWindowAttribute(h,14,out cloaked,4)!=0 || cloaked==0);
    }
    internal static List<WindowRef> Choices() {
        var result=new List<WindowRef>();
        EnumWindows(delegate(IntPtr h, IntPtr param) {
            uint id=Id(h);
            if(id!=Self && id!=0 && Visible(h)){
                string title=Caption(h);
                if(title.Length>0) {
                    string name=App(id);
                    if(Allowed(name,title))result.Add(new WindowRef{Hwnd=h,Pid=id,Name=name,Title=title});
                }
            }
            return true;
        },IntPtr.Zero);
        return result;
    }
    internal static bool Exists(WindowRef w) {return w!=null && Id(w.Hwnd)==w.Pid;}
    internal static bool Valid(WindowRef w) {
        return Exists(w) && Visible(w.Hwnd) && Allowed(w.Name,Caption(w.Hwnd));
    }
    static int capturePending;
    internal static async Task<Frame> Capture(WindowRef w) {
        if(Interlocked.CompareExchange(ref capturePending,1,0)!=0)throw new Friendly("The previous window is still busy. Try again in a moment.");
        var job=Task.Run(delegate {
            try {return ReadWindow(w);}
            finally {Interlocked.Exchange(ref capturePending,0);}
        });
        if(await Task.WhenAny(job,Task.Delay(3500))!=job)throw new Friendly("That window isn’t responding. Pick another one.");
        return await job;
    }
    // Render just the selected HWND. Never fall back to copying a desktop rectangle.
    static Frame ReadWindow(WindowRef w) {
        Rect r;
        if(!Valid(w) || IsHungAppWindow(w.Hwnd) || !GetWindowRect(w.Hwnd,out r))throw new Friendly("Window unavailable or private. Choose another window.");
        string title=Caption(w.Hwnd);
        int width=r.R-r.L,height=r.B-r.T;
        if(width<64 || height<64 || width>10000 || height>10000 || (long)width*height>34000000)throw new Friendly("Resize the window and try again.");
        using(var source=new Bitmap(width,height,PixelFormat.Format24bppRgb)){
            using(var g=Graphics.FromImage(source)){
                g.Clear(Color.Black);
                IntPtr dc=g.GetHdc();
                try{if(!PrintWindow(w.Hwnd,dc,2))throw new Friendly("Windows could not capture that app.");}
                finally{g.ReleaseHdc(dc);}
            }
            if(!Valid(w)||Caption(w.Hwnd)!=title)throw new Friendly("The window changed during capture. Please try again.");
            return Compress(source);
        }
    }
    internal static Frame Compress(Bitmap source) {
        var result=new Frame{Sample=new byte[48*32*3]};
        int pos=0,bright=0;
        using(var small=new Bitmap(source,48,32)){
            for(int y=0;y<32;y++)for(int x=0;x<48;x++){
                Color c=small.GetPixel(x,y);
                result.Sample[pos++]=c.R;result.Sample[pos++]=c.G;result.Sample[pos++]=c.B;
                if(c.R+c.G+c.B>54)bright++;
            }
        }
        if(bright<10)throw new Friendly("This window returned a blank image. Try a different app.");
        double scale=Math.Min(1,1280.0/Math.Max(source.Width,source.Height));
        using(var scaled=new Bitmap(source,Math.Max(1,(int)(source.Width*scale)),Math.Max(1,(int)(source.Height*scale))))
        using(var stream=new MemoryStream()){
            scaled.Save(stream,ImageFormat.Jpeg);
            result.Jpeg=stream.ToArray();
        }
        return result;
    }
 }
 internal static class Hints {
    static readonly Dictionary<string,string[]> Sets=new Dictionary<string,string[]> {
        {"Windows",new[]{
            "Press Win + Shift + S to snip just part of your screen. You can paste it straight into a message with Ctrl + V.",
            "Move the current window to your other monitor with Win + Shift + ← or →.",
            "Press Win + H to dictate into a text box. It works in this prompt bar too.",
            "Press Win + V to open clipboard history. You can pin a snippet you reuse often.",
            "Press Win + Z to pick a snap layout for the current window on Windows 11."}},
        {"VS Code",new[]{
            "Select a word and press Ctrl + D to add its next occurrence. Type once to edit both.",
            "Press Ctrl + Shift + O to jump to a function in the current file. Type a colon to group symbols by kind.",
            "Put the cursor on a variable and press F2 to rename it across references supported by your language extension.",
            "Use Alt + ↑ or ↓ to move a line or a whole selection without cutting and pasting."}},
        {"Browser",new[]{
            "Press Ctrl + Shift + T to reopen your last closed tab. Repeat to bring back earlier tabs.",
            "Press Ctrl + L to jump to the address bar. You can type a search straight away.",
            "Hold Ctrl and click a link to open it in a background tab without losing your place.",
            "Press Ctrl + 9 to jump straight to the last tab, however many you have open."}},
        {"Explorer",new[]{
            "Select a file and press Alt + Enter to see its size, location and other properties.",
            "Press Ctrl + Shift + N to create a folder and start naming it immediately.",
            "Press F2 to rename a file. Windows selects the name and leaves its extension alone."}},
        {"Word",new[]{"Press Shift + F3 to switch the selected text between lower case, upper case and title case.","Press Ctrl + Alt + 1 to turn the current paragraph into a first-level heading."}},
        {"Excel",new[]{"Press Ctrl + ; to insert today’s date as a fixed value.","Press Alt + = below a column of numbers to insert an AutoSum formula."}},
        {"Unity",new[]{"Select an object in the Hierarchy, hover over the Scene view and press F to frame it.","Click the lock in an Inspector to keep one object visible while selecting another."}},
        {"Terminal",new[]{"In Windows Terminal, press Ctrl + Shift + F to search through previous output.","Press Ctrl + Shift + T in Windows Terminal to open another tab with your default profile."}},
        {"Visual Studio",new[]{"Press Ctrl + K, then Ctrl + D to format the current document.","Press F12 on a symbol to go to its definition. Alt + F12 peeks at it inline."}},
        {"VLC",new[]{"Press E while a video is paused to advance by a single frame.","Press T to show how far through the video you are."}},
        {"Facts",new[]{"A 144 Hz monitor refreshes about every 6.94 milliseconds. At 170 Hz that drops to about 5.88 milliseconds.","A full 2560 × 1440 frame has nearly 78% more pixels than a 1920 × 1080 frame.","Counting from zero, ten binary digits can represent every whole number from 0 to 1,023.","A byte has 256 possible values. That’s why an 8-bit colour channel goes from 0 to 255.","A day on Venus, measured by one full rotation, lasts longer than its year.","The dots above lowercase i and j are called tittles."}}
    };
    static Dictionary<string,int> Next=new Dictionary<string,int>();
    internal static string Group(string name) {
        switch(name.ToLowerInvariant()){
            case "code":case "code - insiders":case "cursor":return "VS Code";
            case "chrome":case "firefox":case "msedge":case "opera":case "brave":case "vivaldi":return "Browser";
            case "explorer":return "Explorer";
            case "winword":return "Word";case "excel":return "Excel";case "unity":return "Unity";
            case "windowsterminal":return "Terminal";case "devenv":return "Visual Studio";case "vlc":return "VLC";
            default:return "Windows";
        }
    }
    internal static string Get(string group) {
        int i; if(!Next.TryGetValue(group,out i))i=0;
        string[] list=Sets[group];Next[group]=(i+1)%list.Length;return list[i];
    }
 }
}
