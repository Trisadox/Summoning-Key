using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;

namespace SummoningKey
{
    internal static class SoloQuit
    {
        static readonly byte[] Menu=FieldOfView.Resource("solo_quit.ff");
        // Shipped before the account screen could start the map. An interrupted
        // session may have left one behind; it must not count as the mod's own file.
        const int EarlierLength=1824;
        const string EarlierHash="40F196EE4C0F06C6E487D7077AF8D82746ED4CC88623259995DD591B93F50DA6";

        internal static string Prepare(Library library,Entry map,PlayMode mode)
        {
            // Original maps have no mod folder of their own, so they use the camera helper's.
            string folder=map.Stock?Path.Combine(library.LocalMods,FieldOfView.Mod):map.Folder;
            string path=Path.Combine(folder,"mod_ex.ff");
            if(mode!=PlayMode.Solo)
            {
                Remove(path);
                return null;
            }
            if(!Directory.Exists(folder)) return null;
            if(IsEarlier(path)) File.Delete(path);
            if(File.Exists(path))
                return IsOurs(path)?path:null;
            string temp=Path.Combine(folder,Path.GetRandomFileName());
            try
            {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
                    file.Write(Menu,0,Menu.Length);
                File.Move(temp,path);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
            return path;
        }

        static bool IsOurs(string path)
        {
            return new FileInfo(path).Length==Menu.Length && File.ReadAllBytes(path).SequenceEqual(Menu);
        }

        static bool IsEarlier(string path)
        {
            if(!File.Exists(path) || new FileInfo(path).Length!=EarlierLength) return false;
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","")==EarlierHash;
        }

        internal static void Remove(string path)
        {
            if(path!=null && File.Exists(path) && (IsOurs(path) || IsEarlier(path))) File.Delete(path);
        }
    }

    // A fresh log must also identify the Steam launch we are tracking.
    internal sealed class MatchLog
    {
        enum Phase { Waiting, Loading, Playing, Disconnecting, Shutdown, Unloaded, MenuLoading, Recovering, Menu }
        readonly string path, mapLine, unloadLine, launchTag;
        readonly byte[] buffer=new byte[32768];
        readonly StringBuilder partial=new StringBuilder();
        string previousHeader;
        long position;
        Phase phase;
        bool fresh;
        public bool Identified {get;private set;}
        public bool InMatch { get {return phase==Phase.Playing;} }
        public bool StalledCandidate { get {return phase==Phase.Recovering;} }
        public long BytesRead {get{return position;}}

        internal MatchLog(string path,string mapId,string launchTag)
        {
            this.path=path;
            this.launchTag=launchTag;
            mapLine="LOADING... maps/"+mapId+".d3dbsp";
            unloadLine="Unloaded fastfile "+mapId;
            if (File.Exists(path))
                using (var input=Open()) previousHeader=Header(input);
        }

        FileStream Open()
        {
            return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        }

        static string Header(Stream input)
        {
            using (var reader=new StreamReader(input,Encoding.UTF8,true,512,true))
                for(int i=0;i<8;i++)
                {
                    string line=reader.ReadLine();
                    if(line==null) break;
                    if(line.StartsWith("logfile opened on ",StringComparison.Ordinal)) return line;
                }
            return null;
        }

        internal bool ReturnedToMenu()
        {
            if (!File.Exists(path))
            {
                phase=Phase.Waiting;
                Identified=false;
                fresh=false;
                return false;
            }
            using(var input=Open())
            {
                if (!fresh || input.Length<position)
                {
                    phase=Phase.Waiting;
                    Identified=false;
                    string header=Header(input);
                    if (String.IsNullOrEmpty(header) || header==previousHeader) return false;
                    previousHeader=header;
                    fresh=true;
                    position=0;
                    partial.Clear();
                }
                input.Position=position;
                int length;
                while ((length=input.Read(buffer,0,buffer.Length))>0)
                {
                    for (int i=0;i<length;i++)
                    {
                        char ch=(char)buffer[i];
                        if (ch=='\n')
                        {
                            Observe(partial.ToString());
                            partial.Clear();
                        }
                        else if(ch!='\r' && partial.Length<512) partial.Append(ch);
                    }
                }
                position=input.Position;
            }
            return phase==Phase.Menu;
        }

        void Observe(string line)
        {
            if(!Identified)
            {
                if (line.IndexOf("sk_launch",StringComparison.OrdinalIgnoreCase)>=0)
                {
                    string marker=line.Trim();
                    Identified=marker=="dvar set sk_launch "+launchTag ||
                        marker=="sk_launch \""+launchTag+"\"";
                }
                return;
            }
            if(line.StartsWith("LOADING... maps/",StringComparison.OrdinalIgnoreCase))
                phase=String.Equals(line,mapLine,StringComparison.OrdinalIgnoreCase)?Phase.Loading:Phase.Waiting;
            else if (line.StartsWith("CL_InitCGame:",StringComparison.Ordinal) && phase==Phase.Loading)
                phase=Phase.Playing;
            else if (phase==Phase.Playing && line.StartsWith("Disconnecting:",StringComparison.Ordinal))
                phase=Phase.Disconnecting;
            else if (line=="----- Server Shutdown -----" && phase==Phase.Disconnecting)
                phase=Phase.Shutdown;
            else if (line.StartsWith("SV_Shutdown:",StringComparison.Ordinal))
                phase=phase==Phase.Disconnecting && line=="SV_Shutdown: PLATFORM_DISCONNECTED_FROM_SERVER"
                    ? Phase.Shutdown : Phase.Waiting;
            else if (phase==Phase.Shutdown && String.Equals(line,unloadLine,StringComparison.OrdinalIgnoreCase))
                phase=Phase.Unloaded;
            else if (phase==Phase.Unloaded && (line=="Loading fastfile ui" || line=="Loading fastfile 'ui'"))
                phase=Phase.MenuLoading;
            // Wait for a rendered menu, not the start of the Direct3D reset.
            else if ((phase==Phase.MenuLoading || phase==Phase.Recovering) && (line=="Controller #0 signed in locally" ||
                line.StartsWith("Save Message First Frame Shown:",StringComparison.Ordinal)))
                phase=Phase.Menu;
            else if ((phase==Phase.MenuLoading || phase==Phase.Menu) && line=="R_ReleaseWorld()...")
                phase=Phase.Recovering;
            else if (line=="------ Server Initialization ------" || line=="quitting..." ||
                     line=="----- CL_Shutdown -----" || line.StartsWith("map_restart",StringComparison.Ordinal) ||
                     line.StartsWith("Server: ",StringComparison.Ordinal))
                phase=Phase.Waiting;
        }
    }

    internal sealed class GameSession : IDisposable
    {
        internal readonly Entry Map;
        internal readonly PlayMode Mode;
        internal readonly string LaunchWarning;
        internal readonly int PerkModels;
        internal long Started {get{return new DateTimeOffset(requestedAt).ToUnixTimeSeconds();}}
        Process game;
        readonly MatchLog[] logs;
        MatchLog log;
        readonly string expectedExe, launchTag;
        readonly string quitMenu;
        readonly ModFov modFov;
        readonly Action<string,bool> reportRecording;
        readonly RecordingSettings recordingSettings;
        SoloRecording recording;
        readonly DateTime requestedAt;
        long nextCheck;
        readonly Stopwatch clock=Stopwatch.StartNew();
        long closingAt=-1;
        long menuAt=-1, lockedAt=-1, lastActivity;
        public bool Recovered {get;private set;}
        public bool ReturnToManager {get;private set;}
        public bool Closing {get{return closingAt>=0 || Recovered;}}
        public bool WaitingForSteam {get{return game==null;}}
        public bool Exited {get{return game!=null && game.HasExited;}}
        public int ExitCode {get{return game.ExitCode;}}

        internal GameSession(Library library,Entry map,PlayMode mode,LanOptions lan,int fov,Action<string,bool> record=null)
        {
            string display=null;
            try {display=SteamPlayer.Current(library.Steam);}
            catch(Exception ex)
            {
                if(!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw;
                LaunchWarning="Could not read the Steam display name. Using the WaW profile name.";
            }
            var info=library.StartInfo(map,mode,lan,fov,display);
            if(LaunchWarning==null && SteamPlayer.ForGame(display)==null)
                LaunchWarning="Steam display name unavailable. Using the WaW profile name.";
            Map=map;
            Mode=mode;
            expectedExe=Path.Combine(library.Game,"CoDWaW.exe");
            if(mode==PlayMode.Solo && record!=null)
            {
                ObsStudio.CheckInstall();
                SoloState.CheckBuild(expectedExe);
                recordingSettings=RecordingSettings.Load(library.Data);
                Directory.CreateDirectory(recordingSettings.Folder);
                reportRecording=record;
            }
            // Steam hands the request to its existing client. Never treat steam.exe as the game.
            launchTag=Guid.NewGuid().ToString("N");
            if(mode==PlayMode.Solo && map.TrackSoloExit)
            {
                if(library.UsesHelper(map,fov)) FieldOfView.EnsureCamera(library.LocalMods,map.Id);
                logs=CreateLogs(library,map,launchTag,fov);
            }
            if(!map.Stock || mode!=PlayMode.Solo || library.UsesHelper(map,fov)) quitMenu=SoloQuit.Prepare(library,map,mode);
            if(quitMenu!=null) info.Arguments+=" +set sk_quit 1";
            info.Arguments+=" +set sk_launch "+launchTag;
            try
            {
                if(mode==PlayMode.Solo)
                {
                    try {PerkModels=PerkVisibility.Prepare(map);}
                    catch(Exception ex)
                    {
                        if(!(ex is InvalidDataException || ex is UnauthorizedAccessException || ex is IOException)) throw;
                        // A cosmetic adjustment must not prevent an otherwise playable map
                        // from starting. Never proceed if an original could not be restored.
                        PerkVisibility.Restore(map);
                        LaunchWarning="Perk visibility not applied: "+ex.Message;
                    }
                }
                else PerkVisibility.Restore(map);
                // Leave stock, LAN and unsupported fastfiles intact. T4M Enhanced
                // can still push rigid model cutoffs farther out on this client.
                bool extendRigid=PerkModels==0 && library.SupportsLodBias;
                bool adjustView=mode==PlayMode.Solo && library.ScalesView(map);
                if(extendRigid) info.Arguments+=" +set r_lodBiasRigid "+ModFov.RigidBias;
                if(adjustView || extendRigid)
                    modFov=new ModFov(library.Home,adjustView?(int?)fov:null,map.SpawnFov,extendRigid);
                clock.Restart();
                requestedAt=DateTime.UtcNow;
                using (Process request=Process.Start(info))
                    if(request==null) throw new InvalidOperationException("Windows could not start Steam.");
            }
            catch
            {
                RemoveHelpers();
                throw;
            }
        }

        internal static MatchLog[] CreateLogs(Library library,Entry map,string tag,int fov=FieldOfView.Default)
        {
            return library.LogPaths(map,fov).Select(path=>new MatchLog(path,map.Id,tag)).ToArray();
        }

        internal GameSession(Process receiver,params MatchLog[] matches)
        {
            game=receiver;
            logs=matches;
        }

        void FindGame()
        {
            if(clock.ElapsedMilliseconds<nextCheck) return;
            nextCheck=clock.ElapsedMilliseconds+650;
            var candidates=Process.GetProcessesByName("CoDWaW");
            if(clock.ElapsedMilliseconds>90000)
            {
                foreach(var candidate in candidates) candidate.Dispose();
                if(candidates.Length==0) Cleanup();
                throw new InvalidOperationException("Could not confirm the WaW session. Check Steam and choose Singleplayer if prompted.");
            }
            foreach(var p in candidates)
            {
                try
                {
                    if(game!=null || p.HasExited || p.StartTime.ToUniversalTime()<requestedAt ||
                        !String.Equals(p.MainModule.FileName,expectedExe,StringComparison.OrdinalIgnoreCase)) continue;
                    // Only the instance tagged by this launch is eligible for solo auto-exit.
                    using(var query=new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name='CoDWaW.exe' AND ProcessId="+p.Id+
                        " AND CommandLine LIKE '%"+launchTag+"%'"))
                    using(var result=query.Get())
                    {
                        if(result.Count==1 && !p.HasExited) game=p;
                    }
                }
                // The process list can include the game before its modules are readable. Try again next poll.
                catch (Win32Exception) {}
                catch (InvalidOperationException) { if(!p.HasExited) throw; }
                catch (ManagementException ex) {throw new InvalidOperationException("Cannot track the Steam game: "+ex.Message,ex);}
                finally { if(game!=p) p.Dispose(); }
            }
        }

        internal void Finish()
        {
            if(!Exited) return;
            Cleanup();
        }
        void Cleanup()
        {
            try {if(modFov!=null) modFov.Restore();}
            finally {RemoveHelpers();}
        }
        void RemoveHelpers()
        {
            if(quitMenu!=null) ReturnToManager=true;
            try {SoloQuit.Remove(quitMenu);}
            finally {if(PerkModels>0) PerkVisibility.Restore(Map);}
        }

        internal void Poll()
        {
            if(WaitingForSteam)
            {
                FindGame();
                if(game!=null && reportRecording!=null && !game.HasExited)
                {
                    try {recording=new SoloRecording(game,Map.Id,recordingSettings,reportRecording);}
                    catch(Exception ex)
                    {
                        if(!(ex is Win32Exception || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)) throw;
                        reportRecording("OBS could not start: "+ex.Message,true);
                    }
                }
                return;
            }
            if(logs==null || Exited) return;
            if(Recovered) return;
            bool returned;
            long before=log==null?0:log.BytesRead;
            try
            {
                if(log==null)
                {
                    returned=false;
                    foreach(var candidate in logs)
                    {
                        returned=candidate.ReturnedToMenu();
                        if(candidate.Identified) {log=candidate;break;}
                    }
                    if(log==null) return;
                }
                else returned=log.ReturnedToMenu();
                lockedAt=-1;
            }
            catch(IOException)
            {
                // The game may briefly lock or rename console.log when it rotates files.
                if(lockedAt<0) lockedAt=clock.ElapsedMilliseconds;
                if(clock.ElapsedMilliseconds-lockedAt>3000) throw;
                return;
            }
            if(Exited) return;
            long now=clock.ElapsedMilliseconds;
            if(before!=log.BytesRead) lastActivity=now;
            if (returned || log.StalledCandidate) ReturnToManager=true;
            else if(log.InMatch) ReturnToManager=false;
            if(!returned && !log.StalledCandidate)
            {
                menuAt=closingAt=-1;
                return;
            }
            // Recovery is restricted to the process we started, after a confirmed
            // disconnect AND unload, with no new map, shutdown or log progress.
            if((log.StalledCandidate || closingAt>=0) && now-Math.Max(lastActivity,closingAt)>=5000)
            {
                if(!game.HasExited)
                {
                    game.Kill();
                    Recovered=true;
                }
                return;
            }
            if(!returned || Closing) return;
            if(menuAt<0) menuAt=now;
            if(now-menuAt<300) return;
            game.Refresh();
            if(game.CloseMainWindow()) closingAt=clock.ElapsedMilliseconds;
            else if(!Exited && now-menuAt>2500)
                throw new InvalidOperationException("No WaW window was available to close. Please close it manually.");
        }

        public void Dispose()
        {
            if(recording!=null) recording.Dispose();
            if(game!=null) game.Dispose();
        }
    }
}
