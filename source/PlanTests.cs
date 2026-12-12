using System;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Windows;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Web;
namespace Assistant {
 internal partial class Companion {
    sealed class FakeIdentity:HttpMessageHandler {
        internal string nonce,challenge,redirect;
        internal bool refreshed,revoked;
        internal RSAParameters key;
        internal string signed;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        static string B(string text){return PlanService.B64(Encoding.UTF8.GetBytes(text));}
        internal void Authorise(string url){
            var q=HttpUtility.ParseQueryString(new Uri(url).Query);
            if(q["client_id"]!="dynamic_agent_client" || q["agent_name_hint"]!="Assistling" || q["code_challenge_method"]!="S256")throw new Exception("Registration");
            nonce=q["nonce"];challenge=q["code_challenge"];redirect=q["redirect_uri"];
            var uri=new Uri(redirect);
            if(uri.Host!="127.0.0.1" || uri.AbsolutePath!="/auth/callback")throw new Exception("Loopback");
            using(var rsa=new RSACryptoServiceProvider(2048,new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
                rsa.PersistKeyInCsp=false;key=rsa.ExportParameters(false);
                var data=B(json.Serialize(new{kid="test",alg="RS256"}))+"."+B(json.Serialize(new{iss="https://auth.openai.com",sub="sample",aud="oaiapp_demo",email="sample@example.invalid",iat=PlanService.Now,exp=PlanService.Now+500,nonce=nonce}));
                signed=data+"."+PlanService.B64(rsa.SignData(Encoding.ASCII.GetBytes(data),"SHA256"));
            }
            using(var socket=new System.Net.Sockets.TcpClient()){
                socket.Connect(IPAddress.Loopback,uri.Port);
                var data=Encoding.ASCII.GetBytes("GET /auth/callback?code=simulation&client_id=oaiapp_demo&state="+q["state"]+" HTTP/1.1\r\nHost: "+uri.Authority+"\r\nConnection: close\r\n\r\n");
                socket.GetStream().Write(data,0,data.Length);
            }
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            string path=req.RequestUri.AbsolutePath,output;
            if(path.EndsWith("jwks.json"))output=json.Serialize(new{keys=new[]{new{kid="test",kty="RSA",n=PlanService.B64(key.Modulus),e=PlanService.B64(key.Exponent)}}});
            else if(path.EndsWith("/models"))output=json.Serialize(new{models=new[]{new{visibility="list",slug="synthetic-mini",input_modalities=new[]{"text","image"}}}});
            else if(path.EndsWith("/revoke")){revoked=true;output="";}
            else if(path.EndsWith("/token")){
                var q=HttpUtility.ParseQueryString(await req.Content.ReadAsStringAsync());
                if(q["client_id"]!="oaiapp_demo" || q["resource"]!="https://api.openai.com/v1")throw new Exception("Client or resource");
                if(q["grant_type"]=="refresh_token"){
                    refreshed=q["refresh_token"]=="refresh1";
                    output=json.Serialize(new{token_type="Bearer",expires_in=3600,access_token="replacement",refresh_token="refresh2"});
                }else{
                    using(var sha=SHA256.Create())if(PlanService.B64(sha.ComputeHash(Encoding.ASCII.GetBytes(q["code_verifier"])))!=challenge || q["redirect_uri"]!=redirect)throw new Exception("PKCE");
                    output=json.Serialize(new{token_type="Bearer",expires_in=3600,scope="resource.invoke offline_access chatgpt.tokens.use.direct",access_token="synthetic-plan",refresh_token="refresh1",id_token=signed});
                }
            }else throw new Exception("Unexpected test request");
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(output)};
        }
    }
    void PlanChecks(){
        var fake=new FakeIdentity();
        using(var service=new HttpClient(fake))
        using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10))){
            plan=new PlanService(new PlanStore{testing=true},service);
            plan.Launch=fake.Authorise;
            var task=plan.Connect(null,timeout.Token);PumpUntil(()=>task.IsCompleted);
            var a=task.GetAwaiter().GetResult();
            Check(a.Granted && !a.Ready && a.Subject=="sample","Loopback, PKCE, signature and plan permission before cap confirmation");
            Check(PlanStore.Unpack(PlanStore.Pack(plan.Store)).Find(a.Client).Subject==a.Subject,"Windows account protection round trip");
            Page(1);Text("Heading").Text="Settings   ·   v1.2.1";LoadSetup();Provider(false,true);Accounts(a);
            Check(!SavePlan(),"Unconfirmed cap blocks activation");
            Get<TextBox>("Cap").Text="101";Get<CheckBox>("Confirmed").IsChecked=true;
            Check(!SavePlan(),"Invalid percentage rejected");
            Get<TextBox>("Cap").Text="10";Check(Get<CheckBox>("Confirmed").IsChecked==false,"Editing a cap resets confirmation");
            Get<CheckBox>("Confirmed").IsChecked=true;
            Provider(false);Get<ComboBox>("WatchRate").SelectedIndex=2;
            Provider(true);Get<ComboBox>("WatchRate").SelectedIndex=4;
            Provider(false,true);Get<ComboBox>("WatchRate").SelectedIndex=0;
            Get<ComboBox>("TipRate").SelectedIndex=2;
            Snapshot("plan-settings.png");
            var menu=Get<ComboBox>("WatchRate");
            menu.IsDropDownOpen=true;panel.UpdateLayout();
            Check(menu.IsDropDownOpen && menu.Items.Count==5,"Comment interval menu opens");
            menu.IsDropDownOpen=false;
            Check(SavePlan() && a.Ready && a.ConfirmedPercent==10,"Confirmed maximum and account binding");
            Check(prefs.ApiSeconds==60 && prefs.LocalSeconds==300 && prefs.TipSeconds==120 && prefs.Rate==0,"Independent intervals and manual mode");
            a.Expires=0;
            Task prepare=plan.Prepare(a,timeout.Token);PumpUntil(()=>prepare.IsCompleted);prepare.GetAwaiter().GetResult();
            Check(fake.refreshed && a.Refresh=="refresh2" && a.Model=="synthetic-mini","Refresh rotation and model lookup");
            Return();
            var handler=new Stub();
            using(testTransport=new HttpClient(handler)){
                prefs.Key="sk-never-used";input.Text="Question";Submit();PumpUntil(()=>busy==null);
                Check(handler.bearer=="replacement" && handler.body.Contains("synthetic-mini") && !handler.body.Contains("max_output_tokens"),"Plan request avoids API key and unsupported parameters");
                handler.status=(HttpStatusCode)429;input.Text="Keep";Submit();PumpUntil(()=>busy==null);
                Check(a.Paused && !prefs.Ready && handler.calls==2 && input.Text=="Keep","Usage limit pauses plan with no paid fallback");
            }
            string fail="data: {\"type\":\"response.failed\",\"response\":{\"error\":{\"code\":\"subscription_sharing_usage_limit_exceeded\"}}}\n";
            bool stopped=false;
            try{Brain.Read(new StringReader(fail),false,x=>{},CancellationToken.None).GetAwaiter().GetResult();}catch(PlanLimit){stopped=true;}
            Check(stopped,"Streamed plan limit recognised");
            var disconnect=plan.Disconnect(a);PumpUntil(()=>disconnect.IsCompleted);
            Check(disconnect.GetAwaiter().GetResult() && fake.revoked && a.Access==null && a.Refresh==null && plan.Store.Find(a.Client)==a,"Sign out and preserve registration");
        }
    }
 }
}
