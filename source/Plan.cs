using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Assistant {
 internal sealed class PlanAccount {
    public string Client,Subject,Email,Access,Refresh,Identity,Scope;
    internal string Model;
    public int ConfirmedPercent;
    public long Expires;
    public bool Welcomed,Paused;
    internal bool Granted {get{return !String.IsNullOrEmpty(Access) && (Scope??"").Split(' ').Contains("chatgpt.tokens.use.direct");}}
    internal bool Ready {get{return Granted && (Expires>PlanService.Now+60 || !String.IsNullOrEmpty(Refresh)) && !Paused && ConfirmedPercent>0 && ConfirmedPercent<=100;}}
    internal void Clear(){Scope=Access=Refresh=Identity=Model=null;Expires=0;}
    public override string ToString(){return (String.IsNullOrEmpty(Email)?"Account":Email)+"  ·  "+Client.Substring(Math.Max(0,Client.Length-6));}
 }
 internal sealed class PlanStore {
    public List<PlanAccount> Accounts=new List<PlanAccount>();
    public string Host;
    internal bool testing,unreadable;
    static readonly string FileName=Path.Combine(Options.Folder,"connections.bin");
    internal PlanAccount Find(string client){return Accounts.FirstOrDefault(a=>a.Client==client);}
    internal static byte[] Pack(PlanStore s){
        return ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(s)),null,DataProtectionScope.CurrentUser);
    }
    internal static PlanStore Unpack(byte[] b){
        return new JavaScriptSerializer().Deserialize<PlanStore>(Encoding.UTF8.GetString(ProtectedData.Unprotect(b,null,DataProtectionScope.CurrentUser)));
    }
    internal static PlanStore Load(){
        if(!File.Exists(FileName))return new PlanStore();
        try{return Unpack(File.ReadAllBytes(FileName));}catch{return new PlanStore{unreadable=true};}
    }
    internal void Save(){
        if(testing)return;
        if(unreadable)throw new Friendly("The connection file could not be read. Check your Windows profile.");
        Directory.CreateDirectory(Options.Folder);
        string tmp=FileName+"."+Guid.NewGuid().ToString("N");
        try{
            File.WriteAllBytes(tmp,Pack(this));
            if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
        } finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
 }
 internal class PlanLimit:Friendly {internal PlanLimit():base("Review your weekly app limit and plan under Manage usage. Requests have paused. No API fallback was used."){}}
 internal sealed class PlanService {
    const string Auth="https://auth.openai.com",Resource="https://api.openai.com/v1",Dynamic="dynamic_agent_client";
    internal const string Usage="https://chatgpt.com/settings/usage";
    internal readonly PlanStore Store;
    readonly HttpClient http;
    readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
    internal Action<string> Launch=url=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    internal PlanService(PlanStore store,HttpClient service=null){
        Store=store;
        http=service??new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=2000000};
    }
    internal static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
    internal static string B64(byte[] b){return Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');}
    static byte[] Decode(string s){s=s.Replace('-','+').Replace('_','/');return Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'='));}
    static string RandomString(){var b=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);return B64(b);}
    static Map Parse(string s){return new JavaScriptSerializer().Deserialize<Map>(s);}
    static string Field(Map m,string k){return m!=null&&m.ContainsKey(k)?m[k] as string:null;}
    static void Require(bool ok){if(!ok)throw new Friendly("Couldn’t verify the sign-in response. Please try again.");}
    static string Required(Map m,string k){string v=Field(m,k);Require(!String.IsNullOrWhiteSpace(v));return v;}
    static long Number(Map m,string k){Require(m.ContainsKey(k)&&(m[k] is int||m[k] is long));return Convert.ToInt64(m[k]);}
    internal static Map Validate(string token,string client,string nonce,Map keys){
        Require(token!=null && token.Length<65536);
        string[] p=token.Split('.');Require(p.Length==3);
        var head=Parse(Encoding.UTF8.GetString(Decode(p[0])));
        Require(Required(head,"alg")=="RS256" && !head.ContainsKey("crit"));
        string kid=Required(head,"kid");
        var matches=((System.Collections.IEnumerable)keys["keys"]).Cast<Map>().Where(k=>Field(k,"kid")==kid).ToList();
        Require(matches.Count==1);
        var key=matches[0];
        Require(Required(key,"kty")=="RSA" && (!key.ContainsKey("alg")||Field(key,"alg")=="RS256") && (!key.ContainsKey("use")||Field(key,"use")=="sig"));
        if(key.ContainsKey("key_ops"))Require(((System.Collections.IEnumerable)key["key_ops"]).Cast<object>().Contains("verify"));
        byte[] modulus=Decode(Required(key,"n"));Require(modulus.Length>=256);
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
            rsa.PersistKeyInCsp=false;
            rsa.ImportParameters(new RSAParameters{Modulus=modulus,Exponent=Decode(Required(key,"e"))});
            Require(rsa.VerifyData(Encoding.ASCII.GetBytes(p[0]+"."+p[1]),"SHA256",Decode(p[2])));
        }
        var c=Parse(Encoding.UTF8.GetString(Decode(p[1])));
        Require(Required(c,"iss")==Auth && (nonce==null || Required(c,"nonce")==nonce));
        if(c["aud"] is string)Require(Field(c,"aud")==client);
        else{
            var aud=((System.Collections.IEnumerable)c["aud"]).Cast<object>().ToList();
            Require(aud.Contains(client) && (aud.Count==1 || Field(c,"azp")==client));
        }
        if(c.ContainsKey("azp"))Require(Field(c,"azp")==client);
        Require(Number(c,"exp")>Now && Number(c,"iat")<=Now+10 && (!c.ContainsKey("nbf")||Number(c,"nbf")<=Now+10));
        Required(c,"sub");return c;
    }
    static async Task<string> ReadRequest(NetworkStream stream,CancellationToken ct){
        byte[] buffer=new byte[16384];int size=0;
        while(size<buffer.Length){
            int n=await stream.ReadAsync(buffer,size,buffer.Length-size,ct);
            if(n==0)break;
            size+=n;string data=Encoding.ASCII.GetString(buffer,0,size);
            if(data.Contains("\r\n\r\n"))return data;
        }
        return "";
    }
    static async Task<Dictionary<string,string>> Callback(TcpListener server,Uri uri,string state,string existing,CancellationToken ct){
        using(ct.Register(()=>server.Stop())){
            while(true){
                ct.ThrowIfCancellationRequested();
                using(var conn=await server.AcceptTcpClientAsync())
                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct))
                using(timeout.Token.Register(()=>conn.Close())){
                    timeout.CancelAfter(5000);
                    try{
                        var stream=conn.GetStream();
                        string raw=await ReadRequest(stream,timeout.Token);
                        var lines=raw.Split(new[]{"\r\n"},StringSplitOptions.None);
                        var first=lines[0].Split(' ');
                        if(first.Length!=3 || first[0]!="GET" || !first[1].StartsWith("/auth/callback?",StringComparison.Ordinal) ||
                          !lines.Any(l=>String.Equals(l,"Host: "+uri.Authority,StringComparison.OrdinalIgnoreCase)))continue;
                        var q=HttpUtility.ParseQueryString(first[1].Substring(first[1].IndexOf('?')+1));
                        if(q["state"]!=state)continue;
                        string issued=q["client_id"]??existing;
                        bool ok=q["error"]==null && !String.IsNullOrEmpty(q["code"]) && !String.IsNullOrWhiteSpace(issued) && issued!=Dynamic && (existing==null || existing==issued);
                        string body=ok?"Return to Assistling to finish connecting. You can close this tab.":"The connection was not approved. Return to Assistling.";
                        byte[] data=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: "+body.Length+"\r\n\r\n"+body);
                        try{await stream.WriteAsync(data,0,data.Length,ct);}catch(IOException){}
                        if(q["error"]!=null)throw new Friendly("Sign-in cancelled or permission declined.");
                        Require(ok);
                        return new Dictionary<string,string>{{"code",q["code"]},{"client_id",issued}};
                    }catch(IOException){ct.ThrowIfCancellationRequested();}
                    catch(ObjectDisposedException){ct.ThrowIfCancellationRequested();}
                }
            }
        }
    }
    async Task<Map> Exchange(Dictionary<string,string> fields,PlanAccount old,CancellationToken ct){
        fields["resource"]=Resource;
        using(var form=new FormUrlEncodedContent(fields))
        using(var res=await http.PostAsync(Auth+"/api/accounts/oauth/token",form,ct)){
            string data=await res.Content.ReadAsStringAsync();
            if(!res.IsSuccessStatusCode){
                string code="";
                try{var m=Parse(data);code=Field(m,"error")??Field(m["error"] as Map,"code");}catch{}
                if(old!=null && new[]{"invalid_grant","invalid_refresh_token","token_expired","refresh_token_expired","refresh_token_invalidated","refresh_token_reused"}.Contains(code)){
                    old.Clear();Store.Save();
                    throw new Friendly("The ChatGPT connection expired. Sign in again in Settings.");
                }
                throw new Friendly("ChatGPT couldn’t connect (HTTP "+(int)res.StatusCode+"). Try again later.");
            }
            return Parse(data);
        }
    }
    async Task<Map> Claims(string token,string client,string nonce,CancellationToken ct){
        using(var res=await http.GetAsync(Auth+"/.well-known/jwks.json",ct)){
            res.EnsureSuccessStatusCode();
            return Validate(token,client,nonce,Parse(await res.Content.ReadAsStringAsync()));
        }
    }
    static void Tokens(PlanAccount a,Map grant,bool renewal){
        string access=Required(grant,"access_token");
        long life=Number(grant,"expires_in");Require(life>0 && life<31536000);
        Require(String.Equals(Field(grant,"token_type"),"Bearer",StringComparison.OrdinalIgnoreCase));
        string scope=Field(grant,"scope")??(renewal?a.Scope:"");
        string refresh=Field(grant,"refresh_token");
        if(renewal)Require(!String.IsNullOrEmpty(refresh));
        a.Access=access;a.Refresh=refresh;a.Scope=scope;a.Expires=Now+life;
        a.Identity=Field(grant,"id_token")??a.Identity;
    }
    internal async Task<PlanAccount> Connect(PlanAccount old,CancellationToken ct){
        await gate.WaitAsync(ct);
        try{
            if(String.IsNullOrEmpty(Store.Host)){Store.Host="urn:uuid:"+Guid.NewGuid().ToString();Store.Save();}
            var server=new TcpListener(IPAddress.Loopback,0);
            server.ExclusiveAddressUse=true;server.Start(4);
            string state=RandomString(),nonce=RandomString(),verifier=RandomString();
            string redirect="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port+"/auth/callback";
            Dictionary<string,string> fields;
            try{
                var p=HttpUtility.ParseQueryString("");
                p["client_id"]=old==null?Dynamic:old.Client;
                if(old==null)p["agent_name_hint"]="Assistling";
                else if(!old.Granted && old.Identity!=null)p["prompt"]="consent";
                p["ext_agent_host_id"]=Store.Host;p["response_type"]="code";p["redirect_uri"]=redirect;
                p["scope"]="openid profile email offline_access resource.invoke chatgpt.tokens.use.direct";
                p["resource"]=Resource;p["state"]=state;p["nonce"]=nonce;p["code_challenge_method"]="S256";
                using(var sha=SHA256.Create())p["code_challenge"]=B64(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
                Launch(Auth+"/api/accounts/authorize?"+p);
                fields=await Callback(server,new Uri(redirect),state,old==null?null:old.Client,ct);
            }finally{server.Stop();}
            fields["grant_type"]="authorization_code";fields["redirect_uri"]=redirect;fields["code_verifier"]=verifier;
            string client=fields["client_id"];
            var grant=await Exchange(fields,null,ct);
            var c=await Claims(Required(grant,"id_token"),client,nonce,ct);
            ct.ThrowIfCancellationRequested();
            string sub=Required(c,"sub");
            PlanAccount saved=Store.Find(client);
            Require((old==null||old.Subject==sub) && (saved==null||saved.Subject==sub));
            var next=new PlanAccount{Client=client,Subject=sub,Email=Field(c,"email"),Welcomed=saved!=null&&saved.Welcomed};
            Tokens(next,grant,false);
            if(saved!=null)Store.Accounts[Store.Accounts.IndexOf(saved)]=next;else Store.Accounts.Add(next);
            Store.Save();return next;
        }finally{gate.Release();}
    }
    internal async Task<bool> Disconnect(PlanAccount a){
        await gate.WaitAsync();
        try{
            bool confirmed=String.IsNullOrEmpty(a.Refresh);
            for(int i=0;i<2 && !confirmed;i++){
                try{
                    if(i==1)await Task.Delay(750);
                    using(var form=new FormUrlEncodedContent(new Dictionary<string,string>{{"token",a.Refresh},{"token_type_hint","refresh_token"},{"client_id",a.Client}}))
                    using(var res=await http.PostAsync(Auth+"/api/accounts/oauth/revoke",form)){
                        confirmed=res.StatusCode==HttpStatusCode.OK;
                        if((int)res.StatusCode<500)break;
                    }
                }catch(HttpRequestException){}catch(TaskCanceledException){}
            }
            a.Clear();Store.Save();return confirmed;
        }finally{gate.Release();}
    }
    internal static string ChooseModel(Map catalog){
        var available=((System.Collections.IEnumerable)catalog["models"]).Cast<Map>()
            .Where(m=>Field(m,"visibility")=="list" && !String.IsNullOrEmpty(Field(m,"slug")) &&
              (!m.ContainsKey("input_modalities") || ((System.Collections.IEnumerable)m["input_modalities"]).Cast<object>().Contains("image"))).Select(m=>Field(m,"slug")).ToList();
        return available.FirstOrDefault(m=>m=="gpt-5.4-mini")??available.FirstOrDefault(m=>m.Contains("mini"))??available.FirstOrDefault();
    }
    internal async Task Prepare(PlanAccount a,CancellationToken ct){
        await gate.WaitAsync(ct);
        try{
            if(a==null || !a.Ready)throw new Friendly("Check ChatGPT sign-in and your weekly limit in Settings.");
            if(a.Expires<=Now+60){
                if(String.IsNullOrEmpty(a.Refresh))throw new Friendly("Sign in to ChatGPT again in Settings.");
                var grant=await Exchange(new Dictionary<string,string>{{"grant_type","refresh_token"},{"refresh_token",a.Refresh},{"client_id",a.Client}},a,ct);
                if(Field(grant,"id_token")!=null){
                    var claims=await Claims(Field(grant,"id_token"),a.Client,null,ct);Require(Required(claims,"sub")==a.Subject);
                }
                Tokens(a,grant,true);a.Model=null;Store.Save();
                if(!a.Granted)throw new Friendly("Plan permission is off. Reconnect in Settings.");
            }
            if(String.IsNullOrEmpty(a.Model)){
                using(var req=new HttpRequestMessage(HttpMethod.Get,Resource+"/models")){
                    req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",a.Access);
                    using(var response=await http.SendAsync(req,ct)){
                        if((int)response.StatusCode==429)throw new PlanLimit();
                        if(!response.IsSuccessStatusCode)throw new Friendly("ChatGPT couldn’t list models. Check plan access in Settings.");
                        a.Model=ChooseModel(Parse(await response.Content.ReadAsStringAsync()));
                        if(String.IsNullOrEmpty(a.Model))throw new Friendly("No compatible model is available for this account.");
                    }
                }
            }
        }finally{gate.Release();}
    }
 }
}
