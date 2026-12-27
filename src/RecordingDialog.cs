using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SummoningKey
{
    internal sealed class RecordingDialog : Form
    {
        readonly string data;
        readonly float scale;
        readonly Font heading,body,small;
        readonly Panel[] pages=new Panel[4];
        readonly ActionButton[] tabs=new ActionButton[4];
        readonly ActionButton test,reset,save,cancel;
        readonly Label status,summary,hint;
        readonly ComboBox resolution,encoder,preset,rate,frames,format,order,codec,audioRate,hz,channels,filter,range,space,fit;
        readonly ComboBox profile,cpuTune,nvTune,multipass,lookahead,adaptive,latency;
        readonly NumericUpDown width,height,fps,quality,bitrate,peak,keyframe,volume,buffer,adapter;
        readonly NumericUpDown offset;
        readonly CheckBox sound,cursor,limit,pause,split,analysis;
        readonly TextBox folder;
        readonly string[] encoderIds=RecordingSettings.Encoders.Keys.ToArray();
        static readonly string[] Sizes={"1280 x 720","1920 x 1080","2560 x 1440","3440 x 1440","3840 x 2160","Custom"};
        bool updating,busy;
        internal RecordingSettings Saved {get;private set;}

        int S(int value){return (int)Math.Round(value*scale);}
        Rectangle R(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(w),S(h));}
        Label Caption(Control parent,string text,int x,int y,int w,int h,Font face,Color ink)
        {
            var label=new Label{Text=text,Bounds=R(x,y,w,h),Font=face,ForeColor=ink,UseMnemonic=false,
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            parent.Controls.Add(label);return label;
        }
        ActionButton ButtonAt(Control parent,string text,int x,int y,int w,EventHandler click)
        {
            var button=new ActionButton{Text=text,Font=body,Bounds=R(x,y,w,36),AccessibleName=text};
            button.Click+=click;
            parent.Controls.Add(button);return button;
        }
        ComboBox Pick(Control parent,string title,int x,int y,int w,params string[] values)
        {
            Caption(parent,title,x,y,w,22,small,Theme.Muted);
            var box=new ComboBox{AccessibleName=title,Font=body,FlatStyle=FlatStyle.Flat,BackColor=Theme.Panel,
                ForeColor=Theme.Light,DropDownStyle=ComboBoxStyle.DropDownList,DrawMode=DrawMode.OwnerDrawFixed,
                ItemHeight=S(24),Bounds=R(x,y+25,w,30)};
            box.DrawItem+=Coop.PaintChoice;
            box.Items.AddRange(values);
            if(values.Length!=0) box.SelectedIndex=0;
            parent.Controls.Add(box);return box;
        }
        NumericUpDown Number(Control parent,string title,int x,int y,int w,int min,int max,int increment=1)
        {
            Caption(parent,title,x,y,w,22,small,Theme.Muted);
            var number=new NumericUpDown{AccessibleName=title,Font=body,BackColor=Theme.Panel,ForeColor=Theme.Light,
                BorderStyle=BorderStyle.FixedSingle,Bounds=R(x,y+27,w,28),Minimum=min,Maximum=max,Increment=increment};
            parent.Controls.Add(number);return number;
        }
        CheckBox Toggle(Control parent,string text,int x,int y,int w)
        {
            var box=new CheckBox{Text=text,AccessibleName=text,Font=body,Bounds=R(x,y,w,30)};
            parent.Controls.Add(box);return box;
        }
        internal RecordingDialog(string dataPath,RecordingSettings current,float zoom)
        {
            data=dataPath;scale=zoom;
            heading=Theme.Typeface(23*scale,true);body=Theme.Typeface(15*scale);small=Theme.Typeface(13*scale);
            Text="Summoning Key  /  Recording";Icon=Theme.AppIcon;
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            Font=body;AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;MinimizeBox=MaximizeBox=false;
            BackColor=Theme.Background;ForeColor=Theme.Light;ClientSize=R(0,0,760,592).Size;
            Caption(this,"Recording settings",24,12,240,39,heading,Theme.Light);
            summary=Caption(this,"",272,14,464,35,small,Theme.Accent);
            summary.TextAlign=ContentAlignment.MiddleRight;
            for(int i=0;i<pages.Length;i++)
            {
                int index=i;
                tabs[i]=ButtonAt(this,new[]{"Video","Audio and files","Capture","Advanced"}[i],24+i*180,62,172,delegate{SelectPage(index);});
                pages[i]=new Panel{Bounds=R(24,116,712,332)};
                Controls.Add(pages[i]);
            }
            var video=pages[0];
            resolution=Pick(video,"Resolution",0,0,216,Sizes);
            width=Number(video,"Width",232,0,144,320,7680,2);
            height=Number(video,"Height",392,0,144,180,4320,2);
            fps=Number(video,"Frames per second",552,0,160,15,240);
            encoder=Pick(video,"Encoder",0,72,300,encoderIds.Select(id=>RecordingSettings.Encoders[id]).ToArray());
            preset=Pick(video,"Encoder preset",316,72,185);
            rate=Pick(video,"Rate control",517,72,195,RecordingSettings.Rates);
            quality=Number(video,"Quality  /  lower is better",0,144,216,1,63);
            bitrate=Number(video,"Video bitrate (kbps)",232,144,224,100,500000,500);
            peak=Number(video,"Maximum bitrate (kbps)",472,144,240,100,500000,500);
            keyframe=Number(video,"Keyframes (s)  /  0 = auto",0,216,216,0,10);
            frames=Pick(video,"B-frames",232,216,140,"Auto","0","1","2","3");
            adapter=Number(video,"Graphics adapter  /  0 = primary",388,216,324,0,7);
            hint=Caption(video,"",0,280,712,50,small,Theme.Muted);

            var files=pages[1];
            format=Pick(files,"File format",0,0,200,RecordingSettings.Containers);
            order=Pick(files,"Filename order",216,0,252,"Map ID then date","Date then map ID");
            sound=Toggle(files,"Capture game audio",488,23,224);
            codec=Pick(files,"Audio codec",0,75,136,RecordingSettings.AudioCodecs);
            audioRate=Pick(files,"Bitrate (kbps)",151,75,128,RecordingSettings.AudioRates.Select(b=>b.ToString()).ToArray());
            hz=Pick(files,"Sample rate",294,75,130,"48 kHz","44.1 kHz");
            channels=Pick(files,"Channels",439,75,128,"Stereo","Mono");
            volume=Number(files,"Volume (%)",582,75,130,0,200,5);
            Caption(files,"Recording folder",0,161,712,22,small,Theme.Muted);
            folder=new TextBox{AccessibleName="Recording folder",BackColor=Theme.Panel,ForeColor=Theme.Light,
                BorderStyle=BorderStyle.FixedSingle,Bounds=R(0,190,484,30),MaxLength=200};
            files.Controls.Add(folder);
            ButtonAt(files,"Browse...",498,184,104,delegate{
                using(var picker=new FolderBrowserDialog{Description="Choose where to save solo recordings",SelectedPath=folder.Text})
                    if(picker.ShowDialog(this)==DialogResult.OK) folder.Text=picker.SelectedPath;
            });
            ButtonAt(files,"Open",612,184,100,delegate{
                try
                {
                    string path=Read().Folder;
                    if(!Directory.Exists(path)) throw new DirectoryNotFoundException("The folder will be created on the first recording or test.");
                    Process.Start(new ProcessStartInfo("explorer.exe","\""+path+"\""){UseShellExecute=false});
                }
                catch(Exception ex){Failure(ex);}
            });
            Caption(files,"MKV is recommended for recovery. MP4 uses fragmented output and AAC. Opus requires MKV and 48 kHz.\nOnly WaW audio is captured. Turning it off leaves a silent track.",0,238,712,78,small,Theme.Muted);

            var capture=pages[2];
            filter=Pick(capture,"Scaling filter",0,0,164,RecordingSettings.Filters);
            fit=Pick(capture,"Aspect ratio",180,0,182,"Fit with bars","Stretch to fill");
            space=Pick(capture,"Color space",378,0,159,"Rec. 709","Rec. 601");
            range=Pick(capture,"Color range",553,0,159,"Limited","Full");
            cursor=Toggle(capture,"Include mouse cursor",0,85,300);
            limit=Toggle(capture,"Limit capture to recording FPS",352,85,360);
            pause=Toggle(capture,"Pause with the solo game",0,137,340);
            split=Toggle(capture,"New file on level restart",352,137,360);
            buffer=Number(capture,"Pause buffer (ms)",0,200,195,0,500,10);
            Caption(capture,"150 ms helps exclude menu frames. Higher values use more GPU memory. Zero disables the capture delay.",218,192,494,76,small,Theme.Muted);
            Caption(capture,"Capture starts with gameplay. With splitting off, reloads pause the same file until play resumes. Closing WaW always finishes the recording.",0,270,712,59,small,Theme.Muted);
            var advanced=pages[3];
            profile=Pick(advanced,"H.264 profile",0,0,204,RecordingSettings.Profiles);
            offset=Number(advanced,"Audio sync offset (ms)",220,0,220,-1000,1000,10);
            analysis=Toggle(advanced,"AMD pre-analysis",460,23,250);
            nvTune=Pick(advanced,"NVENC tuning",0,74,204,RecordingSettings.NvTunes);
            multipass=Pick(advanced,"NVENC multipass",220,74,220,RecordingSettings.Passes);
            lookahead=Pick(advanced,"NVENC look-ahead",456,74,256,RecordingSettings.Switches);
            adaptive=Pick(advanced,"NVENC adaptive quantization",0,148,244,RecordingSettings.Switches);
            latency=Pick(advanced,"Quick Sync latency",260,148,196,RecordingSettings.Latencies);
            cpuTune=Pick(advanced,"x264 tuning",472,148,240,RecordingSettings.CpuTunes);
            Caption(advanced,"Only options for your selected encoder apply. Automatic chooses the encoder at runtime and uses its matching options. Leave settings on Auto if unsure.\n\nPositive sync offsets delay game audio. Pre-analysis and multiple passes can increase GPU load.",0,214,712,116,small,Theme.Muted);
            status=Caption(this,"",24,452,712,58,small,Theme.Muted);
            reset=ButtonAt(this,"Reset defaults",24,530,148,delegate{LoadValues(new RecordingSettings());});
            test=ButtonAt(this,"Test clip",184,530,123,delegate{TestClip();});
            cancel=ButtonAt(this,"Cancel",483,530,115,delegate{DialogResult=DialogResult.Cancel;});
            save=ButtonAt(this,"Save",610,530,126,delegate{
                try
                {
                    var value=Read();
                    value.Save(data);
                    Saved=value;DialogResult=DialogResult.OK;
                }
                catch(Exception ex){Failure(ex);}
            });
            save.Chosen=true;AcceptButton=save;CancelButton=cancel;
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy && e.CloseReason==CloseReason.UserClosing) e.Cancel=true;};
            resolution.SelectedIndexChanged+=delegate{
                if(updating || resolution.Text=="Custom") return;
                string[] parts=resolution.Text.Split('x');
                updating=true;
                width.Value=Int32.Parse(parts[0]);height.Value=Int32.Parse(parts[1]);
                updating=false;UpdateFields();
            };
            encoder.SelectedIndexChanged+=delegate{
                if(updating) return;
                LoadPresets(RecordingSettings.DefaultPreset(EncoderId));
                UpdateFields();
            };
            foreach(var n in new[]{width,height,fps,bitrate}) n.ValueChanged+=delegate{UpdateFields();};
            foreach(var box in new[]{rate,format,codec,audioRate}) box.SelectedIndexChanged+=delegate{UpdateFields();};
            sound.CheckedChanged+=delegate{UpdateFields();};
            LoadValues(current??new RecordingSettings());
            if(current==null) Message("Saved settings are invalid. Review these defaults and save to replace them.",true);
            SelectPage(0);
        }
        string EncoderId {get{return encoderIds[encoder.SelectedIndex];}}
        void SelectPage(int index)
        {
            for(int i=0;i<tabs.Length;i++)
            {
                pages[i].Visible=tabs[i].Chosen=i==index;
                tabs[i].Invalidate();
            }
        }
        void LoadPresets(string selected)
        {
            preset.Items.Clear();
            preset.Items.AddRange(RecordingSettings.Presets(EncoderId));
            preset.SelectedItem=selected;
        }
        void LoadValues(RecordingSettings s)
        {
            updating=true;
            width.Value=s.Width;height.Value=s.Height;fps.Value=s.Fps;
            encoder.SelectedIndex=Array.IndexOf(encoderIds,s.Encoder);
            LoadPresets(s.Preset);
            rate.SelectedItem=s.Rate;quality.Maximum=s.Encoder.Contains("av1")?63:51;
            quality.Value=s.Quality;bitrate.Value=s.Bitrate;peak.Value=s.MaxBitrate;
            keyframe.Value=s.Keyframe;frames.SelectedIndex=s.BFrames+1;adapter.Value=s.Adapter;
            format.SelectedItem=s.Container;order.SelectedIndex=s.DateFirst?1:0;folder.Text=s.Folder;
            sound.Checked=s.CaptureAudio;codec.SelectedItem=s.AudioCodec;audioRate.SelectedItem=s.AudioBitrate.ToString();
            hz.SelectedIndex=s.SampleRate==48000?0:1;channels.SelectedIndex=s.Channels==2?0:1;volume.Value=s.Volume;
            filter.SelectedItem=s.Filter;fit.SelectedIndex=s.Stretch?1:0;space.SelectedIndex=s.Rec601?1:0;range.SelectedIndex=s.FullRange?1:0;
            cursor.Checked=s.Cursor;limit.Checked=s.LimitCapture;pause.Checked=s.PauseMenus;split.Checked=s.SplitRestarts;
            buffer.Value=s.BufferMs;
            profile.SelectedItem=s.Profile;offset.Value=s.AudioOffset;analysis.Checked=s.PreAnalysis;
            nvTune.SelectedItem=s.NvTune;multipass.SelectedItem=s.Multipass;lookahead.SelectedItem=s.Lookahead;
            adaptive.SelectedItem=s.Adaptive;latency.SelectedItem=s.Latency;cpuTune.SelectedItem=s.CpuTune;
            updating=false;UpdateFields();
            Message("Applies to your next solo launch. Test clip writes a two-second color card to the selected folder, without recording your screen or microphone.",false);
        }
        void UpdateFields()
        {
            if(updating) return;
            updating=true;
            string size=width.Value+" x "+height.Value;
            resolution.SelectedItem=Sizes.Contains(size)?size:"Custom";
            string id=EncoderId;
            bool auto=id==RecordingSettings.Auto;
            profile.Enabled=auto || RecordingSettings.H264(id);
            offset.Enabled=sound.Checked;
            analysis.Enabled=auto || id.EndsWith("_amf");
            nvTune.Enabled=multipass.Enabled=lookahead.Enabled=adaptive.Enabled=auto || id.StartsWith("obs_nvenc");
            latency.Enabled=auto || id.StartsWith("obs_qsv");
            cpuTune.Enabled=auto || id=="obs_x264";
            quality.Maximum=id.Contains("av1")?63:51;
            bool vbr=rate.Text=="VBR";
            quality.Enabled=rate.Text=="Quality" || (vbr && id=="obs_x264");
            bitrate.Enabled=rate.Text!="Quality";
            peak.Enabled=vbr && RecordingSettings.PeakControl(id);
            frames.Enabled=id!="h265_texture_amf";
            if(format.Text=="MP4") codec.SelectedItem="AAC";
            if(codec.Text=="Opus") hz.SelectedIndex=0;
            codec.Enabled=sound.Checked && format.Text=="MKV";
            hz.Enabled=sound.Checked && codec.Text=="AAC";
            audioRate.Enabled=channels.Enabled=volume.Enabled=sound.Checked;
            string tip=id==RecordingSettings.Auto?"Auto prefers hardware AV1, then H.264, then CPU x264.":
                id.StartsWith("obs_nvenc")?"P1 is fastest. P7 prioritizes quality.":
                id.StartsWith("obs_qsv")?"TU1 prioritizes quality. TU7 is fastest.":
                id=="obs_x264"?"Veryfast is a good starting point for CPU encoding.":"Speed reduces GPU work. Quality prioritizes detail.";
            hint.Text=tip+"\n"+(rate.Text=="Quality"?"Quality uses CQP on GPUs or CRF on CPU. Try 18-23; smaller values produce larger files.":
                vbr?(id=="obs_x264"?"x264 VBR uses the video bitrate as a cap and quality as a CRF target.":
                peak.Enabled?"VBR varies around the target up to the maximum.":"VBR uses a target bitrate with an encoder-managed peak."):
                "CBR targets about "+((bitrate.Value+RecordingSettings.AudioRates[audioRate.SelectedIndex])*0.00045m).ToString("0.0")+
                " GB per hour including audio, before container overhead.");
            summary.Text=size+"  /  "+fps.Value+" fps  /  "+format.Text+"  /  "+(sound.Checked?codec.Text:"Muted");
            updating=false;
        }
        RecordingSettings Read()
        {
            var s=new RecordingSettings{
                Width=(int)width.Value,Height=(int)height.Value,Fps=(int)fps.Value,Encoder=EncoderId,Preset=preset.Text,
                Rate=rate.Text,Quality=(int)quality.Value,Bitrate=(int)bitrate.Value,MaxBitrate=(int)peak.Value,
                BFrames=frames.SelectedIndex-1,Keyframe=(int)keyframe.Value,Adapter=(int)adapter.Value,
                Container=format.Text,DateFirst=order.SelectedIndex==1,Folder=folder.Text.Trim(),
                CaptureAudio=sound.Checked,AudioCodec=codec.Text,AudioBitrate=RecordingSettings.AudioRates[audioRate.SelectedIndex],
                SampleRate=hz.SelectedIndex==0?48000:44100,Channels=channels.SelectedIndex==0?2:1,Volume=(int)volume.Value,
                Filter=filter.Text,Stretch=fit.SelectedIndex==1,Rec601=space.SelectedIndex==1,FullRange=range.SelectedIndex==1,
                Cursor=cursor.Checked,LimitCapture=limit.Checked,PauseMenus=pause.Checked,SplitRestarts=split.Checked,BufferMs=(int)buffer.Value,
                Profile=profile.Text,AudioOffset=(int)offset.Value,PreAnalysis=analysis.Checked,NvTune=nvTune.Text,
                Multipass=multipass.Text,Lookahead=lookahead.Text,Adaptive=adaptive.Text,Latency=latency.Text,CpuTune=cpuTune.Text
            };
            s.Validate();
            return s;
        }
        void Message(string text,bool error)
        {
            status.Text=text;status.ForeColor=error?Theme.Error:Theme.Muted;
        }
        void Failure(Exception ex)
        {
            if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException ||
                ex is ArgumentException || ex is InvalidOperationException || ex is Win32Exception || ex is NotSupportedException))
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
            Message(ex.Message,true);
        }
        async void TestClip()
        {
            if(busy) return;
            try
            {
                var settings=Read();
                busy=true;
                foreach(var page in pages) page.Enabled=false;
                save.Enabled=reset.Enabled=test.Enabled=cancel.Enabled=false;
                Message("Testing your settings with OBS Studio...",false);
                string result=await Task.Run(()=>SoloRecording.Test(settings));
                if(!IsDisposed){Message(result+". See Audio and files > Open.",false);status.ForeColor=Theme.Good;}
            }
            catch(Exception ex){if(!IsDisposed) Failure(ex);}
            finally
            {
                busy=false;
                if(!IsDisposed)
                {
                    foreach(var page in pages) page.Enabled=true;
                    save.Enabled=reset.Enabled=test.Enabled=cancel.Enabled=true;
                }
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){heading.Dispose();body.Dispose();small.Dispose();}
            base.Dispose(disposing);
        }
    }
}
