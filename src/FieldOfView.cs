using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SummoningKey
{
    internal sealed class ModFov
    {
        // T4M multiplies the scripted camera by cg_fov_user / 65.
        internal static string UserValue(int fov,int spawnFov)
        {
            return (fov*65.0/spawnFov).ToString("0.######",CultureInfo.InvariantCulture);
        }

        // T4M interpolates from 65 to 120 and fades the offset out as the sights come up.
        // Match camera.gsc's -4.5 forward and -1 vertical at 110 degrees.
        internal static string Arguments(int fov,int spawnFov)
        {
            string args=" +set cg_fov_user "+UserValue(fov,spawnFov);
            if(fov==FieldOfView.Min) return args;
            return args+" +set cg_fov_default 65 +set cg_fovCompMax 120"+
                " +set cg_gun_fovcomp_x -5.5 +set cg_gun_fovcomp_y 0 +set cg_gun_fovcomp_z -1.222222"+
                " +set cg_fovComp_fovscale 0 +set cg_fovComp_enable 1";
        }

        internal static int Detect(string script)
        {
            string code=Regex.Replace(script,@"//[^\r\n]*|/\*.*?\*/","",RegexOptions.Singleline);
            foreach(string name in new[]{"onPlayerSpawned","onPlayerConnect_clientDvars"})
            {
                var method=Regex.Match(code,@"(?im)^[ \t]*"+name+@"\s*\(\s*\)\s*\{");
                if(!method.Success) continue;
                int start=method.Index+method.Length;
                string body=code.Substring(start,Math.Min(4096,code.Length-start));
                var next=Regex.Match(body,@"(?m)^\}");
                if(next.Success) body=body.Substring(0,next.Index);
                var value=Regex.Match(body,@"(?i)""cg_fov""\s*,\s*""?(\d{2,3})(?![\d.])");
                if(!value.Success) continue;
                int angle=Int32.Parse(value.Groups[1].Value,CultureInfo.InvariantCulture);
                if(angle>=50 && angle<=120) return angle;
            }
            return 0;
        }

        static readonly Regex Setting=new Regex(@"(?im)^seta[ \t]+(cg_fov_user|cg_fov_default|cg_fovComp_enable|cg_fovComp_fovscale)[ \t]+""([0-9.]+)""");
        static readonly Encoding Bytes=Encoding.GetEncoding(28591);
        readonly string path;
        readonly Dictionary<string,string> previous=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,double> requested=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);

        internal ModFov(string home,int fov,int spawnFov)
        {
            string profiles=Path.Combine(home,"players","profiles");
            string active=Path.Combine(profiles,"active.txt");
            if(!File.Exists(active)) return;
            string profile=File.ReadAllText(active).Trim();
            if(profile.Length==0 || profile=="." || profile==".." || profile.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new InvalidDataException("Cannot identify the active WaW profile.");
            path=Path.Combine(profiles,profile,"config.cfg");
            if(!File.Exists(path)) return;
            previous["cg_fov_user"]="65";
            requested["cg_fov_user"]=Double.Parse(UserValue(fov,spawnFov),CultureInfo.InvariantCulture);
            if(fov>FieldOfView.Min)
            {
                previous["cg_fov_default"]="65";
                previous["cg_fovComp_enable"]=previous["cg_fovComp_fovscale"]="0";
                requested["cg_fov_default"]=65;
                requested["cg_fovComp_enable"]=1;
                requested["cg_fovComp_fovscale"]=0;
            }
            foreach(Match match in Setting.Matches(File.ReadAllText(path,Bytes)))
                previous[match.Groups[1].Value]=match.Groups[2].Value;
        }

        internal void Restore()
        {
            if(requested.Count==0 || !File.Exists(path)) return;
            // Preserve other settings and do not undo a manual FOV change during play.
            string text=Bytes.GetString(File.ReadAllBytes(path));
            string restored=Setting.Replace(text,delegate(Match match){
                string key=match.Groups[1].Value;
                Group value=match.Groups[2];
                double saved,expected;
                if(!requested.TryGetValue(key,out expected) || value.Value==previous[key] ||
                   !Double.TryParse(value.Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out saved) ||
                   Math.Abs(saved-expected)>0.001) return match.Value;
                int offset=value.Index-match.Index;
                return match.Value.Remove(offset,value.Length).Insert(offset,previous[key]);
            });
            if(restored==text) return;
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllBytes(temp,Bytes.GetBytes(restored));
                File.Replace(temp,path,null);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }
    }

    internal static class FieldOfView
    {
        internal const int Min=65, Max=120, Default=110;
        internal const string Mod="deadair_camera";
        const string OriginalCameraHash="051F11F909F116824906BEDE2DD5D9068F4F718D7D8534E339C68DCD51A751E1";
        const string DerRieseWeaponsHash="97F69C08FB53E27154E1A835DD47A59BB8A2E5F3E2B2CFECFFE5132D483C087C";
        const string SharedWeaponsHash="611B40E7951C5C9DE9F1388CF3299995BCB621145DAF643242228FE89AC54629";

        internal static int Read(string file)
        {
            if(!File.Exists(file)) return Default;
            int n;
            if(!Int32.TryParse(File.ReadAllText(file).Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out n) ||
               n<Min || n>Max) throw new InvalidDataException("Invalid field of view. Choose a value from 65 to 120.");
            return n;
        }

        internal static void Save(string file,int value)
        {
            if(value<Min || value>Max) throw new ArgumentOutOfRangeException("value");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file,value.ToString(CultureInfo.InvariantCulture));
        }

        internal static void EnsureCamera(string root,string mapId)
        {
            string dir=Path.Combine(root,Mod);
            Directory.CreateDirectory(dir);
            EnsureFile(dir,"mod.ff","camera.ff");
            // Nacht uses only base game weapons. Don't carry another map's overrides into it.
            EnsureFile(dir,"camera_weapons.iwd",mapId=="nazi_zombie_prototype"?null:mapId+".iwd");
        }

        internal static byte[] Resource(string resource)
        {
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using(var buffer=new MemoryStream())
            {
                if(input==null) throw new InvalidDataException("Missing "+Application.ProductName+" resource: "+resource);
                input.CopyTo(buffer);
                return buffer.ToArray();
            }
        }

        static bool KnownFile(string name,byte[] current)
        {
            string hash;
            using(var sha=SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(current)).Replace("-","");
            if(name=="mod.ff") return hash==OriginalCameraHash;
            if(hash==DerRieseWeaponsHash || hash==SharedWeaponsHash) return true;
            return Assembly.GetExecutingAssembly().GetManifestResourceNames()
                .Any(r=>r.EndsWith(".iwd",StringComparison.Ordinal) && current.SequenceEqual(Resource(r)));
        }

        static void EnsureFile(string dir,string name,string resource)
        {
            string path=Path.Combine(dir,name);
            var data=resource==null?null:Resource(resource);
            bool upgrade=File.Exists(path);
            if(upgrade)
            {
                var current=File.ReadAllBytes(path);
                if(data!=null && current.SequenceEqual(data)) return;
                if(!KnownFile(name,current))
                    throw new InvalidDataException("The deadair_camera mod folder contains a different "+name+". Back it up outside mods and try again.");
            }
            if(data==null)
            {
                if(upgrade) File.Delete(path);
                return;
            }
            string temp=Path.Combine(dir,Path.GetRandomFileName());
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) stream.Write(data,0,data.Length);
                if(upgrade) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }
    }

    internal sealed class FovSlider : Control
    {
        int value=FieldOfView.Default;
        internal event EventHandler Changed;
        internal int Value
        {
            get {return value;}
            set
            {
                int n=Math.Min(FieldOfView.Max,Math.Max(FieldOfView.Min,value));
                if(n==this.value) return;
                this.value=n;
                AccessibleDescription=n+" degrees";
                Invalidate();
                if(Changed!=null) Changed(this,EventArgs.Empty);
            }
        }
        public FovSlider()
        {
            DoubleBuffered=true;
            SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
            TabStop=true;
            AccessibleName="Solo field of view";
            AccessibleRole=AccessibleRole.Slider;
            Cursor=Cursors.Hand;
            BackColor=Theme.Background;
        }
        int MarginX {get{return Math.Max(8,Height/3);}}
        void SetPosition(int x)
        {
            Value=FieldOfView.Min+(int)Math.Round((double)(x-MarginX)*(FieldOfView.Max-FieldOfView.Min)/Math.Max(1,Width-2*MarginX));
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left) {Focus();Capture=true;SetPosition(e.X);}
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(Capture && e.Button==MouseButtons.Left) SetPosition(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left) Capture=false;
            base.OnMouseUp(e);
        }
        protected override bool IsInputKey(Keys key)
        {
            return key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down ||
                key==Keys.Home || key==Keys.End || base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch(e.KeyCode)
            {
                case Keys.Left:case Keys.Down: Value--;break;
                case Keys.Right:case Keys.Up: Value++;break;
                case Keys.Home: Value=FieldOfView.Min;break;
                case Keys.End: Value=FieldOfView.Max;break;
                default: base.OnKeyDown(e);return;
            }
            e.Handled=true;
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){PaintSlider(e.Graphics);}
        internal void PaintSlider(Graphics g)
        {
            g.Clear(BackColor);
            int w=Width-2*MarginX,y=Height/2,r=Math.Max(5,Height/4);
            int x=MarginX+(int)Math.Round((double)w*(Value-FieldOfView.Min)/(FieldOfView.Max-FieldOfView.Min));
            Theme.Fill(g,Theme.Line,new Rectangle(MarginX,y-2,w,4));
            Theme.Fill(g,Theme.Accent,new Rectangle(MarginX,y-2,x-MarginX,4));
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(Theme.Accent)) g.FillEllipse(brush,x-r,y-r,2*r,2*r);
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle,Theme.Light,BackColor);
        }
    }
}
