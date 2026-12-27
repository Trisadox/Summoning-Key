using System;
using System.Collections.Generic;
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
        internal readonly RecordingSettings Settings;
        internal string Encoder {get;private set;}
        const string Dll="obs.dll";
        static readonly IntPtr Nil=IntPtr.Zero;
        IntPtr scene,source,video,audio,output;
        bool started;
        string file;

        internal static readonly string Bin=FindBin();
        static string FindBin()
        {
            string root=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string standard=Path.Combine(root,"obs-studio","bin","64bit");
            if(File.Exists(Path.Combine(standard,"obs64.exe"))) return standard;
            var installed=Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\OBS Studio","",null) as string;
            if(!String.IsNullOrWhiteSpace(installed) && Path.IsPathRooted(installed) && !installed.StartsWith(@"\\"))
                return Path.Combine(installed,"bin","64bit");
            return standard;
        }
        internal ObsStudio(RecordingSettings settings)
        {
            settings.Validate();
            Settings=settings;
        }
        internal static void CheckInstall()
        {
            if(!Environment.Is64BitProcess || !File.Exists(Path.Combine(Bin,Dll)) ||
                !File.Exists(Path.Combine(Bin,"obs64.exe")))
                throw new InvalidOperationException("Install 64-bit OBS Studio 32 with its Windows installer to record solo games.");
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
        [DllImport(Dll)] static extern IntPtr obs_get_encoder_codec(string id);
        [DllImport(Dll)] static extern IntPtr obs_data_create_from_json(byte[] json);
        [DllImport(Dll)] static extern void obs_data_release(IntPtr data);
        [DllImport(Dll)] static extern IntPtr obs_get_latest_input_type_id(string id);
        [DllImport(Dll)] static extern IntPtr obs_source_create(string id,string name,IntPtr data,IntPtr hotkeys);
        [DllImport(Dll)] static extern IntPtr obs_source_create_private(string id,string name,IntPtr data);
        [DllImport(Dll)] static extern void obs_source_filter_add(IntPtr source,IntPtr filter);
        [DllImport(Dll)] static extern void obs_source_set_sync_offset(IntPtr source,long nanoseconds);
        [DllImport(Dll)] static extern void obs_source_set_volume(IntPtr source,float volume);
        [DllImport(Dll)] static extern void obs_source_release(IntPtr source);
        [DllImport(Dll)] static extern uint obs_source_get_width(IntPtr source);
        [DllImport(Dll)] static extern uint obs_source_get_height(IntPtr source);
        [DllImport(Dll)] static extern IntPtr obs_scene_create_private(string name);
        [DllImport(Dll)] static extern IntPtr obs_scene_add(IntPtr scene,IntPtr source);
        [DllImport(Dll)] static extern void obs_sceneitem_set_bounds_type(IntPtr item,int type);
        [DllImport(Dll)] static extern void obs_sceneitem_set_scale_filter(IntPtr item,int filter);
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
        [DllImport(Dll)] static extern int obs_output_get_total_frames(IntPtr output);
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
            var sound=new AudioInfo{Rate=(uint)Settings.SampleRate,Speakers=Settings.Channels};
            if(obs_reset_audio(ref sound)==0) throw new InvalidOperationException("OBS could not start game audio.");
            var display=new VideoInfo{Graphics=Marshal.StringToHGlobalAnsi(Path.Combine(Bin,"libobs-d3d11.dll")),
                Fps=(uint)Settings.Fps,Denominator=1,Width=(uint)Settings.Width,Height=(uint)Settings.Height,
                OutputWidth=(uint)Settings.Width,OutputHeight=(uint)Settings.Height,Format=2,Gpu=true,
                Adapter=Settings.Adapter,ColorSpace=Settings.Rec601?1:2,Range=Settings.FullRange?2:1,
                Scale=Array.IndexOf(RecordingSettings.Filters,Settings.Filter)+2};
            try
            {
                int code=obs_reset_video(ref display);
                if(code!=0) throw new InvalidOperationException("OBS could not start Direct3D 11 ("+code+").");
            }
            finally {Marshal.FreeHGlobal(display.Graphics);}
            var modules=new List<string>{"obs-ffmpeg"};
            if(Settings.BufferMs>0) modules.Add("obs-filters");
            if(sample) modules.Add("image-source");
            else
            {
                if(Settings.CaptureAudio) modules.Add("win-wasapi");
                modules.Add("win-capture");
            }
            bool auto=Settings.Encoder==RecordingSettings.Auto;
            if(auto || Settings.Encoder.StartsWith("obs_nvenc")) modules.Add("obs-nvenc");
            if(auto || Settings.Encoder.StartsWith("obs_qsv")) modules.Add("obs-qsv11");
            if(auto || Settings.Encoder=="obs_x264") modules.Add("obs-x264");
            foreach(string name in modules)
            {
                IntPtr module;
                // libobs splits the module ID from its path on a forward slash, including on Windows.
                if(obs_open_module(out module,Utf8(Path.Combine(root,"obs-plugins","64bit",name+".dll").Replace('\\','/')),
                    Utf8(Path.Combine(root,"data","obs-plugins",name).Replace('\\','/')))!=0 || obs_init_module(module)==0)
                {
                    // NVENC and Quick Sync decline initialization on unsupported adapters.
                    if(auto && (name=="obs-nvenc" || name=="obs-qsv11")) continue;
                    throw new InvalidOperationException("Could not load "+name+". Check your drivers or select another encoder.");
                }
            }
            obs_post_load_modules();
            Encoder=Settings.Resolve(id=>obs_get_encoder_codec(id)!=Nil);
            video=Create(RecordingSettings.Encoders[Encoder],Settings.VideoOptions(Encoder),
                data=>obs_video_encoder_create(Encoder,"Gameplay",data,Nil));
            // The OBS file muxer requires an audio stream even when game capture is muted.
            audio=Create(Settings.AudioCodec+" encoder",new {bitrate=Settings.AudioBitrate},
                data=>obs_audio_encoder_create(Settings.AudioCodec=="Opus"?"ffmpeg_opus":"ffmpeg_aac","Game audio",data,UIntPtr.Zero,Nil));
            obs_encoder_set_video(video,obs_get_video());
            obs_encoder_set_audio(audio,obs_get_audio());
        }
        internal void CaptureGame(string window)
        {
            if(Settings.CaptureAudio) Required(obs_get_latest_input_type_id("wasapi_process_output_capture"),"application audio capture");
            SetSource("game_capture",new {capture_mode="window",window=window,priority=2,capture_audio=Settings.CaptureAudio,
                capture_cursor=Settings.Cursor,limit_framerate=Settings.LimitCapture});
        }
        internal void SetSource(string id,object settings)
        {
            source=Create(id,settings,data=>obs_source_create(id,"World at War",data,Nil));
            // Hold video and its audio in OBS, not in the game. This lets us pause
            // before the first menu frame reaches the encoder.
            if(Settings.BufferMs>0)
            {
                var delay=Create("video delay",new {delay_ms=Settings.BufferMs},
                    data=>obs_source_create_private("gpu_delay","Pause buffer",data));
                try {obs_source_filter_add(source,delay);}
                finally {obs_source_release(delay);}
            }
            obs_source_set_sync_offset(source,(Settings.BufferMs+Settings.AudioOffset)*1000000L);
            obs_source_set_volume(source,Settings.CaptureAudio?Settings.Volume/100f:0f);
            scene=Required(obs_scene_create_private("Summoning Key"),"scene");
            var item=Required(obs_scene_add(scene,source),"scene item");
            var bounds=new Size{Width=Settings.Width,Height=Settings.Height};
            obs_sceneitem_set_bounds_type(item,Settings.Stretch?1:2);
            obs_sceneitem_set_scale_filter(item,Array.IndexOf(RecordingSettings.Filters,Settings.Filter)+2);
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
                return String.IsNullOrWhiteSpace(reason)?"Check "+RecordingSettings.Encoders[Encoder]+", drivers and available disk space.":reason;
            }
        }
        internal void Start(string path)
        {
            if(!Capturing || output!=Nil) throw new InvalidOperationException("OBS capture is not ready.");
            if(File.Exists(path)) throw new IOException("Recording already exists: "+path);
            file=path;
            output=Create(Settings.Container+" output",new {path=path,
                muxer_settings=Settings.Container=="MP4"?"movflags=frag_keyframe+empty_moov+default_base_moof":""},
                data=>obs_output_create("ffmpeg_muxer","Attempt",data,Nil));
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
                if(!File.Exists(file) || new FileInfo(file).Length==0 || obs_output_get_total_frames(output)==0)
                    throw new IOException("OBS saved no video. "+Error);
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
