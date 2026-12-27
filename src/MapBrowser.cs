using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SummoningKey
{
    internal sealed class MapBrowser : Form
    {
        readonly Library library;
        readonly float scale;
        readonly Font title,heading,body,small;
        readonly TextBox search;
        readonly ComboBox sort;
        readonly CheckBox hide;
        readonly ListBox maps,links;
        readonly Label count,caption,previewStatus,status;
        readonly PictureBox preview;
        readonly ActionButton open,show,refresh,download,install;
        readonly bool canInstall;
        readonly List<ActionButton> tabs=new List<ActionButton>();
        readonly System.Windows.Forms.Timer delay=new System.Windows.Forms.Timer{Interval=350};
        readonly System.Windows.Forms.Timer checkListings=new System.Windows.Forms.Timer{Interval=5*60*1000};
        readonly Dictionary<string,Image> photos=new Dictionary<string,Image>();
        List<MapResult> catalog;
        CancellationTokenSource loading,updating;
        string source;
        bool filling;
        internal Entry Chosen {get;private set;}
        internal event Action<List<Listing>> ListingsUpdated;
        MapResult Selected {get{return maps.SelectedItem as MapResult;}}
        Listing Link {get{return links.SelectedItem as Listing;}}
        int S(int value){return (int)Math.Round(value*scale);}
        Rectangle R(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(w),S(h));}
        Label LabelAt(string text,Font face,Color color,Rectangle bounds)
        {
            var label=new Label{Text=text,Font=face,ForeColor=color,Bounds=bounds,UseMnemonic=false,
                AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(label);
            return label;
        }
        ActionButton ButtonAt(string text,Rectangle bounds,EventHandler action)
        {
            var button=new ActionButton{Text=text,Font=heading,Bounds=bounds};
            button.Click+=action;
            Controls.Add(button);
            return button;
        }
        ListBox ListAt(string name,Rectangle bounds,int height,DrawItemEventHandler draw)
        {
            var box=new ListBox{AccessibleName=name,IntegralHeight=false,Bounds=bounds,BackColor=Theme.Panel,
                ForeColor=Theme.Light,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=S(height),BorderStyle=BorderStyle.None};
            box.DrawItem+=draw;
            Controls.Add(box);
            return box;
        }

        internal MapBrowser(Library lib,float zoom,Action rescan=null,bool allowInstall=true)
        {
            library=lib;scale=zoom;canInstall=allowInstall;
            title=Theme.Typeface(23*scale,true);heading=Theme.Typeface(14*scale,true);
            body=Theme.Typeface(15*scale);small=Theme.Typeface(13*scale);
            Text="Summoning Key  /  Browse maps";Icon=Theme.AppIcon;
            BackColor=Theme.Background;ForeColor=Theme.Light;Font=body;
            FormBorderStyle=FormBorderStyle.FixedDialog;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterParent;MaximizeBox=false;MinimizeBox=false;
            ClientSize=R(0,0,948,630).Size;KeyPreview=true;DoubleBuffered=true;
            LabelAt("Browse maps",title,Theme.Light,R(22,12,210,38));
            count=LabelAt("",body,Theme.Accent,R(236,14,398,36));
            refresh=ButtonAt("Update listings",R(661,13,146,35),delegate{UpdateListings();});
            var close=ButtonAt("Back",R(817,13,109,35),delegate{Close();});
            CancelButton=close;
            int x=22;
            foreach(string name in new[]{"All sources"}.Concat(Listing.Sources))
            {
                string value=tabs.Count==0?null:name;
                int width=new[]{136,183,142,181,222}[tabs.Count];
                tabs.Add(ButtonAt(name,R(x,62,width,36),delegate{source=value;Filter(false);}));
                x+=width+10;
            }
            LabelAt("Search",heading,Theme.Muted,R(22,111,58,30));
            search=new TextBox{AccessibleName="Search maps or creators",Bounds=R(84,114,342,28),
                ForeColor=Theme.Light,BackColor=Theme.Panel,BorderStyle=BorderStyle.FixedSingle};
            sort=new ComboBox{AccessibleName="Sort maps",Bounds=R(440,113,241,30),DropDownStyle=ComboBoxStyle.DropDownList,
                FlatStyle=FlatStyle.Flat,BackColor=Theme.Panel,ForeColor=Theme.Light};
            sort.Items.AddRange(MapResult.Sorts);sort.SelectedIndex=0;
            hide=new CheckBox{Text="Hide installed maps",Bounds=R(710,111,216,30)};
            Controls.AddRange(new Control[]{search,sort,hide});
            maps=ListAt("Map results",R(22,154,404,414),59,DrawMap);
            preview=new PictureBox{Bounds=R(442,154,484,208),BackColor=Theme.Panel,SizeMode=PictureBoxSizeMode.Zoom};
            Controls.Add(preview);
            previewStatus=LabelAt("",small,Theme.Muted,R(448,240,472,34));
            previewStatus.BackColor=Theme.Panel;previewStatus.TextAlign=ContentAlignment.MiddleCenter;
            previewStatus.BringToFront();
            caption=LabelAt("",heading,Theme.Light,R(442,366,484,34));
            links=ListAt("Map releases and records",R(442,405,484,108),36,DrawLink);
            show=ButtonAt("Show installed",R(442,527,128,41),delegate{
                if(Selected==null || Selected.Installed==null) return;
                Chosen=Selected.Installed;DialogResult=DialogResult.OK;
            });
            open=ButtonAt("Release page",R(578,527,137,41),delegate{OpenLink();});
            download=ButtonAt("Download",R(723,527,100,41),delegate{
                if(Link==null || Link.Source==Listing.Zwr) return;
                using(var window=new DownloadWindow(Link,scale,body,heading,small)) window.ShowDialog(this);
            });
            install=ButtonAt("Install",R(831,527,95,41),delegate{
                if(Link==null || Link.Source==Listing.Zwr || Selected.Installed!=null) return;
                if(Manager.GameRunning()){status.Text="Close World at War before installing a map.";return;}
                using(var window=new DownloadWindow(Link,scale,body,heading,small,library))
                {
                    if(window.ShowDialog(this)!=DialogResult.OK) return;
                    if(rescan!=null) rescan();
                    else {library.Scan();Reload();}
                    status.Text="Installed: "+window.InstalledTitle+"   /   Ready in your library.";
                }
            });
            install.Chosen=true;
            status=LabelAt("Install adds a trusted map to WaW and removes its temporary file. Download saves a copy only.",small,Theme.Muted,R(22,580,904,39));
            search.TextChanged+=delegate{Filter();};
            sort.SelectedIndexChanged+=delegate{Filter(false);};hide.CheckedChanged+=delegate{Filter();};
            maps.SelectedIndexChanged+=delegate{if(!filling) SelectMap();};
            links.SelectedIndexChanged+=delegate{if(!filling) UpdateLink();};
            links.MouseDoubleClick+=delegate(object sender,MouseEventArgs e){if(links.IndexFromPoint(e.Location)>=0) OpenLink();};
            links.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;OpenLink();}};
            KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Control && e.KeyCode==Keys.F){e.SuppressKeyPress=true;search.Focus();search.SelectAll();}
                if(e.KeyCode==Keys.F5 && updating==null){e.SuppressKeyPress=true;UpdateListings();}
                if(search.Focused && (e.KeyCode==Keys.Down || e.KeyCode==Keys.Enter)){e.SuppressKeyPress=true;maps.Focus();}
            };
            delay.Tick+=delegate{delay.Stop();LoadPreview();};
            checkListings.Tick+=delegate{UpdateListings(true);};
            Shown+=delegate{
                search.Focus();
                if(Selected!=null) delay.Start();
                checkListings.Start();
                UpdateListings(true);
            };
            Reload();
        }
        internal void Reload()
        {
            var rows=MapIndex.Load(library);
            catalog=MapResult.Build(rows,library.Maps);
            if(ListingsUpdated!=null) ListingsUpdated(rows);
            Filter(maps.SelectedIndex>0 || maps.TopIndex>0 || links.SelectedIndex>0,true);
        }
        void Filter(bool preserve=true,bool reloading=false)
        {
            for(int i=0;i<tabs.Count;i++)
            {
                tabs[i].Chosen=i==0?source==null:tabs[i].Text==source;
                tabs[i].Invalidate();
            }
            string old=!preserve || Selected==null?null:Selected.Key;
            string url=reloading && preserve && Link!=null?Link.Url:null;
            int top=maps.TopIndex;
            var rows=MapResult.Filter(catalog,search.Text,source,hide.Checked,sort.SelectedIndex).ToArray();
            filling=true;maps.BeginUpdate();
            maps.Items.Clear();maps.Items.AddRange(rows);
            if(rows.Length>0) maps.SelectedIndex=Math.Max(0,Array.FindIndex(rows,r=>r.Key==old));
            if(reloading && top>0 && top<rows.Length) maps.TopIndex=top;
            maps.EndUpdate();filling=false;
            count.Text=rows.Length.ToString("N0")+(rows.Length==1?" map":" maps")+"   /   "+(source??"All sources");
            SelectMap(url);
        }
        void SelectMap(string url=null)
        {
            delay.Stop();
            if(loading!=null) loading.Cancel();
            preview.Image=null;
            var map=Selected;
            filling=true;links.Items.Clear();
            if(map!=null)
            {
                var releases=map.Links.OrderByDescending(l=>l.Source==source).ToArray();
                links.Items.AddRange(releases);
                links.SelectedIndex=Math.Max(0,Array.FindIndex(releases,l=>l.Url==url));
            }
            filling=false;
            show.Enabled=map!=null && map.Installed!=null;
            previewStatus.Visible=true;
            previewStatus.Text=map==null?"No matching maps":"Loading preview...";
            UpdateLink();
            if(map!=null && Visible) delay.Start();
        }
        void UpdateLink()
        {
            caption.Text=Link==null?"Try a different search or source.":Link.Title;
            open.Enabled=Link!=null;
            open.Text=Link!=null && Link.Source==Listing.Zwr?"View leaderboard":"Release page";
            download.Enabled=Link!=null && Link.Source!=Listing.Zwr;
            install.Enabled=canInstall && download.Enabled && Selected!=null && Selected.Installed==null;
            install.Text=Selected!=null && Selected.Installed!=null?"Installed":"Install";
        }
        void OpenLink()
        {
            var item=Link;
            if(item==null || !MapIndex.Valid(item)) return;
            try {Process.Start(new ProcessStartInfo(item.Url){UseShellExecute=true});}
            catch(System.ComponentModel.Win32Exception ex){MessageBox.Show(this,ex.Message,"Map page");}
        }
        void DrawMap(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0 || e.Index>=maps.Items.Count) return;
            var map=(MapResult)maps.Items[e.Index];
            bool selected=(e.State&DrawItemState.Selected)!=0;
            var r=e.Bounds;
            Theme.Fill(e.Graphics,selected?Color.FromArgb(53,47,39):Theme.Panel,r);
            if(selected) Theme.Fill(e.Graphics,Theme.Accent,new Rectangle(r.Left,r.Top,S(3),r.Height));
            Theme.Write(e.Graphics,map.Title,heading,selected?Theme.Accent:Theme.Light,
                new Rectangle(S(12),r.Top+S(5),r.Width-S(map.Installed==null?24:104),S(24)));
            if(map.Installed!=null) Theme.Write(e.Graphics,"Installed",small,Theme.Good,new Rectangle(r.Right-S(76),r.Top+S(5),S(72),S(24)));
            Theme.Write(e.Graphics,map.Subtitle(sort.SelectedIndex,source),small,Theme.Muted,new Rectangle(S(12),r.Top+S(28),r.Width-S(24),S(24)));
        }
        void DrawLink(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0 || e.Index>=links.Items.Count) return;
            var item=(Listing)links.Items[e.Index];
            var r=e.Bounds;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            Theme.Fill(e.Graphics,selected?Color.FromArgb(53,47,39):Theme.Panel,r);
            Theme.Write(e.Graphics,item.Source,heading,selected?Theme.Accent:Theme.Light,new Rectangle(S(10),r.Y,S(188),r.Height));
            Theme.Write(e.Graphics,item.Info==""?item.Title:item.Info,small,Theme.Muted,new Rectangle(S(202),r.Y,r.Width-S(212),r.Height));
        }

        static bool Expected(Exception e)
        {
            return e is IOException || e is InvalidDataException || e is UnauthorizedAccessException ||
                e is WebException || e is OperationCanceledException;
        }
        async void LoadPreview()
        {
            var map=Selected;
            if(map==null) return;
            Image image;
            if(photos.TryGetValue(map.Key,out image)){preview.Image=image;previewStatus.Visible=false;return;}
            var task=new CancellationTokenSource();
            loading=task;
            var release=map.Links.FirstOrDefault(x=>x.Source==Listing.Ugx);
            var topic=release==null?null:new Release(release.Url,release.Title,release.Info);
            try
            {
                image=await Task.Run(()=>DownloadPreview(map,topic,task.Token),task.Token);
                if(task.IsCancellationRequested || IsDisposed || Selected!=map){if(image!=null) image.Dispose();return;}
                if(image==null){previewStatus.Text="No public preview available";return;}
                if(photos.Count>=24)
                {
                    var key=photos.Keys.First();photos[key].Dispose();photos.Remove(key);
                }
                photos[map.Key]=image;preview.Image=image;previewStatus.Visible=false;
            }
            catch(Exception ex)
            {
                if(task.IsCancellationRequested || IsDisposed) return;
                if(!Expected(ex)) throw;
                previewStatus.Text="Preview unavailable. You can still open the source page.";
            }
            finally {if(loading==task) loading=null;task.Dispose();}
        }
        Image DownloadPreview(MapResult map,Release topic,CancellationToken stop)
        {
            byte[] bytes=null;
            string file=topic==null?null:Path.Combine(library.GalleryPath,topic.Key+"-0.jpg");
            if(file!=null && File.Exists(file)) bytes=File.ReadAllBytes(file);
            else
            {
                var item=map.Links.FirstOrDefault(x=>x.Image!="" && MapIndex.Valid(x));
                if(item!=null) bytes=UgxCatalog.Download(item.Image,6000000,stop);
                else if(topic!=null)
                {
                    string url=library.Catalog.ReadCover(topic);
                    if(url==null && library.Catalog.Fetch(topic,stop,true)>0) url=library.Catalog.ReadCover(topic);
                    if(UgxCatalog.PublicCover(url)) bytes=UgxCatalog.Download(url,6000000,stop,true);
                }
                else
                {
                    string url=MapIndex.ZmCover(map.Links[0],stop);
                    if(url!=null) bytes=UgxCatalog.Download(url,6000000,stop,true);
                }
            }
            if(bytes==null) return null;
            stop.ThrowIfCancellationRequested();
            return Gallery.Preview(bytes);
        }
        async void UpdateListings(bool automatic=false)
        {
            if(updating!=null){if(!automatic) updating.Cancel();return;}
            var sources=automatic?Listing.Sources.Where(s=>MapIndex.Stale(library,s)).ToArray():
                source==null?Listing.Sources:new[]{source};
            if(sources.Length==0) return;
            var task=new CancellationTokenSource();updating=task;
            refresh.Text="Stop update";
            status.Text="Checking for new maps on "+String.Join(", ",sources)+"...";
            var failures=new List<string>();
            IProgress<string> progress=new Progress<string>(message=>{if(!IsDisposed && updating==task)status.Text=message;});
            try
            {
                var known=catalog.SelectMany(m=>m.Links).ToLookup(l=>l.Source);
                await Task.WhenAll(sources.Select(async site=>{
                    try
                    {
                        var previous=known[site].ToList();
                        bool complete=await Task.Run(()=>MapIndex.Refresh(library,site,previous,task.Token,progress.Report),task.Token);
                        if(IsDisposed || task.IsCancellationRequested) return;
                        Reload();
                        if(!complete) failures.Add(site);
                    }
                    catch(Exception ex)
                    {
                        if(IsDisposed || task.IsCancellationRequested) return;
                        if(!Expected(ex)) throw;
                        failures.Add(site);
                    }
                }));
            }
            finally
            {
                if(!IsDisposed)
                {
                    refresh.Text="Update listings";
                    status.ForeColor=failures.Count==0?Theme.Muted:Theme.Accent;
                    status.Text=task.IsCancellationRequested?"Update stopped. Saved listings are still available.":
                        failures.Count==0?"Listings updated at "+DateTime.Now.ToShortTimeString()+". Select a release to open its source page.":
                        "Some listings may be out of date: "+String.Join(", ",failures)+". Press F5 to retry.";
                }
                updating=null;task.Dispose();
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                if(loading!=null) loading.Cancel();
                if(updating!=null) updating.Cancel();
                checkListings.Dispose();delay.Dispose();preview.Image=null;
                foreach(var image in photos.Values) image.Dispose();
                title.Dispose();heading.Dispose();body.Dispose();small.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
