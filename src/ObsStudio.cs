using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace SummoningKey
{
    // Run libobs out of process. It owns the graphics device, encoders and muxer, not
    // the user's OBS frontend, scenes, hotkeys or any recording already in progress.
    internal sealed class ObsStudio : IDisposable
    {
        internal const int BufferMs=150;
        const string Dll="obs.dll";
        static readonly IntPtr Nil=IntPtr.Zero;
        IntPtr scene,source,video,audio,output;
        bool started;
        string file;

        internal static string Bin
        {
            get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"obs-studio","bin","64bit");}
        }
        internal static string Folder
        {
            get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"Summoning Key");}
        }
        internal static void CheckInstall()
        {
            if(!Environment.Is64BitProcess || !File.Exists(Path.Combine(Bin,Dll)) ||
                !File.Exists(Path.Combine(Bin,"obs64.exe")))
                throw new InvalidOperationException("Install 64-bit OBS Studio 32 in Program Files to record solo games.");
            if(FileVersionInfo.GetVersionInfo(Path.Combine(Bin,Dll)).FileMajorPart!=32)
                throw new InvalidOperationException("This recorder requires OBS Studio 32 (64-bit).");
        }

        [StructLayout(LayoutKind.Sequential)]
        struct VideoInfo
        {
            public IntPtr Graphics;
            public uint Fps,Denominator,Width,Height,OutputWidth,OutputHeight;
            public int Format,Adapter;
            [MarshalAs(UnmanagedType.I1)] public bool Gpu;
            public int ColorSpace,Range,Scale;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct AudioInfo {public uint Rate;public int Speakers;}
        [StructLayout(LayoutKind.Sequential)]
        struct Size {public float Width,Height;}

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern IntPtr AddDllDirectory(string folder);
        [DllImport(Dll)] static extern byte obs_startup(string locale,byte[] config,IntPtr profiler);
        [DllImport(Dll)] static extern void obs_shutdown();
        [DllImport(Dll)] static extern byte obs_wait_for_destroy_queue();
        [DllImport(Dll)] static extern void obs_add_data_path(byte[] path);
        [DllImport(Dll)] static extern int obs_reset_video(ref VideoInfo info);
        [DllImport(Dll)] static extern byte obs_reset_audio(ref AudioInfo info);
        [DllImport(Dll)] static extern int obs_open_module(out IntPtr module,byte[] path,byte[] data);
        [DllImport(Dll)] static extern byte obs_init_module(IntPtr module);
        [DllImport(Dll)] static extern void obs_post_load_modules();
        [DllImport(Dll)] static extern IntPtr obs_data_create_from_json(byte[] json);
        [DllImport(Dll)] static extern void obs_data_release(IntPtr data);
        [DllImport(Dll)] static extern IntPtr obs_get_latest_input_type_id(string id);
        [DllImport(Dll)] static extern IntPtr obs_source_create(string id,string name,IntPtr data,IntPtr hotkeys);
        [DllImport(Dll)] static extern IntPtr obs_source_create_private(string id,string name,IntPtr data);
        [DllImport(Dll)] static extern void obs_source_filter_add(IntPtr source,IntPtr filter);
        [DllImport(Dll)] static extern void obs_source_set_sync_offset(IntPtr source,long nanoseconds);
        [DllImport(Dll)] static extern void obs_source_release(IntPtr source);
        [DllImport(Dll)] static extern uint obs_source_get_width(IntPtr source);
        [DllImport(Dll)] static extern uint obs_source_get_height(IntPtr source);
        [DllImport(Dll)] static extern IntPtr obs_scene_create_private(string name);
        [DllImport(Dll)] static extern IntPtr obs_scene_add(IntPtr scene,IntPtr source);
        [DllImport(Dll)] static extern void obs_sceneitem_set_bounds_type(IntPtr item,int type);
        [DllImport(Dll)] static extern void obs_sceneitem_set_bounds(IntPtr item,ref Size bounds);
        [DllImport(Dll)] static extern IntPtr obs_scene_get_source(IntPtr scene);
        [DllImport(Dll)] static extern void obs_set_output_source(uint channel,IntPtr source);
        [DllImport(Dll)] static extern void obs_scene_release(IntPtr scene);
        [DllImport(Dll)] static extern IntPtr obs_get_video();
        [DllImport(Dll)] static extern IntPtr obs_get_audio();
        [DllImport(Dll)] static extern IntPtr obs_video_encoder_create(string id,string name,IntPtr data,IntPtr keys);
        [DllImport(Dll)] static extern IntPtr obs_audio_encoder_create(string id,string name,IntPtr data,UIntPtr mixer,IntPtr keys);
        [DllImport(Dll)] static extern void obs_encoder_set_video(IntPtr encoder,IntPtr context);
        [DllImport(Dll)] static extern void obs_encoder_set_audio(IntPtr encoder,IntPtr context);
        [DllImport(Dll)] static extern void obs_encoder_release(IntPtr encoder);
        [DllImport(Dll)] static extern IntPtr obs_output_create(string id,string name,IntPtr data,IntPtr keys);
        [DllImport(Dll)] static extern void obs_output_set_video_encoder(IntPtr output,IntPtr encoder);
        [DllImport(Dll)] static extern void obs_output_set_audio_encoder(IntPtr output,IntPtr encoder,UIntPtr index);
        [DllImport(Dll)] static extern byte obs_output_start(IntPtr output);
        [DllImport(Dll)] static extern byte obs_output_active(IntPtr output);
        [DllImport(Dll)] static extern byte obs_output_pause(IntPtr output,byte paused);
        [DllImport(Dll)] static extern void obs_output_stop(IntPtr output);
        [DllImport(Dll)] static extern void obs_output_force_stop(IntPtr output);
        [DllImport(Dll)] static extern IntPtr obs_output_get_last_error(IntPtr output);
        [DllImport(Dll)] static extern void obs_output_release(IntPtr output);

        static byte[] Utf8(string text){return Encoding.UTF8.GetBytes(text+"\0");}
        static IntPtr Required(IntPtr pointer,string name)
        {
            if(pointer==Nil) throw new InvalidOperationException("OBS could not create "+name+".");
            return pointer;
        }
        static IntPtr Create(string name,object settings,Func<IntPtr,IntPtr> create)
        {
            var data=Required(obs_data_create_from_json(Utf8(new JavaScriptSerializer().Serialize(settings))),"settings");
            try {return Required(create(data),name);}
            finally {obs_data_release(data);}
        }
        internal void Initialize(bool sample=false)
        {
            Required(AddDllDirectory(Bin),"OBS plugin search path");
            string root=Path.GetFullPath(Path.Combine(Bin,@"..\.."));
            string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SummoningKey","OBS");
            Directory.CreateDirectory(config);
            obs_add_data_path(Utf8(Path.Combine(root,"data","libobs")));
            if(obs_startup("en-US",Utf8(config),Nil)==0) throw new InvalidOperationException("OBS initialization failed.");
            started=true;
            var sound=new AudioInfo{Rate=48000,Speakers=2};
            if(obs_reset_audio(ref sound)==0) throw new InvalidOperationException("OBS could not start stereo audio.");
            // NV12, Rec. 709 limited range. Both the canvas and the output are native 1440p.
            var display=new VideoInfo{Graphics=Marshal.StringToHGlobalAnsi(Path.Combine(Bin,"libobs-d3d11.dll")),Fps=60,Denominator=1,
                Width=2560,Height=1440,OutputWidth=2560,OutputHeight=1440,Format=2,Gpu=true,ColorSpace=2,Range=1,Scale=4};
            try
            {
                int code=obs_reset_video(ref display);
                if(code!=0) throw new InvalidOperationException("OBS could not start Direct3D 11 ("+code+").");
            }
            finally {Marshal.FreeHGlobal(display.Graphics);}
            foreach(string name in sample?new[]{"obs-ffmpeg","obs-filters","image-source"}:
                new[]{"obs-ffmpeg","win-wasapi","win-capture","obs-filters"})
            {
                IntPtr module;
                // libobs splits the module ID from its path on a forward slash, including on Windows.
                if(obs_open_module(out module,Utf8(Path.Combine(root,"obs-plugins","64bit",name+".dll").Replace('\\','/')),
                    Utf8(Path.Combine(root,"data","obs-plugins",name).Replace('\\','/')))!=0 || obs_init_module(module)==0)
                    throw new InvalidOperationException("Could not load OBS module "+name+".");
            }
            obs_post_load_modules();
            video=Create("AMD AV1 encoder",new {rate_control="CQP",cqp=18,preset="quality",keyint_sec=2},
                data=>obs_video_encoder_create("av1_texture_amf","Gameplay",data,Nil));
            audio=Create("AAC encoder",new {bitrate=256},
                data=>obs_audio_encoder_create("ffmpeg_aac","Game audio",data,UIntPtr.Zero,Nil));
            obs_encoder_set_video(video,obs_get_video());
            obs_encoder_set_audio(audio,obs_get_audio());
        }
        internal void CaptureGame(string window)
        {
            Required(obs_get_latest_input_type_id("wasapi_process_output_capture"),"application audio capture");
            SetSource("game_capture",new {capture_mode="window",window=window,priority=2,capture_audio=true,capture_cursor=false});
        }
        internal void SetSource(string id,object settings)
        {
            source=Create(id,settings,data=>obs_source_create(id,"World at War",data,Nil));
            // Hold video and its audio in OBS, not in the game. This lets us pause
            // before the first menu frame reaches the encoder.
            var delay=Create("video delay",new {delay_ms=BufferMs},
                data=>obs_source_create_private("gpu_delay","Pause buffer",data));
            try {obs_source_filter_add(source,delay);}
            finally {obs_source_release(delay);}
            obs_source_set_sync_offset(source,BufferMs*1000000L);
            scene=Required(obs_scene_create_private("Summoning Key"),"scene");
            var item=Required(obs_scene_add(scene,source),"scene item");
            var bounds=new Size{Width=2560,Height=1440};
            obs_sceneitem_set_bounds_type(item,2);
            obs_sceneitem_set_bounds(item,ref bounds);
            obs_set_output_source(0,obs_scene_get_source(scene));
        }
        internal bool Capturing {get{return source!=Nil && obs_source_get_width(source)>0 && obs_source_get_height(source)>0;}}
        internal bool Active {get{return output!=Nil && obs_output_active(output)!=0;}}
        internal string Error
        {
            get
            {
                string reason=output==Nil?null:Marshal.PtrToStringAnsi(obs_output_get_last_error(output));
                return String.IsNullOrWhiteSpace(reason)?"Check the AMD AV1 driver and available disk space.":reason;
            }
        }
        internal void Start(string path)
        {
            if(!Capturing || output!=Nil) throw new InvalidOperationException("OBS capture is not ready.");
            if(File.Exists(path)) throw new IOException("Recording already exists: "+path);
            file=path;
            output=Create("MKV output",new {path=path},data=>obs_output_create("ffmpeg_muxer","Attempt",data,Nil));
            obs_output_set_video_encoder(output,video);
            obs_output_set_audio_encoder(output,audio,UIntPtr.Zero);
            if(obs_output_start(output)==0) throw new InvalidOperationException("OBS recording failed. "+Error);
        }
        internal void Pause(bool paused)
        {
            if(!Active || obs_output_pause(output,(byte)(paused?1:0))==0)
                throw new InvalidOperationException("OBS could not "+(paused?"pause":"resume")+". "+Error);
        }
        internal void Stop()
        {
            if(output==Nil) return;
            try
            {
                if(!Active) throw new IOException("OBS recording ended unexpectedly. "+Error);
                obs_output_stop(output);
                var clock=Stopwatch.StartNew();
                while(Active && clock.ElapsedMilliseconds<8000) Thread.Sleep(15);
                if(Active)
                {
                    obs_output_force_stop(output);
                    throw new IOException("OBS did not finish saving "+Path.GetFileName(file)+".");
                }
                if(!File.Exists(file) || new FileInfo(file).Length==0) throw new IOException("OBS saved no video. "+Error);
            }
            finally {obs_output_release(output);output=Nil;}
        }
        public void Dispose()
        {
            if(!started) return;
            try
            {
                if(Active) Stop();
                else if(output!=Nil) obs_output_release(output);
            }
            finally
            {
                obs_set_output_source(0,Nil);
                if(scene!=Nil) obs_scene_release(scene);
                if(source!=Nil) obs_source_release(source);
                if(audio!=Nil) obs_encoder_release(audio);
                if(video!=Nil) obs_encoder_release(video);
                obs_wait_for_destroy_queue();
                obs_shutdown();
                started=false;
            }
        }
    }
}
