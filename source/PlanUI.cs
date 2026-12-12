
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace Assistant {
 internal partial class Companion {
    PlanService plan;
    bool editPlan,loadingAccount,loadingRate;
    int[] draftRates;
    static readonly int[] Intervals={0,30,60,120,300};
    static readonly int[] TipIntervals={0,60,120,240,600};
    int Tab {get{return editPlan?0:editLocal?2:1;}}
    CancellationTokenSource connecting;
    PlanAccount Selection {get{return Get<ComboBox>("Accounts").SelectedItem as PlanAccount;}}
    static string IntervalText(int s){return s==0?"Off":s<60?s+" seconds":s==60?"1 minute":s/60+" minutes";}
    void InitPlan(){
        plan=new PlanService(testing?new PlanStore{testing=true}:PlanStore.Load());
        prefs.Account=plan.Store.Find(prefs.Client);
        draftRates=new[]{prefs.PlanSeconds,prefs.ApiSeconds,prefs.LocalSeconds};
        foreach(int s in Intervals)Get<ComboBox>("WatchRate").Items.Add(IntervalText(s));
        foreach(int s in TipIntervals)Get<ComboBox>("TipRate").Items.Add(IntervalText(s));
        Get<ComboBox>("WatchRate").SelectionChanged+=delegate{
            int idx=Get<ComboBox>("WatchRate").SelectedIndex;
            if(!loadingRate && idx>=0)draftRates[Tab]=Intervals[idx];
        };
        Get<ComboBox>("Accounts").SelectionChanged+=delegate{if(!loadingAccount)ShowAccount();};
        Get<TextBox>("Cap").TextChanged+=delegate{Get<CheckBox>("Confirmed").IsChecked=false;};
        On("Plan",delegate{Provider(false,true);});
        On("UsageChat",delegate{Browse(PlanService.Usage);});
        On("Manage",delegate{Browse(PlanService.Usage);});
        On("Login",Login);On("Logout",Logout);
        Status();
    }
    void Status(){
        See("PlanLabel",prefs.Plan);
        Text("PlanStatus").Text=prefs.Plan && prefs.Ready?"Using ChatGPT plan":"ChatGPT plan paused";
    }
    void Accounts(PlanAccount current){
        loadingAccount=true;
        var combo=Get<ComboBox>("Accounts");
        combo.Items.Clear();
        foreach(var a in plan.Store.Accounts)combo.Items.Add(a);
        combo.Items.Add("+ Add another account");
        combo.SelectedIndex=current==null?combo.Items.Count-1:plan.Store.Accounts.IndexOf(current);
        loadingAccount=false;ShowAccount();
    }
    void ShowAccount(){
        var a=Selection;
        bool active=a!=null && a.Granted && (a.Expires>PlanService.Now+60 || !String.IsNullOrEmpty(a.Refresh));
        See("AccountsLine",plan.Store.Accounts.Count>0);
        See("Logout",a!=null && a.Access!=null);
        See("Login",!active);
        See("CapBox",active);
        Text("PlanInfo").Text=active?(a.Paused?"Usage paused. Review your limit, then confirm and save to resume.":"Uses your plan or authorised credits."):
            a!=null && a.Access!=null?"Plan permission is off. Continue to authorise it.":"Use your ChatGPT plan for prompts and window tips. Approve plan access in your browser.";
        Get<TextBox>("Cap").Text=(active && a.ConfirmedPercent!=0?a.ConfirmedPercent:10).ToString();
        Get<CheckBox>("Confirmed").IsChecked=active && a.ConfirmedPercent>0 && !a.Paused;
        Text("ConfigNote").Text="";
    }
    void BlockAuth(bool state){
        foreach(string id in new[]{"Tabs","Accounts","Save","Clear","Logout","Prefs"})Get<UIElement>(id).IsEnabled=!state;
        Btn("Login").Content=state?"Cancel sign-in":"Continue with ChatGPT";
    }
    async void Login(){
        if(connecting!=null){connecting.Cancel();return;}
        var source=connecting=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        BlockAuth(true);Text("ConfigNote").Text="Waiting for your browser…";
        try{
            var a=await plan.Connect(Selection,source.Token);
            if(a.Client==prefs.Client){prefs.Account=a;Status();}
            if(page!=1)return;
            Accounts(a);panel.Activate();
            if(a.Granted && !a.Welcomed){
                if(!testing)MessageBox.Show(panel,"Eligible requests will use your ChatGPT plan. Set Assistling’s weekly percentage under Manage usage before you save.","ChatGPT plan connected",MessageBoxButton.OK,MessageBoxImage.Information);
                a.Welcomed=true;plan.Store.Save();
            }
        }catch(Exception e){
            if(page==1)Text("ConfigNote").Text=source.IsCancellationRequested?"Sign-in cancelled or timed out.":e is Friendly?e.Message:"Couldn’t complete sign-in. Check the browser and connection, then retry.";
        }finally{connecting=null;source.Dispose();BlockAuth(false);}
    }
    async void Logout(){
        var a=Selection;if(a==null || connecting!=null)return;
        connecting=new CancellationTokenSource();BlockAuth(true);Text("ConfigNote").Text="Signing out…";
        try{
            bool ok=await plan.Disconnect(a);
            if(a.Client==prefs.Client){StopWatching(false);history.Clear();Welcome();Status();}
            if(page==1){Accounts(a);Text("ConfigNote").Text=ok?"Signed out.":"Signed out locally. Disconnect in ChatGPT settings to confirm remote sign-out.";}
        }catch{Text("ConfigNote").Text="Could not save sign-out. Disconnect in ChatGPT settings.";}
        finally{connecting.Dispose();connecting=null;BlockAuth(false);}
    }
    void LoadSetup(){
        draftRates=new[]{prefs.PlanSeconds,prefs.ApiSeconds,prefs.LocalSeconds};
        Get<ComboBox>("TipRate").SelectedIndex=Array.IndexOf(TipIntervals,prefs.Tips?prefs.TipSeconds:0);
        Accounts(prefs.Account??(plan.Store.Accounts.Count==0?null:plan.Store.Accounts[0]));
        Provider(prefs.Local,prefs.Plan||(!prefs.Local && prefs.Key.Length==0 && !prefs.Explicit));
    }
    void Provider(bool local,bool account=false){
        editPlan=account;editLocal=local;
        See("PlanBlock",account);See("CloudBlock",!account&&!local);See("LocalBlock",local);
        string[] names={"Plan","Cloud","Local"};
        foreach(string name in names){
            bool chosen=name==names[Tab];if(chosen){Btn(name).Foreground=Paint("White");Btn(name).Background=Paint("#6747DC");}else{Btn(name).SetResourceReference(Control.ForegroundProperty,"TabFg");Btn(name).SetResourceReference(Control.BackgroundProperty,"TabBg");}
        }
        Text("WatchCaption").Text=new[]{"ChatGPT","API key","Ollama"}[Tab]+" watch";
        loadingRate=true;Get<ComboBox>("WatchRate").SelectedIndex=Array.IndexOf(Intervals,draftRates[Tab]);loadingRate=false;
        Text("ConfigNote").Text="";
        Get<ScrollViewer>("ConfigBody").ScrollToTop();
    }
    bool SavePlan(){
        if(editPlan){
            var a=Selection;
            if(a==null || !a.Granted){Text("ConfigNote").Text="Continue with ChatGPT and allow plan usage first.";return false;}
            int cap;
            if(!int.TryParse(Get<TextBox>("Cap").Text,out cap) || cap<1 || cap>100 || Get<CheckBox>("Confirmed").IsChecked!=true){
                Text("ConfigNote").Text="Set a weekly limit of 1–100% in ChatGPT and confirm it here.";return false;
            }
            if(prefs.Client!=a.Client){StopWatching(false);history.Clear();}
            a.ConfirmedPercent=cap;a.Paused=false;
            try{plan.Store.Save();}catch{Text("ConfigNote").Text="Couldn’t save the account. Check folder permissions.";return false;}
            prefs.Account=a;prefs.Client=a.Client;
        }
        prefs.Explicit=true;prefs.Plan=editPlan;prefs.Local=editLocal;
        prefs.PlanSeconds=draftRates[0];prefs.ApiSeconds=draftRates[1];prefs.LocalSeconds=draftRates[2];
        int idx=Get<ComboBox>("TipRate").SelectedIndex;
        if(idx>=0){prefs.Tips=idx>0;prefs.TipSeconds=TipIntervals[idx];}
        nextTip=DateTime.UtcNow.AddSeconds(prefs.TipSeconds);
        Status();return true;
    }
 }
}
