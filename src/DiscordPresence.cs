using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SummoningKey
{
    // Discord's desktop RPC transport. No login, bot or network service is needed.
    internal sealed class DiscordPresence : IDisposable
    {
        readonly string appId,pipePrefix;
        readonly int pid;
        readonly JavaScriptSerializer json=new JavaScriptSerializer { MaxJsonLength=65536, RecursionLimit=20 };
        readonly CancellationTokenSource closing=new CancellationTokenSource();
        readonly Task worker;
        volatile string status="Connecting to Discord...";
        volatile Activity activity;
        internal string Status { get {return status;} }
        internal bool Connected { get {return status==Online;} }
        const string Online="Connected to Discord";
        internal const string ApplicationId="1584188262640124027";
        const string Project="https://github.com/Trisadox/Summoning-Key";
        const string Images="https://raw.githubusercontent.com/Trisadox/Summoning-Key/main/src/";
        internal const string Logo=Images+"SummoningKey.png";

        internal static bool ValidId(string id)
        {
            ulong value;
            return id!=null && Regex.IsMatch(id,@"\A[1-9][0-9]{16,19}\z") && UInt64.TryParse(id,out value);
        }

        internal sealed class Activity
        {
            public int type {get{return 0;}}
            public string details,state;
            internal string Image,Hover;
            public object assets
            {
                get
                {
                    if(Image==Logo) return new {large_image=Logo,large_text="Summoning Key"};
                    return new {large_image=Image,large_text=Hover,small_image=Logo,small_text="Summoning Key"};
                }
            }
            public object timestamps;
            public object[] buttons;
        }

        internal static Activity Describe(Entry map,PlayMode? mode,bool waiting,long started,string cover=null)
        {
            string title=map==null?null:map.Title;
            string category=map==null?"":map.SourceLabel;
            string state;
            if(map==null) state="Browsing maps";
            else if(!mode.HasValue) state=map.Stock?"Original map selected":category+" \u00b7 Map selected";
            else if(waiting) state="Launching via Steam";
            else if(mode==PlayMode.Menu) state="In the game menu";
            else if(mode==PlayMode.HostLan) state="LAN co-op \u00b7 Hosting";
            else if(mode==PlayMode.JoinLan) state="LAN co-op \u00b7 Joining";
            else state="Playing solo \u00b7 "+(map.Stock?"Original map":category);

            string details=ShortText(String.IsNullOrWhiteSpace(title)?"World at War Zombies":title);
            var buttons=new List<object>();
            string hover=details;
            if(map!=null && map.SourceUrl!=null && map.SourceUrl.Length<=512 &&
                (map.ReleaseInfo!=null?MapIndex.Valid(map.ReleaseInfo):UgxCatalog.TopicUrl.IsMatch(map.SourceUrl)))
            {
                string site=category==Listing.Ugx?"UGX":category==Listing.Repo?"COD Repo":category;
                buttons.Add(new {label="View map on "+site,url=map.SourceUrl});
                string author=category==Listing.Zm?map.ReleaseInfo.Info:map.Topic==null?null:map.Topic.Author;
                if(!String.IsNullOrWhiteSpace(author)) hover=ShortText(details+" by "+author);
            }
            buttons.Add(new {label="Get Summoning Key",url=Project});
            // Never send a gallery key: it can contain an absolute path to an IWD.
            string image=MapIndex.PublicPhoto(cover) || UgxCatalog.PublicCover(cover)?cover:Logo;
            if(map!=null && image==Logo)
            {
                switch(map.Cover)
                {
                    case "prototype":case "asylum":case "factory":case "sumpf":case "backrooms":
                        image=Images+map.Cover+".jpg";break;
                }
            }
            return new Activity {details=details,state=state,Image=image,Hover=hover,buttons=buttons.ToArray(),timestamps=new {start=started}};
        }

        static string ShortText(string value)
        {
            string details=Regex.Replace(value,@"[\p{Cc}\s]+"," ").Trim();
            if(details.Length<2) details="Map: "+details;
            // Bound the UTF-8 field without splitting a multibyte character.
            if(Encoding.UTF8.GetByteCount(details)>128)
            {
                var buffer=new byte[125];
                int chars,bytes;
                bool complete;
                Encoding.UTF8.GetEncoder().Convert(details.ToCharArray(),0,details.Length,buffer,0,buffer.Length,true,
                    out chars,out bytes,out complete);
                details=details.Substring(0,chars)+"\u2026";
            }
            return details;
        }

        internal DiscordPresence(string id,Activity initial,string prefix="discord-ipc-")
        {
            if(!ValidId(id)) throw new ArgumentException("Enter the numeric Discord Application ID.");
            appId=id;pipePrefix=prefix;activity=initial;
            using(var process=Process.GetCurrentProcess()) pid=process.Id;
            worker=Task.Run((Func<Task>)Run);
        }

        internal void Update(Activity value){activity=value;}

        async Task Run()
        {
            var stop=closing.Token;
            while(!stop.IsCancellationRequested)
            {
                try
                {
                    using(var pipe=Connect(stop))
                    {
                        if(pipe==null) status="Waiting for the Discord desktop app";
                        else await Serve(pipe,stop);
                    }
                }
                catch(Exception ex)
                {
                    if(stop.IsCancellationRequested) break;
                    if(ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
                        status="Discord rejected the connection. Check the Application ID.";
                    else if(ex is IOException || ex is TimeoutException || ex is UnauthorizedAccessException)
                        status="Discord disconnected. Retrying...";
                    else {status="Discord connection failed: "+ex.Message;return;}
                }
                try {await Task.Delay(5000,stop);}
                catch(OperationCanceledException){return;}
            }
        }

        NamedPipeClientStream Connect(CancellationToken stop)
        {
            for(int i=0;i<10 && !stop.IsCancellationRequested;i++)
            {
                var pipe=new NamedPipeClientStream(".",pipePrefix+i,PipeDirection.InOut,
                    PipeOptions.Asynchronous,TokenImpersonationLevel.Anonymous);
                try {pipe.Connect(75);return pipe;}
                catch(TimeoutException){pipe.Dispose();}
                catch {pipe.Dispose();throw;}
            }
            return null;
        }

        async Task Serve(NamedPipeClientStream pipe,CancellationToken stop)
        {
            await Write(pipe,0,Encoding.UTF8.GetBytes(json.Serialize(new {v=1,client_id=appId})));
            bool ready=false;
            var clock=Stopwatch.StartNew();
            long sentAt=-5000,deadline=10000;
            Activity seen=null;
            string sent=null;
            string nonce=null;
            var pending=Read(pipe);
            while(!stop.IsCancellationRequested)
            {
                if(pending.IsCompleted)
                {
                    var frame=await pending;
                    if(frame.Item1==2) throw new InvalidDataException("Discord closed the connection.");
                    if(frame.Item1==3) await Write(pipe,4,frame.Item2);
                    if(frame.Item1==1)
                    {
                        var reply=json.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(frame.Item2));
                        if(reply==null) throw new InvalidDataException("Invalid Discord reply.");
                        object evt,cmd,replyNonce;
                        reply.TryGetValue("evt",out evt);reply.TryGetValue("cmd",out cmd);
                        reply.TryGetValue("nonce",out replyNonce);
                        if(evt as string=="ERROR") throw new InvalidDataException("Discord rejected activity.");
                        if(evt as string=="READY") ready=true;
                        if(nonce!=null && cmd as string=="SET_ACTIVITY" && replyNonce as string==nonce)
                        {
                            nonce=null;
                            status=Online;
                        }
                    }
                    pending=Read(pipe);
                }
                long now=clock.ElapsedMilliseconds;
                if((!ready || nonce!=null) && now>deadline) throw new TimeoutException();
                // Only send the latest selection, never the intermediate filter results.
                Activity latest=activity;
                if(ready && nonce==null && now-sentAt>=4000 && seen!=latest)
                {
                    seen=latest;
                    string payload=json.Serialize(latest);
                    if(sent!=payload)
                    {
                        nonce=Guid.NewGuid().ToString("N");
                        await SetActivity(pipe,nonce,latest);
                        sent=payload;sentAt=now;deadline=now+10000;
                    }
                }
                await Task.WhenAny(pending,Task.Delay(150,stop));
            }
            if(ready && pipe.IsConnected) await SetActivity(pipe,Guid.NewGuid().ToString("N"),null);
        }

        Task SetActivity(Stream pipe,string nonce,Activity value)
        {
            var args=new {pid=pid,activity=value};
            return Write(pipe,1,Encoding.UTF8.GetBytes(json.Serialize(new {cmd="SET_ACTIVITY",args=args,nonce=nonce})));
        }

        static async Task Write(Stream stream,int opcode,byte[] body)
        {
            byte[] packet=new byte[8+body.Length];
            BitConverter.GetBytes(opcode).CopyTo(packet,0);
            BitConverter.GetBytes(body.Length).CopyTo(packet,4);
            body.CopyTo(packet,8);
            await stream.WriteAsync(packet,0,packet.Length);
        }
        static async Task<Tuple<int,byte[]>> Read(Stream stream)
        {
            byte[] header=await ReadBytes(stream,8);
            int size=BitConverter.ToInt32(header,4);
            if(size<0 || size>65536) throw new InvalidDataException("Invalid Discord frame size.");
            return Tuple.Create(BitConverter.ToInt32(header,0),await ReadBytes(stream,size));
        }
        static async Task<byte[]> ReadBytes(Stream stream,int length)
        {
            byte[] data=new byte[length];
            int offset=0;
            while(offset<length)
            {
                int read=await stream.ReadAsync(data,offset,length-offset);
                if(read==0) throw new EndOfStreamException();
                offset+=read;
            }
            return data;
        }
        public void Dispose()
        {
            closing.Cancel();
            if(worker.Wait(350)) closing.Dispose();
            else worker.ContinueWith(t=>closing.Dispose(),TaskScheduler.Default);
        }
    }
}
