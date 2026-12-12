using System;
using System.Collections.Generic;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using D=System.Drawing;
using System.Diagnostics;

namespace Assistant {
 internal partial class Companion {
    readonly StringBuilder report=new StringBuilder();
    void Check(bool ok,string test) {
        if(!ok)throw new Exception(test);
        report.AppendLine("PASS   "+test);
    }
    static byte[] Render(Visual visual,double w,double h,double scale){
        var pixels=new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        pixels.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(pixels));
        using(var buffer=new MemoryStream()){encoder.Save(buffer);return buffer.ToArray();}
    }
    void Snapshot(string path) {
        panel.UpdateLayout();orb.UpdateLayout();
        double h=panel.ActualHeight,w=panel.Width,oz=orb.Width;
        double row=page==0 && expanded?Get<Border>("Composer").ActualHeight+7:0;
        double aw=w+oz+54;
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()){
            dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(31,52,93),Color.FromRgb(65,151,166),35),null,new Rect(0,0,aw,h+52),20,20);
            dc.PushOpacity(panel.Opacity);
            dc.DrawRectangle(new VisualBrush((Visual)panel.Content){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,w,h)},null,new Rect(25,26,w,h));
            dc.Pop();dc.PushOpacity(orb.Opacity);
            dc.DrawRectangle(new VisualBrush((Visual)orb.Content){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,oz,oz)},null,new Rect(25+w-7*w/408,Math.Max(10,h+26-(57+row)*w/408-oz/2),oz,oz));
            dc.Pop();
        }
        File.WriteAllBytes(path,Render(v,aw,h+52,2));
    }
    void ExportIcon(){
        byte[] png=Render((Visual)orb.Content,86,86,256.0/86);
        using(var wr=new BinaryWriter(File.Create("Assistling.ico"))){
            wr.Write((short)0);wr.Write((short)1);wr.Write((short)1);wr.Write(0);wr.Write((short)1);wr.Write((short)32);wr.Write(png.Length);wr.Write(22);wr.Write(png);
        }
    }
    sealed class Stub:HttpMessageHandler {
        internal string body,url,bearer;
        internal HttpStatusCode status=HttpStatusCode.OK;
        internal int calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            calls++;
            body=await request.Content.ReadAsStringAsync();
            url=request.RequestUri.AbsoluteUri;
            bearer=request.Headers.Authorization==null?null:request.Headers.Authorization.Parameter;
            string cloud="data: {\"type\":\"response.output_text.delta\",\"delta\":\"Simulated tip\"}\n\ndata: {\"type\":\"response.completed\"}\n\n";
            string local="{\"message\":{\"content\":\"Test answer\"},\"done\":true}\n";
            return new HttpResponseMessage(status){Content=new StringContent(bearer==null?local:cloud)};
        }
    }
    void PumpUntil(Func<bool> ready){
        if(ready())return;
        var frame=new DispatcherFrame();
        var poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(12)};
        var since=DateTime.UtcNow;
        poll.Tick+=delegate{if(ready() || (DateTime.UtcNow-since).TotalSeconds>8)frame.Continue=false;};
        poll.Start();Dispatcher.PushFrame(frame);poll.Stop();
        if(!ready())throw new Exception("Test timed out");
    }
    void Requests(WindowRef w){
        var stub=new Stub();
        using(testTransport=new HttpClient(stub)){
            prefs.Key="sk-synthetic";
            input.Clear();
            Page(2);Text("Heading").Text="Share a window";Preview(w);PumpUntil(()=>!previewBusy);
            Check(preview!=null && Get<Image>("Preview").Source!=null && stub.calls==0,"Preview is local until consent");
            Snapshot("preview-window.png");
            StartWatching();PumpUntil(()=>busy==null);
            Check(answer.Text=="Simulated tip" && watched==w && stub.calls==1,"Watch starts with selected image and displays tip"+(answer.Text=="Simulated tip"?"":" ("+answer.Text+" / "+stub.calls+")"));
            Check(stub.url=="https://api.openai.com/v1/responses" && stub.bearer==prefs.Key && stub.body.Contains("input_image"),"OpenAI transport selection with mock HTTP");
            input.Text="What does this show?";Submit();PumpUntil(()=>busy==null);
            Check(stub.calls==2 && stub.body.Contains("input_image") && stub.body.Contains("Simulated tip"),"Prompt with live capture and follow-up context");
            expires=DateTime.UtcNow.AddSeconds(-1);WatchTick(DateTime.UtcNow);
            Check(watched==null && last==null && stub.calls==2,"Timed watch expiry");
            Page(2);Text("Heading").Text="Share a window";Preview(w);PumpUntil(()=>!previewBusy);AttachOnce();
            input.Text="Tell me more";Submit();PumpUntil(()=>busy==null);
            Check(stub.body.Contains("input_image") && attached==null,"Single-use attachment");
            input.Text="Plain message";Submit();PumpUntil(()=>busy==null);
            Check(!stub.body.Contains("input_image"),"Next prompt is text only");
            stub.status=HttpStatusCode.Unauthorized;
            input.Text="Retry me";Submit();PumpUntil(()=>busy==null);
            Check(answer.Text.Contains("API key") && input.Text=="Retry me","API error restores unsent draft");
            stub.status=HttpStatusCode.OK;
            Provider(true);Save();
            Check(history.Count==0,"Changing providers clears conversation");
            Submit();PumpUntil(()=>busy==null);
            Check(stub.url=="http://127.0.0.1:11434/api/chat" && stub.bearer==null && answer.Text=="Test answer","Local request omits OpenAI authentication");
            input.Text="stop";Submit();Cancel();Check(busy==null && answer.Text.Contains("cancelled"),"Cancel from composer");
        }
    }
    void AppearanceChecks(){
        var json=new JavaScriptSerializer();
        var old=json.Deserialize<Options>("{\"Tips\":true,\"ApiSeconds\":60}");
        Check(old.UiSize==100 && old.Transparency==0 && old.ApiSeconds==60,"Old settings use normal size and solid colours");
        Check(!expanded && Btn("Ask").IsVisible && !Get<Border>("Composer").IsVisible,"Automatic bubble starts with compact Ask control");
        Btn("Ask").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(expanded && Get<Border>("Composer").IsVisible,"Click reveals prompt");
        Snapshot("expanded.png");
        Tuck();
        Check(TypeIntoAsk("W") && input.Text=="W" && expanded,"Typing keeps the opening character");
        input.AppendText("hat is the shortcut?");Tuck();
        Check(!expanded && Text("AskLabel").Text=="Draft" && input.Text=="What is the shortcut?","Tucking preserves unsent text");
        ExpandAsk();Check(input.CaretIndex==input.Text.Length,"Draft resumes at the end");
        input.Text="/help";Submit();
        Check(!expanded && input.Text.Length==0 && Text("AskLabel").Text=="Ask…","Sending returns to compact mode");
        Page(1);LoadSetup();Text("Heading").Text="Settings   ·   v1.2.1";Snapshot("settings-start.png");
        ShowLook();panel.UpdateLayout();
        Check(page==3 && !TypeIntoAsk("x") && !expanded,"Appearance controls never route text to chat");
        Check(sizeSlider.Template.FindName("PART_Track",sizeSlider) is Track && fadeSlider.Template.FindName("PART_Track",fadeSlider) is Track,"Both sliders have working track templates");
        iconSlider.Value=115;darkToggle.IsChecked=true;sizeSlider.Value=120;fadeSlider.Value=20;
        var track=(Track)sizeSlider.Template.FindName("PART_Track",sizeSlider);
        Check(track.Value==120 && track.Maximum==150 && ((Track)fadeSlider.Template.FindName("PART_Track",fadeSlider)).Value==20,"Slider tracks follow live settings");
        // WPF rounds top-level window dimensions to physical pixels at fractional DPI.
        Check(Math.Abs(orb.Width-98.9)*dpi<=1 && orb.Opacity==1 && Get<Border>("Sample").Background.Opacity==.8 && Get<Border>("Sample").Opacity==1 && panel.Opacity==1,"Size and transparency preview live while editor stays readable");
        Check(Text("SizeValue").Text=="120%" && Text("FadeValue").Text=="20%","Slider values update in percentages");
        Check(theme==true && Text("IconValue").Text=="115%","Separate live icon preview and dark mode");Check(((SolidColorBrush)Get<Border>("Bubble").Background).Color.R<60 && Get<Border>("Bubble").Background.Opacity==1,"Editor background updates with live theme");Snapshot("appearance.png");
        FinishLook(false);Check(theme==false,"Cancel restores light theme");
        Check(Math.Abs(orb.Width-86)*dpi<=1 && Math.Abs(panel.Width-408)*dpi<=1 && orb.Opacity==1,"Cancel restores appearance");
        ShowLook();iconSlider.Value=130;darkToggle.IsChecked=true;sizeSlider.Value=80;fadeSlider.Value=25;FinishLook(true);Return();
        var saved=json.Deserialize<Options>(json.Serialize(prefs));
        Check(saved.DarkMode && saved.IconSize==130 && saved.UiSize==80 && saved.Transparency==25 && prefs.Account==null,"Appearance persists independently of AI setup");
        Check(Math.Abs(panel.Width-326.4)*dpi<=1 && panel.Opacity==1 && Get<Border>("Bubble").Background.Opacity==.75 && Math.Abs(orb.Width-111.8)*dpi<=1,"Saved scale and transparency applied to chat");
        ExpandAsk();panel.UpdateLayout();
        Check(input.Opacity==1 && answer.Opacity==1 && input.Foreground.Opacity==1 && answer.Foreground.Opacity==1 && Get<Border>("Composer").Background.Opacity==.75,"Prompt and answer stay opaque");
        Check(((SolidColorBrush)answer.Foreground).Color.R>220 && ((SolidColorBrush)Get<Border>("Bubble").Background).Color.R<60,"Dark mode has light text on dark background");
        Snapshot("dark.png");
        var bounds=Get<Border>("Composer").TransformToAncestor(panel).TransformBounds(new Rect(Get<Border>("Composer").RenderSize));
        Check(Math.Abs(bounds.Width-372*.8)*dpi<3 && bounds.Bottom<=panel.ActualHeight+1,"Expanded prompt fits scaled chat");
        Tuck();
        Page(1);ShowLook();iconSlider.Value=150;sizeSlider.Value=150;fadeSlider.Value=75;FinishLook(true);Return();
        Check(Math.Abs(orb.Width-129)*dpi<=1 && panel.Opacity==1 && orb.Opacity==1 && Get<Border>("Bubble").Background.Opacity==.25,"Maximum size and transparency remain visible");
        Page(1);ShowLook();
        Check(panel.Opacity==1 && Btn("ApplyLook").IsVisible && panel.ActualHeight<=CurrentArea().Height/dpi+1,"Appearance stays accessible at maximum transparency");
        iconSlider.Value=70;fadeSlider.Value=0;
        Check(Math.Abs(orb.Width-60.2)*dpi<=1 && orb.Opacity==1,"Smallest icon and solid colour preview");
        Btn("ResetLook").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));FinishLook(true);Return();
        Check(prefs.IconSize==100 && !prefs.DarkMode && prefs.UiSize==100 && prefs.Transparency==0 && Math.Abs(panel.Width-408)*dpi<=1,"Reset restores default size and transparency");
    }
    internal void Tests(){
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(panel.Dispatcher));
        string events="event: response.output_text.delta\n\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"Hello \"}\n\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"world\"}\ndata: {\"type\":\"response.completed\"}\n";
        int pieces=0;
        Check(Brain.Read(new StringReader(events),false,x=>pieces++,CancellationToken.None).GetAwaiter().GetResult()=="Hello world" && pieces==2,"OpenAI stream fragment assembly");
        string local="{\"message\":{\"content\":\"Hey\"},\"done\":false}\n{\"message\":{\"content\":\"!\"},\"done\":true}\n";
        Check(Brain.Read(new StringReader(local),true,x=>{},CancellationToken.None).GetAwaiter().GetResult()=="Hey!","Ollama stream fragment assembly");
        try{Brain.Read(new StringReader(events),false,x=>{},new CancellationToken(true)).GetAwaiter().GetResult();Check(false,"Cancellation");}catch(OperationCanceledException){Check(true,"Cancellation");}
        var options=new Options{Key="synthetic-nonsecret"};
        Check(!new JavaScriptSerializer().Serialize(options).Contains(options.Key),"Plaintext key omitted from settings");
        Check(!Desktop.Allowed("KeePass","Example")&&!Desktop.Allowed("Browser","Sign in")&&Desktop.Allowed("Code","program.cs"),"Private window filters");
        Frame f;
        using(var image=new D.Bitmap(1600,900))
        using(var g=D.Graphics.FromImage(image)){
            g.Clear(D.Color.CadetBlue);f=Desktop.Compress(image);
            Check(!f.Changed(Desktop.Compress(image)),"Unchanged frame suppression");
            g.Clear(D.Color.Wheat);Check(f.Changed(Desktop.Compress(image)),"Changed frame detection");
            using(var decoded=new D.Bitmap(new MemoryStream(f.Jpeg)))Check(decoded.Width==1280 && decoded.Height==720,"JPEG size bound");
        }
        string cloud=Brain.Payload(false,history,"question",f,false);
        Check(cloud.Contains("input_image")&&cloud.Contains("\"store\":false")&&cloud.Contains("\"stream\":true")&&cloud.Contains("image/jpeg"),"Image request and storage flags");
        Check(!Brain.Payload(false,history,"question",null,false).Contains("input_image"),"Text only by default");
        Check(Brain.Payload(true,history,"question",f,false).Contains("\"images\""),"Local image format");
        Check(Hints.Group("Code")=="VS Code"&&Hints.Group("Firefox")=="Browser","Context mapping");
        Start();timer.Stop();Check(orb.IsVisible && panel.IsVisible && panel.Owner==orb,"App startup and owned floating window");
        Collapse();Check(!panel.IsVisible && orb.IsVisible,"Collapse to icon");Open(false);Check(panel.IsVisible,"Reopen from icon");
        placing=true;orb.Left=-22000;orb.Top=-20000;orb.UpdateLayout();
        panel.Left=-21500;panel.Top=-20000;placing=true;panel.Show();panel.UpdateLayout();
        ExportIcon();Snapshot("welcome.png");
        Check(panel.ActualHeight>145 && panel.ActualHeight<320,"WPF welcome layout");
        activeGroup="VS Code";Hint(false,true);Snapshot("Assistling-preview.png");
        Check(answer.Text.Contains("Ctrl + D"),"Quick tip UI");
        AppearanceChecks();
        input.Text="/fact";Submit();Check(answer.Text.Contains("144 Hz"),"Offline prompt");
        Page(1);Text("Heading").Text="Settings";LoadSetup();Provider(false);Snapshot("settings.png");
        Provider(true);Snapshot("local.png");Return();
        input.Text="test line";Say("Assistling","This is a longer reply. "+new string('t',1400),"Is the message scrollable?");
        panel.UpdateLayout();Check(panel.ActualHeight<475,"Long response scrolling");
        preview=f;AttachOnce();ShareState();Snapshot("attached.png");StopWatching(true);
        input.Clear();
        Page(2);Text("Heading").Text="Share a window";Text("PickNote").Text="Attach this image to one prompt or watch Code.";
        See("ListScroll",false);See("Notice",true);See("Watch",true);See("Attach",true);See("Refresh",false);
        Text("Notice").Text="Watch sends this image to OpenAI, then changed views every 30 seconds while this window is active. Prompts take a fresh image. New tabs and private content can appear. API charges apply.";
        Snapshot("sharing.png");Return();
        var dummy=new Window{Title="Synthetic Capture",ShowActivated=false,ShowInTaskbar=false,Left=-13000,Top=-10000,Width=400,Height=250,Background=Brushes.SkyBlue,Content=new TextBlock{Text="Sample document",FontSize=25}};
        dummy.Show();dummy.UpdateLayout();
        var w=new WindowRef{Hwnd=new WindowInteropHelper(dummy).Handle,Name="Test",Title=dummy.Title,Pid=(uint)Process.GetCurrentProcess().Id};
        var job=Desktop.Capture(w);
        var pump=new DispatcherFrame();job.ContinueWith(t=>panel.Dispatcher.BeginInvoke(new Action(()=>pump.Continue=false)));Dispatcher.PushFrame(pump);
        Check(job.GetAwaiter().GetResult().Jpeg.Length>100,"Native PrintWindow capture of test document");
        Requests(w);PlanChecks();dummy.Close();Check(!Desktop.Exists(w),"Closed window rejected");
        panel.Hide();placing=false;
        var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        Move(area.Left+1,area.Top+1,area);Check(panel.Left>orb.Left && panel.Top>=area.Top/dpi,"Left edge placement");
        Move(area.Right,area.Bottom,area);Check(panel.Left<orb.Left && panel.Top+panel.ActualHeight<=area.Bottom/dpi+1,"Right edge placement");
        panel.Close();orb.Close();
        File.WriteAllText("tests.txt",report.ToString());
    }
 }
}

