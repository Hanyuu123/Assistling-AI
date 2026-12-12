using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Shape=System.Windows.Shapes;

namespace Assistant {
 internal partial class Companion {
    WindowRef watched,selected;
    Frame attached,preview,last;
    DateTime expires,nextCheck;
    string lastSuggestion="";
    bool automaticRequest;
    System.Net.Http.HttpClient testTransport;
    void Pick(){
        if(!prefs.Ready){Settings();Text("ConfigNote").Text="Set up AI first, then choose a window.";return;}
        Return();Page(2);Text("Heading").Text="Share a window";
        Text("PickNote").Text="Choose a window to preview on this PC. Nothing is sent until you send a prompt or start watching.";
        See("ListScroll",true);See("Preview",false);See("Notice",false);See("Refresh",true);See("Watch",false);See("Attach",false);
        var list=Get<StackPanel>("Choices");
        foreach(var window in Desktop.Choices()){
            WindowRef w=window;
            var item=new Button{Content=new TextBlock{Text=w.ToString(),TextTrimming=TextTrimming.CharacterEllipsis},ToolTip=w.ToString(),HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(11,10,11,10),Background=(System.Windows.Media.Brush)panel.Resources["FieldBg"],Foreground=(System.Windows.Media.Brush)panel.Resources["Ink"],Margin=new Thickness(0,0,0,5)};
            item.Click+=delegate{Preview(w);};list.Children.Add(item);
        }
        if(list.Children.Count==0)Text("PickNote").Text="No available windows. Restore a window from the taskbar, then refresh. Some private windows are excluded.";
        Open(true);
    }
    async void Preview(WindowRef w){
        int id=++previewID;previewBusy=true;
        See("ListScroll",false);See("Refresh",false);Text("PickNote").Text="Preparing a local preview…";
        try{
            Frame frame=await Desktop.Capture(w);
            if(id!=previewID)return;
            selected=w;preview=frame;previewBusy=false;
            var image=new BitmapImage();
            using(var stream=new MemoryStream(frame.Jpeg)){
                image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();
            }
            Get<Image>("Preview").Source=image;
            See("Preview",true);See("Notice",true);See("Attach",true);See("Watch",prefs.Rate>0);
            Text("PickNote").Text=prefs.Rate>0?"Attach this image to one prompt or watch "+w.Name+".":"Watch is off. Attach this preview to your next question.";
            Text("Notice").Text=(prefs.Rate>0?"Watch sends this preview to "+prefs.Provider+", then checks for changes every "+IntervalText(prefs.Rate)+" while active. Prompts capture a fresh image. New tabs may appear. ":"One image will go to "+prefs.Provider+". ")+(prefs.Plan?"Uses your ChatGPT plan.":prefs.Local?"":"API charges apply.");
        } catch(Exception e){
            if(id==previewID){Text("PickNote").Text=e is Friendly?e.Message:"This window is unavailable.";See("Refresh",true);previewBusy=false;}
        }
    }
    void AttachOnce(){
        attached=preview;Return();
        Say("Image attached","I'll send this preview to "+prefs.Provider+" with your next question. For a tip, open Ask and press Enter with an empty prompt.");
    }
    void StartWatching(){
        if(prefs.Rate<=0 || !prefs.Ready)return;
        if(!Desktop.Valid(selected)){Pick();return;}
        var first=preview;watched=selected;expires=DateTime.UtcNow.AddMinutes(10);nextCheck=DateTime.UtcNow.AddSeconds(prefs.Rate);
        last=first;lastSuggestion="";Return();
        Say("Watching window","Looking for something useful…");ShareState();
        Begin(true,first,"");
    }
    void ShareState(){
        bool live=watched!=null,shared=live||attached!=null;
        See("Sharing",shared);
        if(live){
            int left=Math.Max(0,(int)Math.Ceiling((expires-DateTime.UtcNow).TotalSeconds));
            Text("ShareLabel").Text="●  "+watched.Name+"   ·   "+(left/60)+":"+(left%60).ToString("00")+"   ·   "+prefs.Provider;
        }else Text("ShareLabel").Text="One image   ·   "+prefs.Provider;
        Btn("StopShare").Content=live?"Stop":"Remove";
        Btn("Screen").ToolTip=live?"Stop watching":shared?"Remove image":"Share a window";
        Get<Shape.Path>("ScreenIcon").Stroke=(System.Windows.Media.Brush)panel.Resources[shared?"Active":"Monitor"];
        var lamp=(Shape.Ellipse)orb.FindName("Lamp");
        lamp.Visibility=live||busy!=null?Visibility.Visible:Visibility.Collapsed;
        lamp.Fill=Paint(live?"#00B790":"#FFB443");
        orb.ToolTip=live?"Watching "+watched.Name+"   ·   "+prefs.Provider+"   ·   Click to stop sharing or chat":"Assistling   ·   Click to chat, drag to move, right-click for settings";
    }
    void StopWatching(bool notify){
        bool live=watched!=null;
        if(busy!=null)Cancel();
        watched=null;attached=null;last=null;lastSuggestion="";ShareState();
        if(notify)Say("Assistling",live?"Window sharing stopped. You can keep chatting without sharing images.":"Image removed. Your next message will be text only.","",true);
    }
    void WatchTick(DateTime now){
        if(prefs.Rate<=0 || !prefs.Ready || now>=expires || !Desktop.Exists(watched)){
            StopWatching(false);Say("Assistling","Window sharing ended. Select a window to start a new session.","",true);return;
        }
        ShareState();
        if(now<nextCheck || busy!=null || page!=0 || dragging || input.Text.Length!=0 || panel.IsActive || Desktop.Idle())return;
        if(Desktop.GetForegroundWindow()!=watched.Hwnd || !Desktop.Valid(watched))return;
        nextCheck=now.AddSeconds(prefs.Rate);
        Begin(true,null,"");
    }
    void BusyUI(){
        UpdateAsk();
        bool b=busy!=null;See("CancelMark",b);See("Arrow",!b);Btn("Send").ToolTip=b?"Cancel reply":"Send (Enter)";
        Btn("Prefs").IsEnabled=!b;Btn("Screen").IsEnabled=!b;Get<WrapPanel>("Quick").IsEnabled=!b;
        ShareState();
    }
    void Cancel(){
        if(busy==null)return;
        ++serial;busy.Cancel();busy=null;BusyUI();
        if(automaticRequest && watched!=null){StopWatching(false);Say("Assistling","Watching stopped.");}
        else Say("Assistling","Reply cancelled. Your next question is ready to type.");
    }
    void Submit(){
        if(busy!=null || page!=0)return;
        Keep();
        string q=input.Text.Trim();
        Tuck();FocusChat();
        string cmd=q.ToLowerInvariant();
        if(cmd=="/tip" || cmd=="/fact" || cmd=="/help" || cmd=="/clear"){
            input.Clear();
            if(cmd=="/clear"){StopWatching(false);history.Clear();Welcome();}
            else if(cmd=="/help")Say("Assistling","Use /tip or /fact for an instant suggestion. Select the monitor to share one window. Shift + Enter adds a line. /clear ends sharing and clears chat.","",true);
            else Hint(cmd=="/fact",false);
            return;
        }
        if(q=="" && watched==null && attached==null){Hint(false,false);return;}
        if(!prefs.Ready){
            if(cmd=="tip"||cmd=="fun fact"||cmd=="fact"){input.Clear();Hint(cmd!="tip",false);return;}
            Settings();Text("ConfigNote").Text="Your draft is waiting. Check the selected provider, then save.";return;
        }
        if(q.Length==0)q="Give me one practical tip about what you see.";
        input.Clear();Frame frame=attached;attached=null;
        Begin(false,frame,q);
    }
    async void Begin(bool automatic,Frame frame,string question){
        if(busy!=null)return;
        if(testing && testTransport==null)throw new InvalidOperationException("Self-tests may not access the network.");
        int id=++serial;
        var source=new CancellationTokenSource();
        source.CancelAfter(TimeSpan.FromSeconds(prefs.Local?85:40));
        var ct=source.Token;
        bool starting=automatic && frame!=null;
        bool local=prefs.Local;
        bool account=prefs.Plan;string model=null;string secret=local||account?null:prefs.Key;
        busy=source;automaticRequest=automatic;BusyUI();
        if(!automatic)Say("Assistling","Thinking…",question);
        try{
            if(frame==null && watched!=null){
                frame=await Desktop.Capture(watched);
                if(id!=serial)return;
                if(!Desktop.Valid(watched) || DateTime.UtcNow>=expires)throw new Friendly("Sharing ended. Choose a window again.");
                if(automatic){
                    if(Desktop.GetForegroundWindow()!=watched.Hwnd || !frame.Changed(last))return;
                    last=frame;
                }
            }
            if(account){
                await plan.Prepare(prefs.Account,ct);
                if(id!=serial)return;
                ct.ThrowIfCancellationRequested();
                secret=prefs.Account.Access;model=prefs.Account.Model;
                if(String.IsNullOrEmpty(model) || local)throw new Friendly("Review the selected ChatGPT account.");
                if(automatic && !starting && Desktop.GetForegroundWindow()!=watched.Hwnd)return;
            }
            string prompt=automatic?Brain.Suggest:question;
            if(automatic && lastSuggestion.Length>0)prompt+=" Avoid repeating this previous suggestion: "+lastSuggestion;
            var past=automatic?new List<Turn>():new List<Turn>(history);
            Action<string> show=delegate(string piece){
                if(automatic || ct.IsCancellationRequested)return;
                panel.Dispatcher.BeginInvoke(new Action(delegate{
                    if(id==serial && busy==source){answer.Text=piece;answer.ScrollToEnd();}
                }));
            };
            string response=await Task.Run(()=>Brain.Ask(local,secret,past,prompt,frame,automatic,show,ct,testTransport,model),ct);
            if(id!=serial)return;
            if(automatic){
                if(response.TrimEnd('.').ToUpperInvariant()=="SKIP" || response==lastSuggestion){
                    if(starting)Say("Watch is on","I’ll look again when the active window changes.");
                    return;
                }
                if(!starting && (input.Text.Length!=0 || panel.IsActive || Desktop.GetForegroundWindow()!=watched.Hwnd))return;
                lastSuggestion=response;
                Say("Live tip",response);
                if(!panel.IsVisible || transient)Flash();
                else if(starting)dismiss=DateTime.UtcNow.AddSeconds(16);
                history.Add(new Turn("What is a useful tip for this window?",response));
            }else{
                Say("Assistling",response,question);
                history.Add(new Turn(question,response));
                if(!panel.IsVisible)Flash();
            }
            while(history.Count>4)history.RemoveAt(0);
        }catch(Exception e){
            if(id!=serial)return;
            if(account && e is PlanLimit && prefs.Account!=null){
                prefs.Account.Paused=true;
                try{plan.Store.Save();}catch{}
            }
            Status();
            string msg=e is Friendly?e.Message:ct.IsCancellationRequested?"The request timed out. Try again.":local?"Couldn’t reach Ollama. Start Ollama and run ollama pull gemma3:4b.":"Couldn’t reach OpenAI. Check the internet connection or your API settings.";
            busy=null;StopWatching(false);
            if(!automatic && input.Text.Length==0)input.Text=question;
            Say(e is PlanLimit?"Usage paused":"Connection issue",msg+" No window is being shared.","",true);
            if(!panel.IsVisible)Flash();
        }finally{
            if(id==serial){busy=null;BusyUI();}
            source.Dispose();
        }
    }
 }
}

