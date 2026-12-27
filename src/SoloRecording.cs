using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace SummoningKey
{
    internal enum RecordingAction { None, Start, Pause, Resume, Stop }

    internal sealed class Attempt
    {
        const int ServerCountMask=4;
        int generation;
        int lastTime;
        long lastAdvance,readyAt;
        bool tracking,paused;
        readonly RecordingSettings settings;
        internal bool Recording {get;private set;}
        internal Attempt(RecordingSettings settings){this.settings=settings;}

        // The solo simulation clock stops in the pause menu. Unlike an Escape-key
        // toggle this also handles controllers, nested options and cancelled restarts.
        internal RecordingAction Observe(long now,bool playing,int time,bool capturing,int snapFlags)
        {
            // fast_restart flips SNAPFLAG_SERVERCOUNT for the whole next attempt.
            // The clock may continue and cg.mapRestart can clear between polls.
            int current=snapFlags&ServerCountMask;
            if(!playing || (tracking && (generation!=current || time<lastTime-100)))
            {
                tracking=false;
                if(!Recording) return RecordingAction.None;
                if(settings.SplitRestarts)
                {
                    paused=Recording=false;
                    return RecordingAction.Stop;
                }
                if(paused) return RecordingAction.None;
                paused=true;
                return RecordingAction.Pause;
            }
            if(!tracking)
            {
                tracking=true;
                generation=current;
                lastTime=time;
                lastAdvance=now;
                readyAt=now+settings.BufferMs;
                return RecordingAction.None;
            }
            if(!capturing || (settings.PauseMenus && time<=lastTime && now-lastAdvance>=70))
            {
                readyAt=now+settings.BufferMs+30;
                if(Recording && !paused)
                {
                    paused=true;
                    return RecordingAction.Pause;
                }
            }
            if(time>lastTime)
            {
                lastTime=time;
                lastAdvance=now;
                if(now<readyAt || !capturing) return RecordingAction.None;
                if(!Recording){Recording=true;return RecordingAction.Start;}
                if(paused){paused=false;return RecordingAction.Resume;}
            }
            return RecordingAction.None;
        }
    }

    // The Steam 1.7 SP client exposes these fields at fixed offsets. Only read the
    // tagged solo game's map, clock and snapshot state. Never patch game memory.
    internal sealed class SoloState : IDisposable
    {
        const int Cg=0x034732b8,MapName=0x009592b8;
        const int FirstSnapshot=Cg+0x2c,SecondSnapshot=FirstSnapshot+0x55620;
        readonly SafeProcessHandle handle;
        readonly string map;
        readonly byte[] name=new byte[64],value=new byte[4];
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int id);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool ReadProcessMemory(SafeProcessHandle process,IntPtr address,[Out] byte[] bytes,UIntPtr size,out UIntPtr count);

        internal static void CheckBuild(string exe)
        {
            using(var data=new BinaryReader(File.OpenRead(exe)))
            {
                data.BaseStream.Position=60;
                int header=data.ReadInt32();
                data.BaseStream.Position=header+8;
                if(data.ReadUInt32()!=0x4aea1f46 || data.BaseStream.Length!=5902336)
                    throw new InvalidOperationException("Automatic recording supports the Steam WaW 1.7 single-player build only.");
            }
        }
        internal SoloState(Process game,string id)
        {
            if(!String.Equals(game.ProcessName,"CoDWaW",StringComparison.OrdinalIgnoreCase) ||
                !Regex.IsMatch(id,@"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]*\z"))
                throw new InvalidOperationException("Invalid solo recording target.");
            CheckBuild(game.MainModule.FileName);
            map=id;
            handle=OpenProcess(0x10,false,game.Id);
            if(handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        void Read(int address,byte[] bytes)
        {
            UIntPtr count;
            var length=(UIntPtr)(uint)bytes.Length;
            if(!ReadProcessMemory(handle,(IntPtr)address,bytes,length,out count) || count!=length)
                throw new Win32Exception(Marshal.GetLastWin32Error(),"Cannot read WaW match state.");
        }
        int Number(int address){Read(address,value);return BitConverter.ToInt32(value,0);}
        internal bool Sample(out int time,out int snapFlags)
        {
            Read(MapName,name);
            int end=Array.IndexOf(name,(byte)0);
            time=Number(Cg+0xaac7c);
            bool current=end>0 && String.Equals(Encoding.ASCII.GetString(name,0,end),map,StringComparison.OrdinalIgnoreCase);
            int snap=Number(Cg+0x24);
            // cg.snap alternates between the two embedded snapshot_s buffers.
            // Read only the first word of the current one, never an arbitrary address.
            snapFlags=(snap==FirstSnapshot || snap==SecondSnapshot)?Number(snap):0;
            bool loading=(Number(Cg+0xb7c0c)&255)!=0;
            bool restarting=(Number(Cg+0xaac8c)&255)!=0;
            return current && snap!=0 && !loading && !restarting;
        }
        public void Dispose(){handle.Dispose();}
    }

    internal sealed class SoloRecording : IDisposable
    {
        readonly StreamWriter input;
        readonly Task completion;
        const string Prefix="SK-OBS: ";
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int GetClassName(IntPtr window,StringBuilder name,int length);

        // OBS resolves its hardware probes and file muxer relative to the host executable.
        // Stage only those helpers and our worker in a private, per-run directory.
        internal static ProcessStartInfo Prepare(string directory,string argument)
        {
            ObsStudio.CheckInstall();
            Directory.CreateDirectory(directory);
            string host=Path.Combine(directory,"Summoning Key Recorder.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location,host);
            File.Copy(Path.Combine(ObsStudio.Bin,"obs-ffmpeg-mux.exe"),Path.Combine(directory,"obs-ffmpeg-mux.exe"));
            foreach(string file in new[]{"obs-amf-test.exe","obs-nvenc-test.exe","obs-qsv-test.exe"})
                if(File.Exists(Path.Combine(ObsStudio.Bin,file)))
                    File.Copy(Path.Combine(ObsStudio.Bin,file),Path.Combine(directory,file));
            var info=new ProcessStartInfo(host,argument){WorkingDirectory=ObsStudio.Bin,UseShellExecute=false,
                CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
            info.EnvironmentVariables["PATH"]=ObsStudio.Bin+";"+Environment.GetEnvironmentVariable("PATH");
            return info;
        }
        internal static string Pack(RecordingSettings settings)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(settings.Serialize()));
        }
        internal static RecordingSettings Unpack(string text)
        {
            return RecordingSettings.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(text)));
        }
        internal SoloRecording(Process game,string map,RecordingSettings settings,Action<string,bool> notify)
        {
            string directory=Path.Combine(Path.GetTempPath(),"summoning-record-"+Guid.NewGuid().ToString("N"));
            var worker=new Process();
            try
            {
                worker.StartInfo=Prepare(directory,"--record-solo");
                if(!worker.Start()) throw new InvalidOperationException("Cannot start OBS recorder.");
                input=worker.StandardInput;
            }
            catch
            {
                worker.Dispose();
                if(Directory.Exists(directory)) Directory.Delete(directory,true);
                throw;
            }
            completion=Task.Run(delegate{
                bool reported=false;
                try
                {
                    worker.BeginErrorReadLine();
                    string line;
                    while((line=worker.StandardOutput.ReadLine())!=null)
                    {
                        if(!line.StartsWith(Prefix,StringComparison.Ordinal)) continue;
                        string message=line.Substring(Prefix.Length);
                        reported=message.StartsWith("Error:",StringComparison.Ordinal);
                        notify(message,reported);
                    }
                    worker.WaitForExit();
                    if(!reported && worker.ExitCode!=0) notify("OBS recorder exited ("+worker.ExitCode+").",true);
                }
                catch(IOException ex){notify("OBS recorder connection: "+ex.Message,true);}
                finally
                {
                    worker.Dispose();
                    try {Directory.Delete(directory,true);}
                    catch(IOException ex){notify("Recorder cleanup: "+ex.Message,true);}
                    catch(UnauthorizedAccessException ex){notify("Recorder cleanup: "+ex.Message,true);}
                }
            });
            try
            {
                input.WriteLine(game.Id);
                input.WriteLine(map);
                input.WriteLine(Pack(settings));
            }
            catch(IOException){input.Close();throw;}
        }
        public void Dispose()
        {
            input.Close();
            completion.Wait(3000);
        }
        static string Escape(string text){return text.Replace("#","#22").Replace(":","#3A");}
        static void Report(string text){Console.WriteLine(Prefix+text);}
        internal static void Apply(ObsStudio obs,RecordingAction action,string folder,string map,ref int saved)
        {
            switch(action)
            {
                case RecordingAction.Start:
                    obs.Start(Path.Combine(folder,obs.Settings.FileName(map,DateTime.Now)));
                    Report("Recording  /  "+obs.Settings.Summary(obs.Encoder));break;
                case RecordingAction.Pause:obs.Pause(true);Report("Recording paused");break;
                case RecordingAction.Resume:obs.Pause(false);Report("Recording resumed");break;
                case RecordingAction.Stop:obs.Stop();saved++;Report("Attempt saved. Waiting for gameplay.");break;
            }
        }
        internal static string Test(RecordingSettings settings)
        {
            string directory=Path.Combine(Path.GetTempPath(),"summoning-test-"+Guid.NewGuid().ToString("N"));
            try
            {
                using(var worker=Process.Start(Prepare(directory,"--test-recording")))
                {
                    if(worker==null) throw new InvalidOperationException("Could not start the OBS test.");
                    var output=worker.StandardOutput.ReadToEndAsync();
                    worker.BeginErrorReadLine();
                    worker.StandardInput.WriteLine(Pack(settings));
                    worker.StandardInput.Close();
                    if(!worker.WaitForExit(45000))
                    {
                        worker.Kill();
                        worker.WaitForExit();
                        throw new IOException("The OBS test timed out. Try a lower resolution or another encoder.");
                    }
                    string result=null;
                    foreach(var line in output.GetAwaiter().GetResult().Split('\n'))
                        if(line.StartsWith(Prefix,StringComparison.Ordinal)) result=line.Substring(Prefix.Length).Trim();
                    if(worker.ExitCode!=0 || String.IsNullOrEmpty(result))
                        throw new InvalidOperationException(result??"OBS test failed. Check the encoder and video driver.");
                    return result;
                }
            }
            finally {if(Directory.Exists(directory)) Directory.Delete(directory,true);}
        }
        internal static int Run(bool test=false)
        {
            try
            {
                if(test)
                {
                    var options=Unpack(Console.ReadLine());
                    Directory.CreateDirectory(options.Folder);
                    using(var sample=new ObsStudio(options))
                    {
                        sample.Initialize(true);
                        sample.SetSource("color_source_v3",new {width=1280,height=720,color=0xff3040b0u});
                        Thread.Sleep(options.BufferMs+350);
                        sample.Start(Path.Combine(options.Folder,options.FileName("Summoning Key test",DateTime.Now)));
                        Thread.Sleep(2000);
                        sample.Stop();
                        Report("Test saved  /  "+options.Summary(sample.Encoder));
                    }
                    return 0;
                }
                int pid=Int32.Parse(Console.ReadLine(),CultureInfo.InvariantCulture);
                string map=Console.ReadLine();
                var settings=Unpack(Console.ReadLine());
                using(var game=Process.GetProcessById(pid))
                using(var state=new SoloState(game,map))
                using(var obs=new ObsStudio(settings))
                {
                    var closed=Task.Run(()=>Console.ReadLine());
                    Directory.CreateDirectory(settings.Folder);
                    obs.Initialize();
                    var clock=Stopwatch.StartNew();
                    var attempt=new Attempt(settings);
                    bool configured=false,played=false;
                    int saved=0;
                    long waiting=-1;
                    while(!closed.IsCompleted && !game.HasExited)
                    {
                        if(!configured)
                        {
                            game.Refresh();
                            var name=new StringBuilder(256);
                            if(game.MainWindowHandle==IntPtr.Zero || GetClassName(game.MainWindowHandle,name,name.Capacity)==0)
                            {
                                Thread.Sleep(100);
                                continue;
                            }
                            obs.CaptureGame(Escape(game.MainWindowTitle)+":"+Escape(name.ToString())+":CoDWaW.exe");
                            configured=true;
                        }
                        int time,snapFlags;
                        bool playing;
                        try {playing=state.Sample(out time,out snapFlags);}
                        catch(Win32Exception){if(game.HasExited) break;throw;}
                        long now=clock.ElapsedMilliseconds;
                        bool capturing=obs.Capturing;
                        if(!playing || capturing) waiting=-1;
                        else if(waiting<0) waiting=now;
                        else if(now-waiting>15000) throw new IOException("OBS could not capture CoDWaW.exe. Check other game capture programs.");
                        if(!played && now>180000) throw new IOException("No active solo game detected. Check the game version and map.");
                        if(attempt.Recording && !obs.Active) throw new IOException(obs.Error);
                        var action=attempt.Observe(now,playing,time,capturing,snapFlags);
                        if(action!=RecordingAction.None) Apply(obs,action,settings.Folder,map,ref saved);
                        if(attempt.Recording) played=true;
                        Thread.Sleep(15);
                    }
                    if(attempt.Recording){obs.Stop();saved++;}
                    if(saved>0) Report("Saved "+saved+(saved==1?" recording":" recordings")+" in "+settings.Folder);
                    else Report("No gameplay recorded.");
                }
                return 0;
            }
            catch(Exception ex)
            {
                Report("Error: "+ex.Message);
                return 1;
            }
        }
    }
}
