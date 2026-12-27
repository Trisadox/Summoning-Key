using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Summoning Key")]
[assembly: AssemblyProduct("Summoning Key")]
[assembly: AssemblyDescription("World at War Zombies map manager")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace SummoningKey
{
    internal static class Theme
    {
        internal static readonly Icon AppIcon=LoadIcon();
        static Icon LoadIcon()
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("SummoningKey.ico"))
                return new Icon(stream,32,32);
        }

        internal static readonly Color Background=Color.FromArgb(18,21,25), Panel=Color.FromArgb(25,29,34),
            Line=Color.FromArgb(52,58,65), Light=Color.FromArgb(243,243,239), Muted=Color.FromArgb(161,172,184),
            Accent=Color.FromArgb(255,181,86), Good=Color.FromArgb(108,220,169), Error=Color.FromArgb(255,142,119);
        internal static Font Typeface(float pixels,bool bold=false,string name="Segoe UI")
        {
            return new Font(name,pixels,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        internal static void Write(Graphics g,string text,Font font,Color color,Rectangle r,bool wrap=false)
        {
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis;
            flags |= wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g,text,font,r,color,flags);
        }
        internal static void Fill(Graphics g,Color c,Rectangle r)
        { using(var brush=new SolidBrush(c)) g.FillRectangle(brush,r); }
        internal static void Edge(Graphics g,Color c,Rectangle r)
        { using(var pen=new Pen(c)) g.DrawRectangle(pen,r.X,r.Y,r.Width-1,r.Height-1); }
        internal static void Cover(Graphics g,Image image,Rectangle r)
        {
            float scale=Math.Max((float)r.Width/image.Width,(float)r.Height/image.Height);
            float w=r.Width/scale,h=r.Height/scale;
            g.DrawImage(image,r,(image.Width-w)/2,(image.Height-h)/2,w,h,GraphicsUnit.Pixel);
        }
    }

    internal sealed class ActionButton : Button
    {
        internal bool Primary, Chosen;
        bool over;
        public ActionButton()
        {
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;
            UseVisualStyleBackColor=false;
            DoubleBuffered=true;
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            PaintButton(e.Graphics);
        }
        internal void PaintButton(Graphics g)
        {
            bool hover=Enabled && over;
            Color background=Primary && Enabled ? (hover?Color.FromArgb(255,201,128):Theme.Accent) :
                Chosen?Color.FromArgb(61,48,34):hover?Color.FromArgb(49,56,63):Theme.Panel;
            Color fg=!Enabled?Theme.Muted:Primary?Theme.Background:Chosen?Theme.Accent:Theme.Light;
            g.Clear(background);
            Theme.Edge(g,Chosen||hover||Primary && Enabled?Theme.Accent:Theme.Line,ClientRectangle);
            var bounds=ClientRectangle;
            if (Primary)
            {
                int x=Width/2-TextRenderer.MeasureText(Text,Font).Width/2-10,y=Height/2;
                using (var b=new SolidBrush(fg))
                    g.FillPolygon(b,new[]{new Point(x,y-7),new Point(x,y+7),new Point(x+11,y)});
                bounds.X+=10;
            }
            TextRenderer.DrawText(g,Text,Font,bounds,fg,TextFormatFlags.HorizontalCenter|
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),fg,background);
        }
    }

    internal sealed class Manager : Form
    {
        readonly Library library;
        readonly Bitmap emblem;
        readonly Dictionary<string,Image[]> art=new Dictionary<string,Image[]>();
        string artworkGame;
        internal readonly Gallery Banner;
        readonly List<Font> fonts=new List<Font>();
        internal readonly TextBox Search=new TextBox();
        internal readonly ListBox List=new ListBox();
        internal readonly FovSlider Fov=new FovSlider();
        internal readonly ActionButton[] Filters=new ActionButton[3];
        readonly ToolTip tips=new ToolTip();
        readonly ContextMenuStrip locations=new ContextMenuStrip();
        readonly Timer timer=new Timer {Interval=4800};
        readonly Timer launchTimer=new Timer {Interval=200};
        readonly Timer saveTimer=new Timer {Interval=300};
        readonly Timer rescan=new Timer {Interval=1400};
        readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
        readonly System.Threading.CancellationTokenSource closing=new System.Threading.CancellationTokenSource();
        readonly ActionButton refresh,settings,folder,copy,menu,play,folders,coop,details,discord,browse,recording;
        readonly string discordFile;
        readonly CheckBox record;
        readonly string recordFile;
        RecordingSettings options;
        string recordingStatus="";
        bool recordingError;
        readonly long opened=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        readonly Dictionary<string,string> covers=new Dictionary<string,string>();
        PublicArtwork publicArtwork;
        string discordId="";
        DiscordPresence presence;
        bool syncing,pendingSync,preparing;
        int scanRetries;
        DateTime lastIndex;
        Font small,normal,strong,kicker,mono,headline,logo,large,faceTitle;
        float scale;
        int filter;
        string status="";
        bool failed;
        GameSession session;
        int S(float n){return (int)Math.Round(n*scale);}
        Rectangle R(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(w),S(h));}
        int W {get{return (int)(ClientSize.Width/scale);}}
        const int CreditHeight=26;
        int H {get{return (int)(ClientSize.Height/scale)-CreditHeight;}}
        Entry Selected {get{return List.SelectedItem as Entry;}}
        Font Face(int px,bool bold=false,string family="Segoe UI")
        {
            Font f=Theme.Typeface(px*scale,bold,family);
            fonts.Add(f);return f;
        }
        ActionButton Add(string title,EventHandler action,bool primary=false)
        {
            var b=new ActionButton {Text=title,Primary=primary,Font=primary?large:strong,AccessibleName=title};
            b.Click+=action;
            Controls.Add(b);
            return b;
        }
        internal Manager(Library lib)
        {
            library=lib;
            discordFile=Path.Combine(lib.Data,"discord-app-id.txt");
            Text=Application.ProductName+"  /  World at War Zombies";
            BackColor=Theme.Background;
            ForeColor=Theme.Light;
            DoubleBuffered=true;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterScreen;
            KeyPreview=true;
            var area=Screen.PrimaryScreen.WorkingArea;
            using (var g=CreateGraphics())
                scale=Math.Max(.75f,Math.Min(g.DpiX/96f,Math.Min((area.Width-42)/960f,(area.Height-64)/(650f+CreditHeight))));
            MinimumSize=SizeFromClientSize(new Size(S(960),S(650+CreditHeight)));
            ClientSize=new Size(Math.Min(S(1152),area.Width-32),Math.Min(S(790+CreditHeight),area.Height-56));
            Icon=Theme.AppIcon;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("SummoningKey.png"))
            using(var image=Image.FromStream(stream)) emblem=new Bitmap(image);
            string loadWarning=null;
            string gallery=lib.GalleryPath;
            foreach(string asset in new[]{"backrooms","prototype","asylum","sumpf","factory","custom","kino"})
            {
                try
                {
                    var images=Gallery.LoadPictures(gallery,asset);
                    if(images.Length>0){art.Add(asset,images);continue;}
                }
                catch(InvalidDataException ex){loadWarning=ex.Message;}
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream((asset=="kino"?"custom":asset)+".jpg"))
                using(var image=Image.FromStream(stream))
                    art.Add(asset,new Image[]{new Bitmap(image)});
            }
            small=Face(13);normal=Face(15);strong=Face(14,true);kicker=Face(12,true);
            mono=Face(14,false,"Consolas");headline=Face(36,true);logo=Face(24,true);large=Face(16,true);faceTitle=Face(20,true);
            Banner=new Gallery(scale,headline,kicker);
            Controls.Add(Banner);
            tips.SetToolTip(Banner,"Click to enlarge. Use the arrows to browse images, Esc to close.");
            Search.AccessibleName="Search installed maps";
            Search.BorderStyle=BorderStyle.None;
            Search.BackColor=Theme.Background;Search.ForeColor=Theme.Light;Search.Font=normal;
            Search.TextChanged+=delegate{FilterMaps();};
            Search.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Down || e.KeyCode==Keys.Enter) {List.Focus();e.SuppressKeyPress=true;}
                if (e.KeyCode==Keys.Escape) {Search.Clear();e.SuppressKeyPress=true;}
            };
            Controls.Add(Search);
            for (int i=0;i<3;i++)
            {
                int index=i;
                Filters[i]=Add(new[]{"All","Community","Originals"}[i],delegate{filter=index;FilterMaps();});
            }
            List.IntegralHeight=false;List.BorderStyle=BorderStyle.None;
            List.DrawMode=DrawMode.OwnerDrawFixed;List.ItemHeight=S(73);
            List.BackColor=Theme.Panel;List.ForeColor=Theme.Light;
            List.AccessibleName="Installed Zombies maps";List.DisplayMember="Title";
            List.DrawItem+=DrawRow;
            List.SelectedIndexChanged+=delegate{UpdateSelection();};
            List.DoubleClick+=delegate{if (List.IndexFromPoint(List.PointToClient(Cursor.Position))>=0) Launch(PlayMode.Solo);};
            List.KeyDown+=delegate(object s,KeyEventArgs e) {
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Launch(PlayMode.Solo);}
            };
            Controls.Add(List);
            Controls.Add(Fov);
            try {Fov.Value=FieldOfView.Read(library.FovPath);}
            catch(Exception ex)
            {
                if(!(ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)) throw;
                loadWarning="Using 110 degrees. "+ex.Message;
            }
            Fov.Changed+=delegate{saveTimer.Stop();saveTimer.Start();Invalidate();};
            saveTimer.Tick+=delegate{SaveFov();};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(e.CloseReason==CloseReason.UserClosing && (preparing || (session!=null && session.PerkModels>0)))
                {
                    e.Cancel=true;
                    Notice("Close WaW first so Summoning Key can restore the original map files.",true);
                    return;
                }
                if(saveTimer.Enabled) SaveFov();
            };
            tips.SetToolTip(Fov,"Solo FOV: drag or use the arrow keys. Home = 65, End = 120. Applies on the next launch.");
            refresh=Add("Refresh",delegate{Reload(true);});
            browse=Add("Browse maps",delegate{BrowseMaps();});
            tips.SetToolTip(browse,"Search online map releases and world records (Ctrl+B).");
            recordFile=Path.Combine(lib.Data,"record-solo.txt");
            try {options=RecordingSettings.Load(lib.Data);}
            catch(Exception ex)
            {
                if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException ||
                    ex is ArgumentException || ex is NotSupportedException)) throw;
                loadWarning="Open Recording to repair your settings: "+ex.Message;
            }
            record=new CheckBox{Text="Record solo",AccessibleName="Record solo with OBS Studio",Font=strong,
                ForeColor=Theme.Light,BackColor=Theme.Panel,Checked=File.Exists(recordFile)};
            record.Click+=delegate{
                try
                {
                    if(record.Checked)
                    {
                        ObsStudio.CheckInstall();
                        if(options==null) throw new InvalidOperationException("Open Recording and save valid settings first.");
                        Directory.CreateDirectory(lib.Data);
                        Directory.CreateDirectory(options.Folder);
                        File.WriteAllText(recordFile,"on");
                    }
                    else File.Delete(recordFile);
                    recordingStatus="";recordingError=false;
                    Notice(record.Checked?"OBS  /  "+options.Summary(options.Encoder):"Solo recording off.",false);
                }
                catch(Exception ex)
                {
                    if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)) throw;
                    record.Checked=File.Exists(recordFile);
                    Problem(ex.Message);
                }
            };
            Controls.Add(record);
            tips.SetToolTip(record,"Enable OBS Studio recording for Play solo. Use Recording to choose your settings.");
            recording=Add("Recording",delegate{
                using(var dialog=new RecordingDialog(library.Data,options,scale))
                {
                    if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                    options=dialog.Saved;
                    recordingStatus="";recordingError=false;
                    Notice("Recording settings saved  /  "+options.Summary(options.Encoder),false);
                }
            });
            tips.SetToolTip(recording,"Choose an encoder, video quality, audio, folder and pause behavior, or save a test clip.");
            discord=Add("Discord",delegate{DiscordSetup();});
            tips.SetToolTip(discord,"Configure Discord Rich Presence");
            settings=Add("Game folder",delegate{ChooseGame();});
            folders=Add("Map folders",delegate{LocationsMenu().Show(folders,0,folders.Height);});
            folder=Add("Open folder",delegate{if(Selected!=null) OpenFolder(Selected.Folder);});
            details=Add("Map details",delegate{EditRelease();});
            tips.SetToolTip(details,"View the release, choose a UGX match or adjust this map's base FOV.");
            copy=Add("Copy command",delegate{CopyMap();});
            menu=Add("Open menu",delegate{Launch(PlayMode.Menu);});
            coop=Add("Co-op",delegate{ShowCoop();});
            play=Add("Play solo",delegate{Launch(PlayMode.Solo);},true);
            tips.SetToolTip(play,"Launch the selected map in Steam's World at War client.");
            tips.SetToolTip(coop,"Play with friends over a local or virtual LAN using offline WaW profiles.");
            tips.SetToolTip(menu,"Load the selected mod's menu without starting a match.");
            tips.SetToolTip(refresh,"Scan both mod folders and original game maps (F5).");
            tips.SetToolTip(copy,"Copy the selected map command for the World at War console.");
            tips.SetToolTip(folders,"Open a mod location or review scan warnings.");
            timer.Tick+=delegate{timer.Stop();status="";Invalidate();};
            launchTimer.Tick+=delegate{CheckGame();};
            Resize+=delegate{Arrange();};
            KeyDown+=delegate(object s,KeyEventArgs e){
                if(e.KeyCode==Keys.F5){Reload(true);e.SuppressKeyPress=true;}
                if(e.Control && e.KeyCode==Keys.B){BrowseMaps();e.SuppressKeyPress=true;}
                if(e.Control && e.KeyCode==Keys.F){Search.Focus();Search.SelectAll();e.SuppressKeyPress=true;}
            };
            rescan.Tick+=delegate{
                if(session!=null || (!Enabled && !OwnedForms.OfType<MapBrowser>().Any()) || GameRunning()) return;
                rescan.Stop();
                var before=new HashSet<string>(library.Maps.Where(m=>m.Issue==null).Select(m=>m.Folder+"\\"+m.Id),StringComparer.OrdinalIgnoreCase);
                Reload(false);
                if(library.ScanIncomplete && scanRetries++<3) rescan.Start();
                var added=library.Maps.Where(m=>!m.Stock && m.Issue==null && !before.Contains(m.Folder+"\\"+m.Id)).ToArray();
                if(added.Length==1)
                {
                    if(List.Items.Contains(added[0])) List.SelectedItem=added[0];
                    Notice("Installed  /  "+added[0].Title,false);
                }
                else if(added.Length>1) Notice("Installed "+added.Length+" maps.",false);
            };
            Shown+=delegate{RemoveCamera();RecoverPerks();OfferBundle();List.Focus();WatchFolders();StartDiscord();SyncReleases(false);};
            Reload(false);
            if(loadWarning!=null) Notice(loadWarning,true);
        }
        internal DiscordPresence.Activity CurrentActivity()
        {
            var map=session==null?Selected:session.Map;
            string cover=null;
            if(map!=null && map.ReleaseInfo!=null && map.ReleaseInfo.Source==Listing.Zm)
                covers.TryGetValue(map.ReleaseInfo.ArtKey,out cover);
            if(cover==null && map!=null && map.Topic!=null) covers.TryGetValue(map.Topic.Key,out cover);
            if(map!=null)
            {
                if(publicArtwork==null)
                {
                    try {publicArtwork=new PublicArtwork(library.Listings??MapIndex.Load(library));}
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)) throw;
                        publicArtwork=new PublicArtwork(Enumerable.Empty<Listing>());
                        Notice("Cannot read Discord map artwork: "+ex.Message,true);
                    }
                }
                cover=publicArtwork.Resolve(map,cover);
            }
            return DiscordPresence.Describe(map,session==null?(PlayMode?)null:session.Mode,
                session!=null && session.WaitingForSteam,session==null?opened:session.Started,cover);
        }
        void StartDiscord()
        {
            try
            {
                string id=File.Exists(discordFile)?File.ReadAllText(discordFile).Trim():"";
                if(id.Length>0 && !DiscordPresence.ValidId(id))
                    throw new InvalidDataException("Check the Application ID under Discord.");
                SetDiscord(id);
            }
            catch(Exception ex)
            {
                if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)) throw;
                Notice("Discord is off. "+ex.Message,true);
            }
        }
        void SetDiscord(string id)
        {
            if(presence!=null) presence.Dispose();
            discordId=id;
            presence=id.Length==0?null:new DiscordPresence(id,CurrentActivity());
            discord.Chosen=presence!=null;
            discord.Invalidate();
        }
        void DiscordSetup()
        {
            using(var form=new Form {Text=Application.ProductName+"  /  Discord",Icon=Icon,Font=normal,
                FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
                ClientSize=R(0,0,554,408).Size,BackColor=Theme.Panel,ForeColor=Theme.Light,
                MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,AutoScaleMode=AutoScaleMode.None})
            using(var monitor=new Timer {Interval=500})
            using(var lifetime=new System.Threading.CancellationTokenSource())
            {
                var connection=new Label{Bounds=R(24,54,506,26)};
                var picture=new PictureBox{Image=emblem,SizeMode=PictureBoxSizeMode.Zoom,Bounds=R(24,86,138,78),AccessibleName="Discord map artwork"};
                var preview=new Label{Bounds=R(178,117,352,25),Font=strong,AutoEllipsis=true,UseMnemonic=false};
                var mode=new Label{Bounds=R(178,144,352,25),Font=small,ForeColor=Theme.Muted};
                string shown=null;
                var token=lifetime.Token;
                EventHandler update=async delegate{
                    connection.Text=presence==null?"Sharing is off":presence.Status;
                    connection.ForeColor=presence==null?Theme.Muted:presence.Connected?Theme.Good:Theme.Accent;
                    var activity=CurrentActivity();
                    preview.Text=activity.details;
                    mode.Text=activity.state;
                    string url=presence==null?null:activity.Image;
                    if(shown==url) return;
                    shown=url;
                    if(picture.Image!=emblem) picture.Image.Dispose();
                    picture.Image=emblem;
                    if(url==null || url==DiscordPresence.Logo) return;
                    try
                    {
                        var photo=await Task.Run(()=>Gallery.Preview(UgxCatalog.Download(url,6000000,token,true)),token);
                        if(token.IsCancellationRequested || shown!=url) photo.Dispose();
                        else picture.Image=photo;
                    }
                    catch(Exception ex)
                    {
                        if(token.IsCancellationRequested || shown!=url) return;
                        if(!(ex is IOException || ex is WebException || ex is InvalidDataException)) throw;
                        Notice("Discord artwork preview unavailable: "+ex.Message,true);
                    }
                };
                form.Shown+=update;
                monitor.Tick+=update;
                monitor.Start();
                var custom=new CheckBox{Text="Use a different Discord application ID",Font=small,Bounds=R(24,249,506,26),
                    Checked=discordId.Length>0 && discordId!=DiscordPresence.ApplicationId};
                var id=new TextBox{Text=custom.Checked?discordId:"",AccessibleName="Discord Application ID",Bounds=R(24,281,506,32),
                    Visible=custom.Checked,
                    BackColor=Theme.Background,ForeColor=Theme.Light,Font=mono,BorderStyle=BorderStyle.FixedSingle};
                var off=new ActionButton{Text="Turn off",Bounds=R(24,344,112,40),Enabled=presence!=null || File.Exists(discordFile)};
                var cancel=new ActionButton{Text="Done",Bounds=R(276,344,104,40),DialogResult=DialogResult.Cancel};
                var save=new ActionButton{Bounds=R(394,344,136,40),Chosen=true};
                Func<string> selectedId=()=>custom.Checked?id.Text.Trim():DiscordPresence.ApplicationId;
                EventHandler refreshButtons=delegate{
                    id.Visible=custom.Checked;
                    save.Text=presence==null?"Enable":"Save";
                    save.Enabled=selectedId().Length!=0 && selectedId()!=discordId;
                };
                custom.CheckedChanged+=refreshButtons;id.TextChanged+=refreshButtons;
                refreshButtons(null,EventArgs.Empty);
                EventHandler apply=delegate(object sender,EventArgs e){
                    string value=sender==off?"":selectedId();
                    if(sender!=off && !DiscordPresence.ValidId(value))
                    {
                        MessageBox.Show(form,"Paste the numeric Application ID from General Information. Do not use a token or client secret.","Discord");
                        id.Focus();return;
                    }
                    try
                    {
                        if(value.Length==0) File.Delete(discordFile);
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(discordFile));
                            File.WriteAllText(discordFile,value);
                        }
                        SetDiscord(value);
                        if(presence!=null) SyncReleases(false);
                        else {custom.Checked=false;id.Clear();}
                        off.Enabled=presence!=null;
                        refreshButtons(null,EventArgs.Empty);
                        update(null,EventArgs.Empty);
                    }
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                        MessageBox.Show(form,"Cannot save Discord settings: "+ex.Message,"Discord");
                    }
                };
                save.Click+=apply;off.Click+=apply;
                form.Controls.AddRange(new Control[]{
                    new Label{Text="Discord Rich Presence",Font=faceTitle,Bounds=R(24,18,506,32)},connection,
                    picture,new Label{Text="PLAYING SUMMONING KEY",Font=kicker,ForeColor=Theme.Accent,Bounds=R(178,91,352,22)},preview,mode,
                    new Label{Text="Share your map, mode, elapsed time and public artwork. Keep Discord desktop open with activity sharing enabled. No signup or bot needed.",Bounds=R(24,186,506,60)},
                    custom,id,new Label{Text="Optional: public ID only. Never enter a token or secret.",Font=small,ForeColor=Theme.Muted,Bounds=R(24,314,506,22)},
                    off,cancel,save});
                form.AcceptButton=save;form.CancelButton=cancel;
                form.ShowDialog(this);
                monitor.Stop();
                lifetime.Cancel();
                if(picture.Image!=emblem) picture.Image.Dispose();
            }
        }
        void BrowseMaps()
        {
            try
            {
                if(session==null && !GameRunning()) Reload(false);
                using(var browser=new MapBrowser(library,scale,delegate{Reload(false);},session==null))
                {
                    browser.ListingsUpdated+=delegate(List<Listing> rows){
                        library.ApplyListings(rows);
                        publicArtwork=new PublicArtwork(rows);
                        FilterMaps();
                    };
                    if(browser.ShowDialog(this)!=DialogResult.OK || browser.Chosen==null) return;
                    filter=0;
                    Search.Clear();
                    FilterMaps();
                    List.SelectedItem=browser.Chosen;
                    List.Focus();
                }
            }
            catch(Exception ex)
            {
                if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)) throw;
                Problem("Cannot open the map catalog: "+ex.Message);
            }
        }
        void SaveFov()
        {
            saveTimer.Stop();
            try {FieldOfView.Save(library.FovPath,Fov.Value);}
            catch(Exception ex)
            {
                if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                Notice("Could not save FOV: "+ex.Message,true);
            }
        }
        void Arrange()
        {
            if (WindowState==FormWindowState.Minimized) return;
            int w=W,h=H;
            bool compact=w<1070;
            browse.Bounds=compact?R(330,19,108,36):R(338,19,122,36);
            record.Bounds=compact?R(448,19,106,36):R(474,19,112,36);
            recording.Bounds=compact?R(558,19,95,36):R(594,19,116,36);
            discord.Bounds=compact?R(w-299,19,79,36):R(w-346,19,94,36);
            refresh.Bounds=compact?R(w-212,19,80,36):R(w-242,19,92,36);
            settings.Bounds=compact?R(w-124,19,110,36):R(w-140,19,116,36);
            Search.SetBounds(S(56),S(148),S(248),Search.PreferredHeight);
            Filters[0].Bounds=R(24,190,66,32);
            Filters[1].Bounds=R(96,190,104,32);
            Filters[2].Bounds=R(206,190,112,32);
            List.Bounds=R(14,237,314,h-343);
            folders.Bounds=R(24,h-92,294,36);
            play.Bounds=R(w-202,h-119,170,53);
            coop.Bounds=R(w-339,h-119,125,53);
            menu.Bounds=R(w-476,h-119,125,53);
            int top=DetailTop;
            Banner.Bounds=R(371,102,w-402,top-102);
            details.Bounds=R(w-160,top+17,128,34);
            folder.Bounds=R(w-160,top+84,128,34);
            copy.Bounds=R(w-160,top+132,128,34);
            Fov.Bounds=R(473,h-187,w-592,30);
            Invalidate();
        }
        int DetailTop { get {return 103+Math.Min(H-469,(W-402)*46/100);} }
        void Reload(bool notify)
        {
            library.Scan();
            if(notify) publicArtwork=null;
            if(library.Game!=null && artworkGame!=library.Game)
            {
                artworkGame=library.Game;
                foreach(var map in library.Maps.Where(m=>m.Stock))
                {
                    try
                    {
                        var images=MapArt.Originals(library.Game,map);
                        if(images.Length==0) continue;
                        foreach(var old in art[map.Cover]) old.Dispose();
                        art[map.Cover]=images;
                    }
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)) throw;
                        library.Warnings.Add(map.Title+" artwork: "+ex.Message);
                    }
                }
            }
            foreach(var map in library.Maps.Where(m=>m.Community && m.Issue==null)) BindArt(map);
            tips.SetToolTip(settings,library.Game??"Locate your World at War game files");
            FilterMaps();
            foreach(var browser in OwnedForms.OfType<MapBrowser>()) browser.Reload();
            if(notify && library.Warnings.Count==0 && library.SetupIssue==null)
                Notice("Library refreshed. "+library.Maps.Count+" maps found.",false);
            if(Visible) {WatchFolders();SyncReleases(notify);}
        }
        void BindArt(Entry map)
        {
            var listing=map.ReleaseInfo;
            if(listing!=null && listing.Source!=Listing.Ugx && !map.MultiMap)
            {
                var releaseKey=listing.ArtKey;
                if(!art.ContainsKey(releaseKey))
                {
                    try
                    {
                        var images=Gallery.LoadPictures(library.GalleryPath,releaseKey);
                        if(images.Length>0) art[releaseKey]=images;
                        string link=Path.Combine(library.GalleryPath,releaseKey+"-cover.txt");
                        if(listing.Source==Listing.Zm && File.Exists(link))
                        {
                            string url=File.ReadAllText(link);
                            if(UgxCatalog.PublicCover(url)) covers[releaseKey]=url;
                        }
                    }
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)) throw;
                        library.Warnings.Add(map.Title+" artwork: "+ex.Message);
                    }
                }
                if(art.ContainsKey(releaseKey) && map.Topic==null){map.Cover=releaseKey;return;}
            }
            string key=map.Topic==null?null:map.Topic.Key;
            if(key!=null && !covers.ContainsKey(key))
            {
                try
                {
                    string url=library.Catalog.ReadCover(map.Topic);
                    if(url!=null) covers[key]=url;
                }
                catch(Exception ex)
                {
                    if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    library.Warnings.Add(map.Mod+" Discord cover: "+ex.Message);
                }
            }
            if(map.Cover=="kino" && art["kino"].Length>1) return;
            if(key!=null && !art.ContainsKey(key))
            {
                try
                {
                    var images=Gallery.LoadPictures(library.GalleryPath,key);
                    if(images.Length>0) art[key]=images;
                }
                catch(InvalidDataException ex){library.Warnings.Add(map.Mod+" artwork: "+ex.Message);}
            }
            if(key!=null && art.ContainsKey(key))
            {
                map.Cover=key;
                if(art[key].Length>1 || art[key][0].Width>=720) return;
            }
            foreach(var source in map.Artwork)
            {
                key="local-"+source.Archive+"|"+source.Name;
                try
                {
                    if(!art.ContainsKey(key))
                    {
                        var image=source.Read();
                        if(image==null) continue;
                        art[key]=new Image[]{image};
                    }
                    map.Cover=key;
                    return;
                }
                catch(Exception ex)
                {
                    if(!(ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)) throw;
                    library.Warnings.Add(map.Mod+" artwork: "+ex.Message);
                }
            }
        }
        internal void WatchFolders()
        {
            var paths=new[]{library.LocalMods,library.Game==null?null:Path.Combine(library.Game,"mods")};
            foreach(var old in watchers.Where(w=>!paths.Contains(w.Path)).ToArray())
            {
                watchers.Remove(old);old.Dispose();
            }
            foreach(var dir in paths.Where(d=>d!=null))
            {
                if(watchers.Any(w=>w.Path==dir)) continue;
                try
                {
                    if(!Directory.Exists(dir))
                    {
                        if(dir!=library.LocalMods || library.Game==null) continue;
                        Directory.CreateDirectory(dir);
                    }
                    var watcher=new FileSystemWatcher(dir){IncludeSubdirectories=true,SynchronizingObject=this,
                        NotifyFilter=NotifyFilters.DirectoryName|NotifyFilters.FileName|NotifyFilters.LastWrite};
                    watcher.Created+=OnModFile;watcher.Changed+=OnModFile;watcher.Renamed+=OnModFile;watcher.Deleted+=OnModFile;
                    watcher.Error+=delegate{rescan.Stop();rescan.Start();};
                    watcher.EnableRaisingEvents=true;
                    watchers.Add(watcher);
                }
                catch(Exception ex)
                {
                    if(!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw;
                    Notice("Folder monitoring unavailable. Press F5 to refresh: "+ex.Message,true);
                }
            }
        }
        void OnModFile(object sender,FileSystemEventArgs e)
        {
            if(IsDisposed || String.Equals(Path.GetFileName(e.Name),"mod_ex.ff",StringComparison.OrdinalIgnoreCase)) return;
            string ext=Path.GetExtension(e.Name).ToLowerInvariant();
            if(ext!=".ff" && ext!=".iwd" && ext!=".arena" && !String.Equals(Path.GetFileName(e.Name),MapInstaller.Receipt,StringComparison.OrdinalIgnoreCase) &&
                (e.Name.Contains("\\") || e.ChangeType==WatcherChangeTypes.Changed)) return;
            scanRetries=0;
            rescan.Stop();rescan.Start();
        }
        void FetchReleaseCover(Listing listing,System.Threading.CancellationToken token)
        {
            string url=listing.Source==Listing.Zm?MapIndex.ZmCover(listing,token):listing.Image;
            if(!MapIndex.PublicPhoto(url) && !UgxCatalog.PublicCover(url)) return;
            var bytes=UgxCatalog.Download(url,6000000,token,true);
            using(var image=Gallery.Preview(bytes))
            {
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(library.GalleryPath);
                string path=Path.Combine(library.GalleryPath,listing.ArtKey);
                image.Save(path+"-0.jpg",System.Drawing.Imaging.ImageFormat.Jpeg);
                if(listing.Source==Listing.Zm) File.WriteAllText(path+"-cover.txt",url);
            }
        }
        async void SyncReleases(bool refreshIndex)
        {
            if(syncing) {pendingSync=true;return;}
            if(!library.Maps.Any(m=>m.Community && m.Issue==null)) return;
            var token=closing.Token;
            syncing=true;
            try
            {
                var missing=library.Maps.Where(m=>m.ReleaseInfo!=null && m.ReleaseInfo.Source!=Listing.Ugx &&
                    m.Topic==null && !m.MultiMap && !art.ContainsKey(m.ReleaseInfo.ArtKey)).Select(m=>m.ReleaseInfo).Distinct().ToArray();
                foreach(var listing in missing)
                {
                    try
                    {
                        await Task.Run(()=>FetchReleaseCover(listing,token),token);
                        if(token.IsCancellationRequested) return;
                        foreach(var map in library.Maps.Where(m=>m.SourceUrl==listing.Url)) BindArt(map);
                        List.Invalidate();UpdateSelection();
                    }
                    catch(Exception ex){ReportSyncError(ex,token,listing.Source);}
                }
                if(refreshIndex || ((DateTime.UtcNow-lastIndex).TotalHours>=12 && MapIndex.Stale(library,Listing.Ugx)))
                {
                    lastIndex=DateTime.UtcNow;
                    try
                    {
                        string index=await Task.Run(()=>library.Catalog.UpdateIndex(token),token);
                        if(token.IsCancellationRequested) return;
                        library.Catalog.ReadIndex(index);
                        var newlyMatched=library.Maps.Where(x=>x.Community && x.Topic==null && x.Issue==null).ToList();
                        foreach(var m in newlyMatched)
                        {
                            library.Catalog.Apply(m);
                            if(m.Topic!=null) BindArt(m);
                        }
                        if(newlyMatched.Any(m=>m.Topic!=null))
                        {
                            library.ApplyListings(MapIndex.Load(library));
                            FilterMaps();
                        }
                    }
                    catch(Exception ex){ReportSyncError(ex,token);}
                }
                var releases=library.Maps.Where(m=>m.Topic!=null).Select(m=>m.Topic).Distinct().ToArray();
                foreach(var topic in releases)
                {
                    if(token.IsCancellationRequested) return;
                    bool cached=art.ContainsKey(topic.Key) || (topic.Key=="ugx-8435" && art["kino"].Length>1);
                    if(cached && (presence==null || covers.ContainsKey(topic.Key))) continue;
                    try
                    {
                        int count=await Task.Run(()=>library.Catalog.Fetch(topic,token,cached),token);
                        if(token.IsCancellationRequested) return;
                        if(count==0) continue;
                        covers.Remove(topic.Key);
                        foreach(var m in library.Maps.Where(x=>x.Topic!=null && x.Topic.Key==topic.Key))
                            BindArt(m);
                        List.Invalidate();UpdateSelection();
                    }
                    catch(Exception ex){ReportSyncError(ex,token);}
                }
            }
            finally
            {
                syncing=false;
                if(pendingSync && !token.IsCancellationRequested){pendingSync=false;SyncReleases(false);}
            }
        }
        void ReportSyncError(Exception ex,System.Threading.CancellationToken token,string source="UGX")
        {
            if(token.IsCancellationRequested) return;
            if(!(ex is WebException || ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                ex is System.Runtime.InteropServices.ExternalException || ex is ArgumentException)) throw ex;
            library.Warnings.Add(source+": "+ex.Message);
            Notice(source+" unavailable. Using local artwork. F5 retries.",true);
        }
        void EditRelease()
        {
            var map=Selected;
            if(map==null || !map.Community || map.Issue!=null) return;
            using(var form=new Form {Text=Application.ProductName+"  /  Map details  /  "+map.Title,Icon=Icon,ClientSize=R(0,0,540,330).Size,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent,
                BackColor=Theme.Panel,ForeColor=Theme.Light,Font=normal})
            {
                var topic=new ComboBox {Bounds=R(22,51,496,32),DropDownStyle=ComboBoxStyle.DropDownList,
                    AutoCompleteSource=AutoCompleteSource.ListItems,AutoCompleteMode=AutoCompleteMode.SuggestAppend,AccessibleName="UGX release"};
                topic.Items.Add(map.ReleaseInfo==null?"Automatic match":"Automatic match  /  "+map.SourceLabel+"  /  "+map.Title);
                topic.Items.Add("Use local details only");
                topic.Items.AddRange(library.Catalog.All.Cast<object>().ToArray());
                topic.SelectedIndex=map.MatchChoice=="local"?1:map.MatchChoice=="auto" || map.Topic==null?0:Math.Max(0,topic.Items.IndexOf(map.Topic));
                var link=new TextBox{Bounds=R(22,132,386,32),AccessibleName="UGX release URL"};
                var addLink=new ActionButton{Text="Look up",Bounds=R(420,129,98,32)};
                var angle=new NumericUpDown{Bounds=R(408,184,110,30),Minimum=50,Maximum=120,Value=map.SpawnFov,AccessibleName="Map base FOV"};
                var save=new ActionButton {Text="Save",Bounds=R(398,267,120,40),Primary=true,DialogResult=DialogResult.OK};
                var cancel=new ActionButton {Text="Cancel",Bounds=R(264,267,120,40),DialogResult=DialogResult.Cancel};
                Func<string> current=()=>{
                    if(topic.SelectedIndex==0) return map.SourceUrl;
                    var selected=topic.SelectedItem as Release;
                    return selected==null?null:selected.Url;
                };
                var open=new ActionButton {Text="View release",Bounds=R(22,267,150,40),Enabled=current()!=null};
                topic.SelectedIndexChanged+=delegate{open.Enabled=current()!=null;};
                addLink.Click+=async delegate{
                    string url=link.Text;
                    addLink.Enabled=save.Enabled=false;
                    try
                    {
                        var release=await Task.Run(()=>UgxCatalog.ReadLink(url,closing.Token));
                        if(form.IsDisposed) return;
                        library.Catalog.Remember(release);
                        topic.SelectedIndex=topic.Items.Add(release);
                        link.Clear();
                    }
                    catch(Exception ex)
                    {
                        if(form.IsDisposed) return;
                        if(!(ex is WebException || ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)) throw;
                        MessageBox.Show(form,ex.Message,"UGX lookup");
                    }
                    finally {if(!form.IsDisposed) addLink.Enabled=save.Enabled=true;}
                };
                open.Click+=delegate{
                    var release=current();
                    if(release!=null) try {Process.Start(new ProcessStartInfo(release){UseShellExecute=true});}
                    catch(System.ComponentModel.Win32Exception ex){MessageBox.Show(form,ex.Message,Application.ProductName);}
                };
                form.Controls.AddRange(new Control[]{new Label{Text="Release   /   Automatic source or manual UGX match",Bounds=R(22,18,496,26)},
                    topic,new Label{Text="Not listed? Paste the UGX release URL",Bounds=R(22,99,496,26)},link,addLink,
                    new Label{Text="Map's normal FOV before adjustment",Bounds=R(22,184,375,28)},angle,
                    new Label{Text="Only change this if the map overrides its spawn camera.",ForeColor=Theme.Muted,Bounds=R(22,220,496,36)},
                    open,cancel,save});
                form.AcceptButton=save;form.CancelButton=cancel;
                if(form.ShowDialog(this)!=DialogResult.OK) return;
                var chosen=topic.SelectedItem as Release;
                try {library.Catalog.Save(map,chosen!=null?chosen.Key:topic.SelectedIndex==1?"local":"auto",(int)angle.Value);}
                catch(Exception ex)
                {
                    if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    Problem(ex.Message);return;
                }
                Reload(false);
            }
        }
        void FilterMaps()
        {
            var old=Selected;
            string q=Search.Text.Trim();
            for(int i=0;i<3;i++){Filters[i].Chosen=i==filter;Filters[i].Invalidate();}
            List.BeginUpdate();
            List.Items.Clear();
            foreach(var item in library.Maps)
                if((filter==0 || (filter==2)==item.Stock) &&
                    (item.Title+" "+item.Id+" "+item.Mod+" "+item.OriginalTitle+" "+item.SourceLabel).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)
                    List.Items.Add(item);
            var match=List.Items.Cast<Entry>().FirstOrDefault(m=>old!=null && m.Id==old.Id && m.Folder==old.Folder)
                ??List.Items.Cast<Entry>().FirstOrDefault(m=>m.Cover=="backrooms");
            if(List.Items.Count>0) List.SelectedIndex=match==null?0:List.Items.IndexOf(match);
            List.EndUpdate();
            status="";timer.Stop();UpdateSelection();Arrange();
        }
        void UpdateSelection()
        {
            Entry m=Selected;
            if(presence!=null) presence.Update(CurrentActivity());
            Banner.ShowMap(m,m==null?null:art[m.Cover]);
            play.Enabled=menu.Enabled=coop.Enabled=session==null && m!=null && m.Issue==null && library.SetupIssue==null;
            folder.Visible=copy.Visible=m!=null;
            details.Visible=m!=null && m.Community && m.Issue==null;
            details.Enabled=session==null;
            record.Enabled=recording.Enabled=session==null;
            Fov.Visible=m!=null;
            copy.Enabled=m!=null && m.Issue==null;
            if(m!=null)tips.SetToolTip(folder,m.Folder);
            Invalidate();
        }
        void Notice(string msg,bool problem)
        {
            failed=problem;status=msg;timer.Stop();timer.Start();Invalidate();
        }
        void Problem(string msg)
        {
            Notice(msg,true);
            MessageBox.Show(this,msg,Application.ProductName,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        void ChooseGame()
        {
            using(var dialog=new FolderBrowserDialog {Description="Select the World at War game directory containing CoDWaW.exe",
                ShowNewFolderButton=false,SelectedPath=library.Game??""})
            {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                try {library.Choose(dialog.SelectedPath);Reload(true);}
                catch(Exception ex){Problem(ex.Message);}
            }
        }
        void OpenFolder(string path)
        {
            try {
                if(!Directory.Exists(path)) throw new DirectoryNotFoundException("Folder not found: "+path);
                Process.Start(new ProcessStartInfo("explorer.exe","\""+path+"\"") {UseShellExecute=false});
            } catch(Exception e) {Problem(e.Message);}
        }
        internal ContextMenuStrip LocationsMenu()
        {
            // WinForms still needs the menu handle after Closed returns.
            foreach (var old in locations.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
            foreach(var path in new[]{library.LocalMods,library.Game==null?null:Path.Combine(library.Game,"mods")})
            {
                if(path==null) continue;
                string folderPath=path;
                var item=locations.Items.Add(path,null,delegate{OpenFolder(folderPath);});
                item.Enabled=Directory.Exists(path);
                if (!item.Enabled) item.Text+=" (not created)";
            }
            if (library.Warnings.Count!=0)
            {
                locations.Items.Add(new ToolStripSeparator());
                locations.Items.Add("Show scan warnings",null,delegate{Problem(String.Join("\n\n",library.Warnings.Take(10)));});
            }
            if(options!=null && Directory.Exists(options.Folder))
                locations.Items.Add("OBS recordings",null,delegate{OpenFolder(options.Folder);});
            return locations;
        }
        void CopyMap()
        {
            if(Selected==null || Selected.Issue!=null) return;
            try {Clipboard.SetText(Selected.Command);Notice("Copied: "+Selected.Command,false);}
            catch(System.Runtime.InteropServices.ExternalException e) {Problem(e.Message);}
        }
        void RemoveCamera()
        {
            if(GameRunning()) return;
            try {EarlierName.RemoveCamera(library);}
            catch(Exception ex)
            {
                // Tidying up only. The next start tries again.
                if(!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
            }
        }
        void RecoverPerks()
        {
            if(GameRunning()) return;
            foreach(var map in library.Maps.Where(m=>!m.Stock && m.Issue==null))
            {
                try {PerkVisibility.Restore(map);}
                catch(Exception ex)
                {
                    if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    library.Warnings.Add(map.Title+": "+ex.Message);
                    Notice("Could not restore a map. See Map folders > Show scan warnings.",true);
                }
            }
        }
        void OfferBundle()
        {
            string file=Path.Combine(Application.StartupPath,"Backrooms.zip");
            if(!File.Exists(file) || Directory.Exists(Path.Combine(library.LocalMods,BackroomsBundle.Mod)) ||
                library.Maps.Any(m=>String.Equals(m.Mod,BackroomsBundle.Mod,StringComparison.OrdinalIgnoreCase))) return;
            if(MessageBox.Show(this,"Install the included Backrooms: Lost Property map in your World at War mods folder? No existing files will be replaced.",
                Application.ProductName,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
            try {BackroomsBundle.Install(file,library.LocalMods);Reload(true);}
            catch(Exception ex){Problem(ex.Message);}
        }
        internal static bool GameRunning()
        {
            var processes=Process.GetProcessesByName("CoDWaW");
            foreach(var p in processes) p.Dispose();
            return processes.Length>0;
        }
        void ShowCoop()
        {
            if(Selected==null || session!=null) return;
            try
            {
                if(!GameRunning())
                {
                    PerkVisibility.Restore(Selected);
                    SoloQuit.Prepare(library,Selected,PlayMode.HostLan);
                }
                using(var dialog=new Coop(Selected,scale))
                    if(dialog.ShowDialog(this)==DialogResult.OK) Launch(dialog.Mode,dialog.Connection);
            }
            catch(Exception ex){Problem(ex.Message);}
        }
        async void Launch(PlayMode mode,LanOptions lan=null)
        {
            if(preparing || session!=null || Selected==null) return;
            try {
                if(GameRunning()) {Problem("World at War is already running. Close it before starting another map.");return;}
                if(saveTimer.Enabled) SaveFov();
                recordingStatus="";recordingError=false;
                Action<string,bool> report=mode==PlayMode.Solo && record.Checked?(Action<string,bool>)RecordingNotice:null;
                var map=Selected;
                int fov=Fov.Value;
                if(mode==PlayMode.Solo && !map.Stock)
                {
                    preparing=true;
                    Enabled=false;
                    Notice("Preparing perk machine visibility  /  "+map.Title,false);
                    try {session=await Task.Run(()=>new GameSession(library,map,mode,lan,fov,report));}
                    finally {preparing=false;Enabled=true;}
                }
                else session=new GameSession(library,map,mode,lan,fov,report);
                if(report!=null) recordingStatus="OBS  /  Waiting for gameplay";
                UpdateSelection();launchTimer.Start();
                Notice(session.LaunchWarning??("Opening rift  /  "+map.Title),session.LaunchWarning!=null);
            } catch(Exception e) {Problem(e.Message);}
        }
        void RecordingNotice(string message,bool error)
        {
            if(IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)delegate{
                    recordingStatus="OBS  /  "+message;
                    recordingError=error;
                    Notice(recordingStatus,error);
                });
            }
            catch(InvalidOperationException){if(!IsDisposed && !Disposing) throw;}
        }
        void CheckGame()
        {
            if(session==null) return;
            bool restore=false;
            try
            {
                bool closing=session.Closing,waiting=session.WaitingForSteam;
                session.Poll();
                if(!session.Exited)
                {
                    if(waiting!=session.WaitingForSteam)
                    {
                        if(presence!=null) presence.Update(CurrentActivity());
                        Invalidate();
                    }
                    if(!closing && session.Closing) Notice("Closing World at War...",false);
                    return;
                }
                session.Finish();
                restore=session.ReturnToManager;
                if(session.Recovered)
                    Notice("WaW stalled after leaving the map. "+Application.ProductName+" ended that game session.",false);
                else if(session.ExitCode!=0)
                    Notice("World at War exited ("+session.ExitCode+"). Check your Steam installation.",true);
                else Notice("Ready to choose another map.",false);
            }
            catch(Exception ex)
            {
                if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException ||
                     ex is System.ComponentModel.Win32Exception)) throw;
                Notice("Game tracking stopped: "+ex.Message,true);
            }
            launchTimer.Stop();
            session.Dispose();
            session=null;
            UpdateSelection();
            if(restore)
            {
                if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
                Activate();
                List.Focus();
            }
        }
        internal void DrawRow(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0 || e.Index>=List.Items.Count) return;
            Entry m=(Entry)List.Items[e.Index];var r=e.Bounds;
            bool on=(e.State&DrawItemState.Selected)!=0;
            Theme.Fill(e.Graphics,Theme.Panel,r);r.Height-=S(4);
            if(on){
                Theme.Fill(e.Graphics,Color.FromArgb(53,47,39),r);
                Theme.Fill(e.Graphics,Theme.Accent,new Rectangle(r.X,r.Y,S(3),r.Height));
            }
            var pictures=art[m.Cover];
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
            Theme.Cover(e.Graphics,pictures[m.Stock && pictures.Length>1?1:0],new Rectangle(r.X+S(12),r.Y+S(13),S(66),S(43)));
            Theme.Write(e.Graphics,m.Title,strong,on?Theme.Accent:Theme.Light,new Rectangle(r.X+S(90),r.Y+S(10),r.Width-S(96),S(25)));
            Theme.Write(e.Graphics,m.Issue!=null?"Check installation":m.SourceLabel+"   /   "+m.Size,small,
                m.Issue!=null?Theme.Error:Theme.Muted,new Rectangle(r.X+S(90),r.Y+S(34),r.Width-S(96),S(21)));
            if ((e.State&DrawItemState.Focus)!=0 && List.Focused && ShowFocusCues) e.DrawFocusRectangle();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (play==null) return;
            int w=W,h=H,top=DetailTop;
            Graphics g=e.Graphics;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            Theme.Fill(g,Theme.Panel,R(0,0,w,74));Theme.Fill(g,Theme.Line,R(0,73,w,1));
            Theme.Fill(g,Theme.Panel,R(0,74,342,h-114));Theme.Fill(g,Theme.Line,R(341,74,1,h-114));
            g.DrawImage(emblem,R(19,10,54,54));
            Theme.Write(g,"SUMMONING",logo,Theme.Light,R(84,14,166,44));
            int keyX=S(84)+TextRenderer.MeasureText(g,"SUMMONING",logo,Size.Empty,TextFormatFlags.NoPadding).Width+S(7);
            Theme.Write(g,"KEY",logo,Theme.Accent,new Rectangle(keyX,S(14),S(60),S(44)));
            Theme.Fill(g,Theme.Line,R(320,23,1,28));
            if(w>=1410) Theme.Write(g,"World at War  /  Zombies",normal,Theme.Muted,R(726,15,w-1236,43));
            bool ok=library.SetupIssue==null;
            if(w>=1220)
            {
                using(var dot=new SolidBrush(ok?Theme.Good:Theme.Error))g.FillEllipse(dot,R(w-497,34,8,8));
                Theme.Write(g,ok?"Steam  /  WaW":"Setup required",strong,ok?Theme.Good:Theme.Error,R(w-479,18,126,38));
            }
            else if(w>=1150)
            {
                using(var dot=new SolidBrush(ok?Theme.Good:Theme.Error))g.FillEllipse(dot,R(w-425,34,8,8));
                Theme.Write(g,ok?"Steam":"Setup",strong,ok?Theme.Good:Theme.Error,R(w-408,18,58,38));
            }
            Theme.Write(g,"Installed maps",faceTitle,Theme.Light,R(24,89,239,36));
            Theme.Write(g,List.Items.Count.ToString("00"),mono,Theme.Muted,R(286,91,38,34));
            Theme.Fill(g,Theme.Background,R(24,137,294,40));Theme.Edge(g,Theme.Line,R(24,137,294,40));
            using(var pen=new Pen(Theme.Muted,1.6f*scale)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.DrawEllipse(pen,R(35,150,11,11));g.DrawLine(pen,S(45),S(160),S(50),S(165));
                g.SmoothingMode=SmoothingMode.None;
            }
            Theme.Fill(g,Theme.Line,R(0,h-40,w,1));
            Entry m=Selected;
            if(m==null)
            {
                Theme.Write(g,library.Maps.Count==0?"No maps found":"No maps match",headline,Theme.Light,R(376,172,w-410,60));
                Theme.Write(g,library.Maps.Count==0?"Choose your World at War game folder. Place each custom map directly under a mods folder, then refresh.":"Clear your search or choose a different filter.",normal,Theme.Muted,R(378,247,w-430,130),true);
            }
            else
            {
                Theme.Write(g,m.Description,normal,Color.FromArgb(211,217,221),R(372,top+14,w-(m.Community?548:410),60),true);
                Theme.Fill(g,Theme.Line,R(372,top+76,w-404,1));
                Theme.Write(g,"LOCATION",kicker,Theme.Muted,R(372,top+88,96,26));
                Theme.Write(g,m.Origin+"   /   "+m.Size,normal,Theme.Light,R(470,top+88,w-646,26));
                Theme.Write(g,"MAP ID",kicker,Theme.Muted,R(372,top+135,96,26));
                Theme.Write(g,m.Id,mono,Theme.Light,R(470,top+135,w-646,26));
                Theme.Write(g,"SOLO FOV",kicker,Theme.Muted,R(372,h-185,96,26));
                Theme.Write(g,Fov.Value+"\u00b0",large,Theme.Accent,R(w-96,h-186,64,28));
                Theme.Fill(g,Theme.Line,R(372,h-142,w-404,1));
                Theme.Write(g,m.Stock?"VANILLA":"COMMUNITY",kicker,Theme.Accent,R(372,h-116,w-856,22));
                Theme.Write(g,"Steam PC",small,Theme.Muted,R(372,h-93,w-856,22));
            }
            string hint=library.SetupIssue??(m==null?null:m.Issue);
            if(hint==null && library.Warnings.Count>0) hint=library.Warnings.Count+" scan warning(s)   /   See Map folders";
            string footer=status!=""?status:recordingStatus!=""?recordingStatus:session!=null?(session.WaitingForSteam?"Waiting for Steam  /  Choose Singleplayer if prompted":"World at War running  /  Steam"):
                hint??("Library  /  "+library.Maps.Count(x=>!x.Stock)+" community     "+library.Maps.Count(x=>x.Stock)+" original");
            Theme.Write(g,footer,small,status!=""?(failed?Theme.Error:Theme.Good):recordingStatus!=""?(recordingError?Theme.Error:Theme.Good):
                session!=null||hint==null?Theme.Muted:Theme.Error,R(24,h-38,w-342,35));
            Theme.Write(g,"Ctrl+F  Search      F5  Refresh      Enter  Play",small,Theme.Muted,R(w-306,h-38,297,35));
            Theme.Fill(g,Theme.Panel,R(0,h,w,CreditHeight));
            Theme.Write(g,"Trisadox  /  364045616+Trisadox@users.noreply.github.com     |     THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.",
                kicker,Theme.Light,R(24,h,w-48,CreditHeight));
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                if(presence!=null){presence.Dispose();presence=null;}
                closing.Cancel();
                foreach(var w in watchers) w.Dispose();
                rescan.Dispose();
                timer.Dispose();launchTimer.Dispose();saveTimer.Dispose();tips.Dispose();locations.Dispose();
                if(session!=null) session.Dispose();
                foreach(var im in art.Values.SelectMany(images=>images)) im.Dispose();
                if(emblem!=null) emblem.Dispose();
                foreach(var f in fonts) f.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--record-solo"){Environment.ExitCode=SoloRecording.Run();return;}
            if(args.Length==1 && args[0]=="--test-recording"){Environment.ExitCode=SoloRecording.Run(true);return;}
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var library=new Library(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            try {EarlierName.MoveSettings(library);}
            catch(Exception ex)
            {
                if(!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                MessageBox.Show("Your saved settings could not be moved to\n"+library.Data+"\n\n"+ex.Message+
                    "\n\nClose other copies of "+Application.ProductName+" and start it again.",
                    Application.ProductName,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            Application.Run(new Manager(library));
        }
    }
}
