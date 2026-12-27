using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SummoningKey
{
    internal sealed class DownloadWindow : Form
    {
        readonly Listing release;
        readonly Library install;
        internal string InstalledTitle {get;private set;}
        readonly ComboBox mirrors=new ComboBox();
        readonly ProgressBar bar=new ProgressBar();
        readonly Label status=new Label();
        readonly ActionButton save=new ActionButton(),back=new ActionButton(),page=new ActionButton();
        readonly ActionButton browser=new ActionButton(),pick=new ActionButton();
        readonly System.Windows.Forms.Timer watch=new System.Windows.Forms.Timer{Interval=1500};
        readonly string downloads=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
            "{374DE290-123F-4565-9164-39C4925E467B}",null) as string;
        DateTime opened;
        string expected;
        readonly float scale;
        CancellationTokenSource active;
        string saved;

        int S(int n){return (int)Math.Round(n*scale);}
        Rectangle R(int x,int y,int width,int height){return new Rectangle(S(x),S(y),S(width),S(height));}

        internal DownloadWindow(Listing item,float zoom,Font body,Font heading,Font small,Library autoInstall=null)
        {
            release=item;scale=zoom;install=autoInstall;
            Text="Summoning Key  /  "+(install==null?"Download map":"Install map");Icon=Theme.AppIcon;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;ShowInTaskbar=false;MaximizeBox=MinimizeBox=false;
            BackColor=Theme.Panel;ForeColor=Theme.Light;Font=body;
            ClientSize=R(0,0,548,365).Size;
            mirrors.Bounds=R(22,79,504,28);mirrors.AccessibleName="Download mirror";
            mirrors.DropDownStyle=ComboBoxStyle.DropDownList;mirrors.FlatStyle=FlatStyle.Flat;
            mirrors.BackColor=Theme.Background;mirrors.ForeColor=Theme.Light;
            status.Bounds=R(22,158,504,60);status.Font=small;status.UseMnemonic=false;status.AutoEllipsis=true;
            bar.Bounds=R(22,222,504,10);bar.Maximum=1000;
            browser.Text="Open mirror";browser.Bounds=R(22,113,242,33);browser.Enabled=false;
            pick.Text="Use downloaded file...";pick.Bounds=R(276,113,250,33);pick.Visible=install!=null;
            page.Text="Release page";page.Bounds=R(22,302,146,41);
            back.Text="Cancel";back.Bounds=R(244,302,116,41);
            save.Text=install==null?"Save as...":"Install";save.Bounds=R(370,302,156,41);save.Chosen=true;
            save.Font=back.Font=page.Font=heading;
            Controls.AddRange(new Control[]{
                new Label{Text=item.Source,Font=small,ForeColor=Theme.Accent,Bounds=R(22,16,504,20)},
                new Label{Text=item.Title,Font=heading,AutoEllipsis=true,UseMnemonic=false,Bounds=R(22,40,504,29)},
                mirrors,status,bar,browser,pick,
                new Label{Text=install==null?"Only download from trusted authors. This saves a copy without installing it.":
                    "Only map data is extracted. Installers never run. Existing maps and manually selected files are kept.",Font=small,ForeColor=Theme.Muted,Bounds=R(22,246,504,48)},
                page,back,save});
            page.Click+=delegate{Open(false);};
            browser.Click+=delegate{OpenMirror();};
            pick.Click+=delegate{ChoosePackage();};
            watch.Tick+=delegate{CheckDownload();};
            mirrors.SelectedIndexChanged+=delegate{watch.Stop();expected=null;UpdateButtons();};
            back.Click+=delegate{Close();};
            save.Click+=delegate{if(saved!=null) Open(true);else Transfer();};
            CancelButton=back;
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(active==null || e.CloseReason!=CloseReason.UserClosing) return;
                e.Cancel=true;active.Cancel();status.Text="Cancelling...";
            };
            Shown+=delegate{Transfer();};
        }
        MapDownload Choice {get{return mirrors.SelectedItem as MapDownload;}}
        void UpdateButtons()
        {
            bool idle=active==null;
            browser.Enabled=idle && saved==null && Choice!=null && Choice.BrowserPage!=null;
            browser.Text=Choice!=null && Choice.IsMediaFire?"Open MediaFire":"Open mirror";
            pick.Enabled=idle;
            save.Enabled=idle && Choice!=null;
            mirrors.Enabled=idle && saved==null && mirrors.Items.Count>0;
            back.Text=idle?"Close":"Cancel";
        }
        void OpenMirror()
        {
            var selected=Choice;
            if(selected==null || selected.BrowserPage==null) return;
            watch.Stop();
            expected=null;
            string name=selected.ExpectedName;
            if(install!=null && name!=null && !String.IsNullOrWhiteSpace(downloads) && Path.IsPathRooted(downloads) &&
                !downloads.StartsWith(@"\\") && Directory.Exists(downloads))
            {
                string file=Path.Combine(downloads,name);
                if(!File.Exists(file)) expected=file;
            }
            opened=DateTime.UtcNow;
            try {Process.Start(new ProcessStartInfo(selected.BrowserPage.AbsoluteUri){UseShellExecute=true});}
            catch(System.ComponentModel.Win32Exception ex){MessageBox.Show(this,ex.Message,"Download mirror");return;}
            status.ForeColor=Theme.Accent;
            status.Text="Finish the download in your browser. "+(install==null?"Your browser will save the package.":
                expected==null?"Then click Use downloaded file to finish installing.":
                "Keep this window open. A matching new file in Downloads will install automatically. The EXE is removed after installation.");
            if(expected!=null) watch.Start();
        }
        void CheckDownload()
        {
            if(active!=null || Choice==null || expected==null || !File.Exists(expected)) return;
            try
            {
                if(!Choice.FromMirror(expected,opened))
                {
                    status.Text="Waiting for a verified download. If your browser has finished, click Use downloaded file.";
                    return;
                }
                using(var file=File.Open(expected,FileMode.Open,FileAccess.Read,FileShare.Read))
                    if(file.Length==0) return;
            }
            catch(IOException){return;} // A browser or its scanner may still hold the file.
            catch(UnauthorizedAccessException){watch.Stop();status.Text="Cannot read the download. Choose Use downloaded file.";return;}
            Transfer(expected,true);
        }
        void ChoosePackage()
        {
            watch.Stop();
            using(var picker=new OpenFileDialog{Title="Select the downloaded package for "+release.Title,
                Filter="WaW map packages|*.exe;*.zip;*.7z;*.rar",CheckFileExists=true,RestoreDirectory=true})
            {
                if(!String.IsNullOrEmpty(downloads)) picker.InitialDirectory=downloads;
                if(picker.ShowDialog(this)==DialogResult.OK) Transfer(picker.FileName);
                else if(expected!=null) watch.Start();
            }
        }
        void Open(bool folder)
        {
            try
            {
                if(folder) Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+saved+"\""){UseShellExecute=false});
                else Process.Start(new ProcessStartInfo(release.Url){UseShellExecute=true});
            }
            catch(System.ComponentModel.Win32Exception ex){MessageBox.Show(this,ex.Message,"Download map");}
        }
        static string FileSize(long n){return (n/1048576.0).ToString("N1")+" MB";}
        async void Transfer(string file=null,bool automatic=false)
        {
            if(active!=null) return;
            watch.Stop();
            var task=new CancellationTokenSource();
            active=task;
            var token=task.Token;
            var choice=Choice;
            var alternatives=new MapDownload[0];
            string stage=null;
            UpdateButtons();
            bar.Value=0;bar.Style=ProgressBarStyle.Marquee;
            status.ForeColor=Theme.Light;
            try
            {
                if(file!=null)
                {
                    if(new Uri(file).IsUnc) throw new IOException("Select a local map file.");
                    status.Text="Checking and installing "+Path.GetFileName(file)+"...";
                    InstalledTitle=await Task.Run(()=>MapDownload.Import(install,release,file,token),token);
                    if(automatic && Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase))
                    {
                        try {if(choice.FromMirror(file,opened)) File.Delete(file);}
                        catch(Exception ex)
                        {
                            if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                            MessageBox.Show(this,"Map installed. Could not remove "+file+": "+ex.Message,"Download cleanup");
                        }
                    }
                    return;
                }
                if(choice==null)
                {
                    if(install!=null) MapInstaller.Extractor();
                    status.Text="Looking for direct download links...";
                    var options=await Task.Run(()=>MapDownload.Find(release,token),token);
                    token.ThrowIfCancellationRequested();
                    if(options.Length==0) throw new InvalidDataException("No supported direct links here. Try the release page or another source for this map.");
                    mirrors.Items.AddRange(options);mirrors.SelectedIndex=0;
                    if(install==null)
                    {
                        status.Text="Choose a mirror, then select Save as... to confirm the file and destination.";
                        return;
                    }
                    if(release.Source==Listing.Ugx && options.Length>1 && !(options[0].IsMediaFire &&
                        options[0].ExpectedName!=null && Listing.MatchKey(Path.GetFileNameWithoutExtension(options[0].ExpectedName))==release.Key &&
                        options.Count(x=>x.IsMediaFire)==1))
                    {
                        status.Text="The author offers multiple files. Select the map package and choose Install.";
                        return;
                    }
                    choice=options[0];
                    if(release.Source==Listing.Repo)
                        alternatives=options.Skip(1).Where(x=>!x.IsMediaFire).ToArray();
                }
                status.Text=alternatives.Length>0?"Checking direct mirrors...":"Checking the download host...";
                string path;
                using(var response=await Task.Run(()=>choice.OpenPreferred(alternatives,token),token))
                using(var registration=response==null?default(CancellationTokenRegistration):token.Register(response.Close))
                {
                    token.ThrowIfCancellationRequested();
                    if(response==null){OpenMirror();return;}
                    string name=MapDownload.FileName(response);
                    string ext=Path.GetExtension(name);
                    long total=response.ContentLength;
                    string size=total>0?"  /  "+FileSize(total):"";
                    status.Text=name+size;
                    if(install!=null)
                    {
                        stage=Directory.CreateDirectory(Path.Combine(install.Data,"Install-"+Guid.NewGuid().ToString("N"))).FullName;
                        path=Path.Combine(stage,name);
                    }
                    else using(var dialog=new SaveFileDialog{Title="Save map from "+response.ResponseUri.Host+size,FileName=name,
                        Filter=ext.Substring(1).ToUpperInvariant()+" file|*"+ext,DefaultExt=ext.Substring(1),
                        AddExtension=true,OverwritePrompt=false,RestoreDirectory=true})
                    {
                        if(dialog.ShowDialog(this)!=DialogResult.OK){status.Text="Nothing saved.";return;}
                        path=dialog.FileName;
                    }
                    if(!String.Equals(Path.GetExtension(path),ext,StringComparison.OrdinalIgnoreCase) ||
                        new Uri(path).IsUnc || File.Exists(path))
                        throw new IOException("Choose a new local filename ending in "+ext+". Existing files are not replaced.");
                    if(total>0) bar.Style=ProgressBarStyle.Continuous;
                    IProgress<long> progress=new Progress<long>(n=>{
                        if(IsDisposed || active!=task || token.IsCancellationRequested) return;
                        if(total>0) bar.Value=(int)(n*1000/total);
                        status.Text=total>0?String.Format("{0:P0}   /   {1} of {2}",(double)n/total,FileSize(n),FileSize(total)):FileSize(n)+" downloaded";
                    });
                    using(var input=response.GetResponseStream())
                        await Task.Run(()=>MapDownload.Save(input,total,path,token,progress.Report),token);
                }
                if(install!=null)
                {
                    status.Text="Extracting and checking map files...";
                    bar.Style=ProgressBarStyle.Marquee;
                    InstalledTitle=await Task.Run(()=>MapInstaller.Install(install.Local,path,release,token),token);
                }
                else
                {
                    saved=path;
                    save.Text="Show in folder";bar.Value=bar.Maximum;
                    status.Text="Saved: "+saved;status.ForeColor=Theme.Good;
                }
            }
            catch(Exception ex)
            {
                if(token.IsCancellationRequested) status.Text="Download cancelled.";
                else
                {
                    if(!(ex is IOException || ex is WebException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                        ex is FormatException || ex is NotSupportedException || ex is ArgumentException ||
                        ex is System.ComponentModel.Win32Exception)) throw;
                    status.Text=ex is WebException?"The host could not provide the file. Try a different mirror or the release page.":ex.Message;
                    status.ForeColor=Theme.Error;
                }
            }
            finally
            {
                active=null;task.Dispose();
                if(stage!=null)
                {
                    try {Directory.Delete(stage,true);}
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                        MessageBox.Show(this,"Could not remove temporary files from "+stage+": "+ex.Message,"Map cleanup");
                    }
                }
                if(!IsDisposed)
                {
                    bar.Style=ProgressBarStyle.Continuous;
                    UpdateButtons();
                    if(InstalledTitle!=null) DialogResult=DialogResult.OK;
                }
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){watch.Dispose();if(active!=null) active.Cancel();}
            base.Dispose(disposing);
        }
    }
}
