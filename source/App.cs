using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Pt=System.Drawing.Point;
using RectI=System.Drawing.Rectangle;
using Shape=System.Windows.Shapes;

[assembly: AssemblyTitle("Assistling")]
[assembly: AssemblyProduct("Assistling")]
[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]
[assembly: AssemblyInformationalVersion("1.2.1")]
namespace Assistant {
 internal partial class Companion {
    static Window Load(string name){
        using(Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            return (Window)XamlReader.Load(stream);
    }
    internal readonly Window orb=Load("Orb.xaml"), panel=Load("Panel.xaml");
    readonly Options prefs;
    readonly TextBox input,answer;
    readonly PasswordBox key;
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly List<Turn> history=new List<Turn>();
    readonly bool testing;
    bool placing,dragging,pressed,editLocal,transient,previewBusy;
    Pt down,origin;
    int page,serial,previewID,seconds;
    double dpi=1;
    DateTime nextTip=DateTime.UtcNow.AddSeconds(24),dismiss=DateTime.MaxValue;
    string activeGroup="Windows",title="Assistling";
    CancellationTokenSource busy;
    T Get<T>(string name) where T:class {return (T)panel.FindName(name);}
    Button Btn(string name){return Get<Button>(name);}
    TextBlock Text(string name){return Get<TextBlock>(name);}
    void See(string name,bool yes){Get<UIElement>(name).Visibility=yes?Visibility.Visible:Visibility.Collapsed;}
    void On(string name,Action action){Btn(name).Click+=delegate{action();};}
    static Brush Paint(string html){return (Brush)new BrushConverter().ConvertFromString(html);}
    internal Companion(bool test){
        testing=test;prefs=test?new Options():Options.Load();
        input=Get<TextBox>("Input");answer=Get<TextBox>("Answer");key=Get<PasswordBox>("ApiKey");
        orb.ToolTip="Assistling   ·   Click to chat, drag to move, right-click for settings";
        orb.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            pressed=true;dragging=false;down=Forms.Cursor.Position;origin=new Pt((int)Math.Round(orb.Left*dpi),(int)Math.Round(orb.Top*dpi));orb.CaptureMouse();e.Handled=true;
        };
        orb.MouseMove+=delegate{
            if(!pressed || Mouse.LeftButton!=MouseButtonState.Pressed)return;
            Pt p=Forms.Cursor.Position;
            int dx=p.X-down.X,dy=p.Y-down.Y;
            if(!dragging && Math.Abs(dx)+Math.Abs(dy)<5)return;
            dragging=true;Move(origin.X+dx,origin.Y+dy,Forms.Screen.FromPoint(p).WorkingArea);
        };
        orb.MouseLeftButtonUp+=delegate{
            if(!pressed)return;
            pressed=false;orb.ReleaseMouseCapture();
            if(dragging){
                prefs.X=(int)Math.Round(orb.Left*dpi);prefs.Y=(int)Math.Round(orb.Top*dpi);
                if(!testing)try{prefs.Save(prefs.ProtectedKey!=null);}catch{}
                dragging=false;
            }else if(panel.IsVisible && !transient)Collapse();else Open(true);
        };
        orb.LostMouseCapture+=delegate{pressed=false;};
        orb.MouseRightButtonUp+=delegate{if(busy==null)Settings();else if(watched!=null)StopWatching(true);else Open(true);};
        orb.MouseEnter+=delegate{Zoom(1.064);};
        orb.MouseLeave+=delegate{Zoom(1);};
        panel.SizeChanged+=delegate{Place();};
        panel.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(!quitting && !testing){e.Cancel=true;panel.Dispatcher.BeginInvoke(new Action(Collapse));}
        };
        InitAppearance();
        panel.PreviewMouseDown+=delegate{Keep();};
        input.GotKeyboardFocus+=delegate{Keep();};
        input.TextChanged+=delegate{See("Placeholder",input.Text.Length==0);UpdateAsk();};
        input.PreviewKeyDown+=delegate(object s,KeyEventArgs e){
            if(e.Key==Key.Enter && Keyboard.Modifiers!=ModifierKeys.Shift){e.Handled=true;if(busy==null)Submit();}
        };
        key.PasswordChanged+=delegate{See("KeyHint",key.Password.Length==0);};
        On("Close",Collapse);On("Prefs",delegate{if(page==0)Settings();else Return();});
        On("Connect",Settings);On("Tip",delegate{Hint(false,false);});On("Fact",delegate{Hint(true,false);});
        On("Copy",delegate{try{Clipboard.SetText(answer.Text);Text("Heading").Text="Copied";}catch{Text("Heading").Text="Clipboard busy";}});
        On("Send",delegate{if(busy!=null)Cancel();else Submit();});
        On("Screen",delegate{if(watched!=null || attached!=null)StopWatching(true);else Pick();});
        On("Back",delegate{if(preview!=null||previewBusy)Pick();else Return();});On("Refresh",Pick);
        On("Attach",AttachOnce);On("Watch",StartWatching);On("StopShare",delegate{StopWatching(true);});
        InitPlan();nextTip=DateTime.UtcNow.AddSeconds(prefs.TipSeconds);On("Cloud",delegate{Provider(false);});On("Local",delegate{Provider(true);});
        On("Save",Save);On("Exit",Quit);
        On("Clear",delegate{StopWatching(false);history.Clear();input.Clear();Return();Say("Assistling","Chat cleared. What would you like to ask?","",true);});
        On("GetKey",delegate{Browse("https://platform.openai.com/api-keys");});
        On("OllamaSite",delegate{Browse("https://ollama.com/download/windows");});
        orb.Closed+=delegate{if(!testing && !quitting)Quit();};
        timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=delegate{Tick();};
        Welcome();
    }
    void Welcome(){
        Say("Assistling",prefs.Ready?"What are you working on? Click Ask to type a question or share a window.":"I can suggest shortcuts for the app you're using. Set up AI to ask questions or share a window for live tips.","",true);
    }
    internal void Start(){
        var source=HwndSource.FromHwnd(new WindowInteropHelper(orb).EnsureHandle());
        if(source!=null && source.CompositionTarget!=null)dpi=source.CompositionTarget.TransformToDevice.M11;
        RectI work=Forms.Screen.PrimaryScreen.WorkingArea;
        int x=prefs.X??(work.Right-(int)(180*dpi)),y=prefs.Y??(work.Top+(int)(work.Height*.32));
        if(prefs.X.HasValue && prefs.Y.HasValue)work=Forms.Screen.FromPoint(new Pt(x+(int)(orb.Width*dpi/2),y+(int)(orb.Height*dpi/2))).WorkingArea;
        Move(x,y,work);orb.Show();panel.Owner=orb;
        Open(false);dismiss=DateTime.UtcNow.AddSeconds(20);timer.Start();
    }
    bool quitting;
    void Quit(){quitting=true;if(connecting!=null)connecting.Cancel();timer.Stop();if(busy!=null)busy.Cancel();if(!testing)Application.Current.Shutdown();}
    void Zoom(double n){
        var t=(ScaleTransform)((Grid)orb.FindName("Ball")).RenderTransform;
        var a=new DoubleAnimation(n,TimeSpan.FromMilliseconds(135));
        t.BeginAnimation(ScaleTransform.ScaleXProperty,a);t.BeginAnimation(ScaleTransform.ScaleYProperty,a);
    }
    static double Clamp(double n,double min,double max){return Math.Max(min,Math.Min(max,n));}
    void Move(int x,int y,RectI work){
        orb.Left=Clamp(x/dpi,work.Left/dpi,work.Right/dpi-orb.Width);
        orb.Top=Clamp(y/dpi,work.Top/dpi,work.Bottom/dpi-orb.Height);
        if(page==3)RememberCentre();
        if(work!=layoutArea || layoutDpi!=dpi)ApplyLook();else Place();
    }
    void Place(){
        if(placing || double.IsNaN(orb.Left))return;
        placing=true;
        try {
            var work=CurrentArea();
            double l=work.Left/dpi,r=work.Right/dpi,t=work.Top/dpi,b=work.Bottom/dpi;
            double z=panel.Width/408;
            double h=panel.ActualHeight>0?panel.ActualHeight:210*z;
            bool left=orb.Left-l>=panel.Width-7*z || orb.Left-l>r-orb.Left-orb.Width;
            panel.Left=Clamp(left?orb.Left-panel.Width+7*z:orb.Left+orb.Width-7*z,l,r-panel.Width);
            double row=page==0 && expanded?Get<Border>("Composer").ActualHeight+7:0;
            double bottom=h/z-row-20;
            double anchor=orb.Top+orb.Height/2;
            panel.Top=Clamp(anchor-(bottom-37)*z,t,b-h);
            var tail=Get<Shape.Path>("Tail");
            tail.HorizontalAlignment=left?HorizontalAlignment.Right:HorizontalAlignment.Left;
            var group=(TransformGroup)tail.RenderTransform;
            ((ScaleTransform)group.Children[0]).ScaleX=left?1:-1;
            ((TranslateTransform)group.Children[1]).X=left?14:-14;
            double offset=Clamp(bottom-(anchor-panel.Top)/z-14,16,Math.Max(16,bottom-55));
            tail.Margin=new Thickness(15,0,15,offset);
        } finally {placing=false;}
    }
    void Keep(){transient=false;dismiss=DateTime.MaxValue;}
    void Open(bool focus){
        Place();
        if(!panel.IsVisible){
            panel.Show();panel.UpdateLayout();Place();
            if(!testing)panel.BeginAnimation(Window.OpacityProperty,new DoubleAnimation(0,panel.Opacity,TimeSpan.FromMilliseconds(135)){FillBehavior=FillBehavior.Stop});
        }
        if(focus){Keep();panel.Activate();if(page==0)FocusChat();}
    }
    void Collapse(){
        panel.Hide();Keep();Tuck();
        if(page!=0)Return();
    }
    void Return(){
        if(connecting!=null)connecting.Cancel();
        previewID++;previewBusy=false;preview=null;selected=null;Get<Image>("Preview").Source=null;
        Get<StackPanel>("Choices").Children.Clear();key.Clear();
        Page(0);Text("Heading").Text=title;ShareState();if(panel.IsVisible)FocusChat();
    }
    void Page(int id){
        if(id!=0)Tuck();
        page=id;See("Chat",id==0);See("Composer",id==0 && expanded);See("Config",id==1);See("Picker",id==2);See("Look",id==3);
        See("Copy",id==0);See("Prefs",id==0||id==1);Btn("Prefs").ToolTip=id==0?"Settings":"Back to chat";
        ApplyLook();
        if(id!=0)Keep();
        Place();
    }
    void Say(string heading,string msg,string q="",bool quick=false){
        title=heading;
        if(page==0)Text("Heading").Text=title;
        Text("Question").Text=q;See("Question",q.Length>0);
        answer.Text=msg;answer.ScrollToHome();See("Quick",quick);See("Connect",!prefs.Ready);UpdateAsk();
    }
    void Flash(){
        transient=true;dismiss=DateTime.UtcNow.AddSeconds(15);Open(false);
    }
    void Hint(bool fact,bool automatic){
        string group=fact?"Facts":activeGroup;
        Say(fact?"Fun fact":group+" tip",Hints.Get(group),"",!automatic);
        if(automatic)Flash();else FocusChat();
    }
    void Settings(){
        if(busy!=null || connecting!=null)return;
        if(watched!=null){StopWatching(false);Say("Assistling","Window sharing stopped.");}
        Page(1);Text("Heading").Text="Settings   ·   v1.2.1";Text("ConfigNote").Text="";
        key.Password=prefs.Key;Get<CheckBox>("Remember").IsChecked=prefs.ProtectedKey!=null;
        LoadSetup();Open(true);
    }
    void Browse(string link){
        try{Process.Start(new ProcessStartInfo(link){UseShellExecute=true});}catch{Text("ConfigNote").Text=link;}
    }
    void Save(){
        string k=key.Password.Trim();
        if(k.Length>0 && (!k.StartsWith("sk-") || k.IndexOfAny(new[]{' ','\n','\t','\r'})>=0)){
            Provider(false);Text("ConfigNote").Text="Use an OpenAI API key starting with sk- or leave the field empty for built-in tips.";return;
        }
        bool changed=prefs.Plan!=editPlan || prefs.Local!=editLocal || k!=prefs.Key;
        if(!SavePlan())return;
        if(changed){StopWatching(false);history.Clear();}
        prefs.Key=k;Status();
        if(!testing)try{prefs.Save(Get<CheckBox>("Remember").IsChecked==true);}catch{Text("ConfigNote").Text="Couldn’t save settings on this PC. Changes apply for this session.";return;}
        Return();Welcome();
        if(prefs.Ready)Say("Assistling","Using "+prefs.Provider+". "+(input.Text.Length>0?"Click Draft to review your question, then press Enter to send.":"Click Ask to type a question or share a window."),"",true);
    }
    void Tick(){
        var now=DateTime.UtcNow;
        if(++seconds%5==0){
            var t=(ScaleTransform)((StackPanel)orb.FindName("Eyes")).RenderTransform;
            t.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1,.12,TimeSpan.FromMilliseconds(85)){AutoReverse=true,FillBehavior=FillBehavior.Stop});
        }
        if(panel.IsVisible && now>=dismiss && !panel.IsMouseOver && !panel.IsActive && busy==null && input.Text.Length==0)Collapse();
        if(watched!=null){WatchTick(now);return;}
        if(!prefs.Tips || prefs.TipSeconds<=0 || page!=0 || busy!=null || attached!=null || Desktop.Idle())return;
        string app=Desktop.ForegroundApp();
        if(app.Length==0)return;
        activeGroup=Hints.Group(app);
        if(panel.IsVisible || now<nextTip || input.Text.Length!=0 || dragging)return;
        Hint(activeGroup=="Windows" && seconds%2==0,true);
        nextTip=now.AddSeconds(prefs.TipSeconds);
    }
 }
 internal static class Program {
    [STAThread] static int Main(string[] args){
        bool selftest=args.Length>0 && args[0]=="--test";
        try{
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            ServicePointManager.Expect100Continue=false;
            bool created;
            using(var mutex=new Mutex(true,"Local\\Assistling.Desktop.1"+(selftest?".Test":""),out created)){
                if(!created){
                    if(!selftest)MessageBox.Show("Assistling is already running. Click the floating icon to chat or right-click it for settings.","Assistling");
                    return 0;
                }
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var ui=new Companion(selftest);
                if(selftest){ui.Tests();return 0;}
                ui.Start();app.Run();GC.KeepAlive(mutex);
            }
            return 0;
        }catch(Exception ex){
            if(selftest)File.WriteAllText("test-error.txt",ex.ToString());
            else MessageBox.Show("Assistling could not start. "+ex.GetType().Name,"Assistling");
            return 1;
        }
    }
 }
}
