using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace SummoningKey
{
    internal sealed class RecordingSettings
    {
        internal const string Auto="auto";
        internal static readonly Dictionary<string,string> Encoders=new Dictionary<string,string>{
            {Auto,"Automatic  /  hardware first"},
            {"av1_texture_amf","AMD AMF  /  AV1"},{"h265_texture_amf","AMD AMF  /  HEVC"},{"h264_texture_amf","AMD AMF  /  H.264"},
            {"obs_nvenc_av1_tex","NVIDIA NVENC  /  AV1"},{"obs_nvenc_hevc_tex","NVIDIA NVENC  /  HEVC"},{"obs_nvenc_h264_tex","NVIDIA NVENC  /  H.264"},
            {"obs_qsv11_av1","Intel Quick Sync  /  AV1"},{"obs_qsv11_hevc","Intel Quick Sync  /  HEVC"},{"obs_qsv11_v2","Intel Quick Sync  /  H.264"},
            {"obs_x264","CPU  /  x264 H.264"}
        };
        internal static readonly string[] Preference={"av1_texture_amf","obs_nvenc_av1_tex","obs_qsv11_av1",
            "h264_texture_amf","obs_nvenc_h264_tex","obs_qsv11_v2","obs_x264"};
        internal static readonly string[] Rates={"Quality","CBR","VBR"};
        internal static readonly string[] Filters={"Bicubic","Bilinear","Lanczos","Area"};
        internal static readonly int[] AudioRates={64,96,128,160,192,224,256,320};
        internal static readonly string[] Containers={"MKV","MP4"};
        internal static readonly string[] AudioCodecs={"AAC","Opus"};
        internal static readonly string[] Profiles={"Auto","High","Main"};
        internal static readonly string[] CpuTunes={"Auto","film","animation","grain","stillimage","fastdecode","zerolatency"};
        internal static readonly string[] NvTunes={"Auto","High quality","Low latency","Ultra low latency"};
        internal static readonly string[] Passes={"Auto","Single pass","Two passes / quarter","Two passes / full"};
        internal static readonly string[] Latencies={"Normal","Low","Ultra-low"};
        internal static readonly string[] Switches={"Auto","On","Off"};
        public string Encoder=Auto,Rate="Quality",Preset="Quality",Filter="Lanczos",Container="MKV",AudioCodec="AAC";
        public string Profile="Auto",CpuTune="Auto",NvTune="Auto",Multipass="Auto",Latency="Normal",Lookahead="Auto",Adaptive="Auto";
        public int Width=2560,Height=1440,Fps=60,Quality=18,Bitrate=20000,MaxBitrate=30000,Keyframe=2,BFrames=-1;
        public int AudioBitrate=256,SampleRate=48000,Channels=2,Volume=100,BufferMs=150,Adapter=0;
        public bool CaptureAudio=true,Cursor=false,LimitCapture=false,FullRange=false,Stretch=false;
        public bool PauseMenus=true,SplitRestarts=true,DateFirst=false,Rec601=false,PreAnalysis=false;
        public int AudioOffset=0;
        public string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"Summoning Key");

        internal static string[] Presets(string id)
        {
            if(id==Auto) return new[]{"Quality","Balanced","Speed"};
            if(id=="obs_x264") return new[]{"ultrafast","superfast","veryfast","faster","fast","medium","slow","slower","veryslow"};
            if(id.StartsWith("obs_nvenc_")) return new[]{"P1","P2","P3","P4","P5","P6","P7"};
            if(id.StartsWith("obs_qsv")) return new[]{"TU1","TU2","TU3","TU4","TU5","TU6","TU7"};
            return id=="av1_texture_amf"?new[]{"Quality","Balanced","Speed","High quality"}:new[]{"Quality","Balanced","Speed"};
        }
        internal static string DefaultPreset(string id)
        {
            if(id=="obs_x264") return "veryfast";
            if(id.StartsWith("obs_nvenc_")) return "P5";
            if(id.StartsWith("obs_qsv")) return "TU4";
            return "Quality";
        }
        internal static bool PeakControl(string id)
        {
            return id.StartsWith("obs_qsv") || id.StartsWith("obs_nvenc_");
        }
        internal static bool H264(string id)
        {
            return id.Contains("h264") || id=="obs_x264" || id=="obs_qsv11_v2";
        }
        internal string Resolve(Func<string,bool> supported)
        {
            if(Encoder!=Auto)
            {
                if(supported(Encoder)) return Encoder;
                throw new InvalidOperationException(Encoders[Encoder]+" is unavailable. Choose Automatic or CPU x264.");
            }
            string choice=Preference.FirstOrDefault(supported);
            if(choice==null) throw new InvalidOperationException("OBS could not find a supported video encoder.");
            return choice;
        }
        internal Dictionary<string,object> VideoOptions(string id)
        {
            bool cpu=id=="obs_x264",intel=id.StartsWith("obs_qsv"),nvidia=id.StartsWith("obs_nvenc_");
            string preset=Preset;
            if(Encoder==Auto)
            {
                int index=Array.IndexOf(Presets(Auto),Preset);
                if(cpu) preset=new[]{"veryfast","superfast","ultrafast"}[index];
                if(intel) preset=new[]{"TU3","TU4","TU7"}[index];
                if(nvidia) preset=new[]{"P5","P4","P2"}[index];
            }
            if(!intel) preset=preset=="High quality"?"highQuality":preset.ToLowerInvariant();
            var options=new Dictionary<string,object>{
                {"rate_control",Rate=="Quality"?(cpu?"CRF":"CQP"):Rate},
                {intel?"target_usage":"preset",preset},{"keyint_sec",Keyframe}
            };
            if(Rate!="Quality") options["bitrate"]=Bitrate;
            if(Rate=="Quality" || (cpu && Rate=="VBR")) options[cpu?"crf":"cqp"]=Quality;
            if(Rate=="VBR" && PeakControl(id)) options["max_bitrate"]=Encoder==Auto?Bitrate*3/2:MaxBitrate;
            if(BFrames>=0 && id!="h265_texture_amf") options["bf"]=BFrames;
            if(H264(id) && Profile!="Auto") options["profile"]=Profile.ToLowerInvariant();
            if(cpu && CpuTune!="Auto") options["tune"]=CpuTune;
            if(intel) options["latency"]=Latency.ToLowerInvariant();
            if(id.EndsWith("_amf") && PreAnalysis) options["pre_analysis"]=true;
            if(nvidia)
            {
                if(NvTune!="Auto") options["tune"]=new[]{"","hq","ll","ull"}[Array.IndexOf(NvTunes,NvTune)];
                if(Multipass!="Auto") options["multipass"]=new[]{"","disabled","qres","fullres"}[Array.IndexOf(Passes,Multipass)];
                if(Lookahead!="Auto") options["lookahead"]=Lookahead=="On";
                if(Adaptive!="Auto") options["adaptive_quantization"]=Adaptive=="On";
            }
            return options;
        }
        internal string Summary(string id)
        {
            return Width+" x "+Height+" / "+Fps+" fps / "+Encoders[id]+" / "+Container;
        }
        internal string FileName(string map,DateTime now)
        {
            string stamp=now.ToString("yyyy-MM-dd HH-mm-ss-fff",System.Globalization.CultureInfo.InvariantCulture);
            return (DateFirst?stamp+" "+map:map+" "+stamp)+"."+Container.ToLowerInvariant();
        }
        internal void Validate()
        {
            if(String.IsNullOrEmpty(Encoder) || !Encoders.ContainsKey(Encoder) || !Presets(Encoder).Contains(Preset) ||
                !Rates.Contains(Rate) || !Filters.Contains(Filter) || !Containers.Contains(Container) || !AudioCodecs.Contains(AudioCodec) ||
                !Profiles.Contains(Profile) || !CpuTunes.Contains(CpuTune) || !NvTunes.Contains(NvTune) || !Passes.Contains(Multipass) ||
                !Latencies.Contains(Latency) || !Switches.Contains(Lookahead) || !Switches.Contains(Adaptive))
                throw new InvalidDataException("Select a supported encoder, preset and file format.");
            if(Width<320 || Width>7680 || Height<180 || Height>4320 || Width%2!=0 || Height%2!=0)
                throw new InvalidDataException("Use even dimensions between 320 x 180 and 7680 x 4320.");
            if(Adapter<0 || Adapter>7) throw new InvalidDataException("Select a graphics adapter between 0 and 7.");
            if(Fps<15 || Fps>240 || BufferMs<0 || BufferMs>500 || BufferMs%10!=0)
                throw new InvalidDataException("Choose 15-240 fps and a pause buffer of 0-500 ms in 10 ms steps.");
            if(Quality<1 || Quality>(Encoder.Contains("av1")?63:51) || Bitrate<100 || Bitrate>500000 || MaxBitrate<100 || MaxBitrate>500000 ||
                Keyframe<0 || Keyframe>10 || BFrames < -1 || BFrames>3)
                throw new InvalidDataException("Video encoder settings are outside the supported range.");
            if(Rate=="VBR" && PeakControl(Encoder) && MaxBitrate<Bitrate)
                throw new InvalidDataException("Maximum bitrate must be at least the target bitrate.");
            if(!AudioRates.Contains(AudioBitrate) || (SampleRate!=48000 && SampleRate!=44100) ||
                Channels<1 || Channels>2 || Volume<0 || Volume>200 || AudioOffset < -1000 || AudioOffset>1000)
                throw new InvalidDataException("Unsupported audio settings.");
            if(AudioCodec=="Opus" && (Container!="MKV" || SampleRate!=48000))
                throw new InvalidDataException("Use MKV and 48 kHz for Opus audio.");
            if(String.IsNullOrWhiteSpace(Folder) || !System.Text.RegularExpressions.Regex.IsMatch(Folder,@"\A[A-Za-z]:\\") ||
                Folder.Substring(2).IndexOfAny(new[]{':','*','?','"','<','>','|'})>=0 || Folder.Any(Char.IsControl) ||
                Folder.Length>200 || Path.GetFullPath(Folder).TrimEnd('\\')!=Folder.TrimEnd('\\'))
                throw new InvalidDataException("Choose a local recording folder with a full drive path.");
        }
        internal string Serialize()
        {
            Validate();
            return new JavaScriptSerializer().Serialize(this);
        }
        internal static RecordingSettings Parse(string json)
        {
            RecordingSettings value;
            try {value=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=4}.Deserialize<RecordingSettings>(json);}
            catch(Exception ex)
            {
                if(!(ex is ArgumentException || ex is InvalidOperationException || ex is FormatException || ex is OverflowException)) throw;
                throw new InvalidDataException("Invalid recording settings. Open Recording and reset them.",ex);
            }
            if(value==null) throw new InvalidDataException("Missing recording settings. Open Recording to reset them.");
            value.Validate();
            return value;
        }
        internal static RecordingSettings Load(string data)
        {
            string path=Path.Combine(data,"recording.json");
            if(!File.Exists(path)) return new RecordingSettings();
            if(new FileInfo(path).Length>16384) throw new InvalidDataException("Recording settings are too large. Reset them in Recording.");
            return Parse(File.ReadAllText(path));
        }
        internal void Save(string data)
        {
            string json=Serialize();
            Directory.CreateDirectory(data);
            string path=Path.Combine(data,"recording.json"),temp=Path.Combine(data,Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temp,json,new UTF8Encoding(false));
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }
    }
}
