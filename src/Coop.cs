using System;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace SummoningKey
{
    internal static class BackroomsBundle
    {
        internal const string Mod="nazi_zombie_backrooms";
        const string Digest="8BDBD2104F0839CD204A9BDFEDE4677407BFDCC0CBAAEEC43ACECF38EDBF90F1";

        internal static void Install(string zipPath,string mods)
        {
            string target=Path.Combine(mods,Mod);
            if(Directory.Exists(target)) throw new IOException("Backrooms is already installed. No files were replaced.");
            using(var file=File.OpenRead(zipPath))
            using(var sha=SHA256.Create())
            {
                if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=Digest)
                    throw new InvalidDataException("Backrooms.zip is not the version supplied with this release.");
                file.Position=0;
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read))
                {
                    string stage=Path.Combine(mods,".summoning-key-"+Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(stage);
                    try {
                        foreach(string leaf in new[]{"mod.ff",Mod+".ff",Mod+"_patch.ff",Mod+".iwd"})
                        {
                            var item=zip.GetEntry(Mod+"/"+leaf);
                            if(item==null) throw new InvalidDataException("Missing map file: "+leaf);
                            item.ExtractToFile(Path.Combine(stage,leaf));
                        }
                        Directory.Move(stage,target);
                    } finally {if(Directory.Exists(stage)) Directory.Delete(stage,true);}
                }
            }
        }
    }

    internal sealed class Coop : Form
    {
        readonly float scale;
        readonly Font title,body,label,codeFont;
        internal readonly TextBox Compare;
        internal readonly ActionButton Host,Join,Home,Remote;
        internal readonly ComboBox Adapters,Player;
        readonly Label networkNote,feedback;
        readonly string code;
        readonly Func<List<LanAdapter>> scan;
        internal LanOptions Connection {get;private set;}
        internal PlayMode Mode {get;private set;}
        int S(int i){return (int)Math.Round(i*scale);}
        Rectangle R(int x,int y,int width,int height){return new Rectangle(S(x),S(y),S(width),S(height));}
        Label TextAt(string text,Font font,Color color,int x,int y,int width,int height)
        {
            var l=new Label {Text=text,UseMnemonic=false,Font=font,ForeColor=color,Bounds=R(x,y,width,height),
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            Controls.Add(l);return l;
        }
        ActionButton Action(string text,int x,int y,int width,EventHandler click)
        {
            var b=new ActionButton {Text=text,Font=label,Bounds=R(x,y,width,38)};
            b.Click+=click;
            Controls.Add(b);
            return b;
        }
        internal static void PaintChoice(object sender,DrawItemEventArgs e)
        {
            var box=(ComboBox)sender;
            bool selected=(e.State & DrawItemState.Selected)!=0;
            Theme.Fill(e.Graphics,selected?Theme.Line:Theme.Panel,e.Bounds);
            string text=e.Index>=0?box.GetItemText(box.Items[e.Index]):"No connected adapter";
            Theme.Write(e.Graphics,"  "+text,box.Font,e.Index>=0?Theme.Light:Theme.Muted,e.Bounds);
            if((e.State&DrawItemState.Focus)!=0) e.DrawFocusRectangle();
        }
        ComboBox Picker(string name,int x,int y,int width)
        {
            var box=new ComboBox { AccessibleName=name,DropDownStyle=ComboBoxStyle.DropDownList,
                BackColor=Theme.Panel,ForeColor=Theme.Light,Font=body,FlatStyle=FlatStyle.Flat,
                DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=S(24),Bounds=R(x,y,width,30) };
            box.DrawItem+=PaintChoice;
            Controls.Add(box);
            return box;
        }
        void Pick(PlayMode mode)
        {
            try
            {
                var options=new LanOptions(Adapters.SelectedItem as LanAdapter,Player.SelectedIndex+2);
                options.Validate(scan());
                Connection=options;
                Mode=mode;
                DialogResult=DialogResult.OK;
            }
            catch(Exception ex)
            {
                if(!(ex is NetworkInformationException || ex is InvalidOperationException || ex is ArgumentException)) throw;
                networkNote.Text=ex.Message;
                networkNote.ForeColor=Theme.Error;
            }
        }
        internal void RefreshNetworks(bool remote)
        {
            Home.Chosen=!remote;Remote.Chosen=remote;
            Home.Invalidate();Remote.Invalidate();
            var previous=Adapters.SelectedItem as LanAdapter;
            Adapters.Items.Clear();
            try
            {
                foreach(var adapter in scan().Where(a=>a.Virtual==remote))
                {
                    Adapters.Items.Add(adapter);
                    if(previous!=null && adapter.Id==previous.Id && adapter.Address.Equals(previous.Address))
                        Adapters.SelectedItem=adapter;
                }
                if(Adapters.Items.Count>0 && Adapters.SelectedIndex<0) Adapters.SelectedIndex=0;
                bool ready=Adapters.SelectedIndex>=0;
                networkNote.ForeColor=ready?Theme.Muted:Theme.Accent;
                if(remote)
                    networkNote.Text=ready?"Both PCs must join the same private network. Choose your own adapter here, not your friend's address.":
                        "No virtual LAN found. Join the same private Radmin VPN or ZeroTier network, then refresh. Tailscale alone does not carry lobby broadcasts.";
                else
                    networkNote.Text=ready?"On the same home network, choose Wi-Fi or Ethernet. For different homes choose Virtual LAN.":
                        "No active Wi-Fi or Ethernet IPv4 address. Connect your network and refresh.";
            }
            catch(NetworkInformationException ex)
            {
                Adapters.Items.Clear();
                networkNote.ForeColor=Theme.Error;
                networkNote.Text="Network lookup failed: "+ex.Message;
            }
            UpdateReady();
        }
        void UpdateReady()
        {
            string other=Compare.Text.Trim();
            bool same=String.Equals(code,other,StringComparison.OrdinalIgnoreCase);
            Host.Enabled=Join.Enabled=Adapters.SelectedIndex>=0 && (same || other.Length==0);
            feedback.Text=other.Length==0?"Optional: paste your friend's code to check both copies.":
                same?"Map versions match.":"Different map or build. Install the same version on both PCs.";
            feedback.ForeColor=other.Length==0?Theme.Muted:same?Theme.Good:Theme.Error;
        }
        void Setup()
        {
            const string steps="For friends on different networks:\n\n"+
                "1. Both install the same virtual LAN app. In Radmin VPN, one player creates a private network and the others join. Share its details only with trusted friends. You do not need Radmin Server.\n\n"+
                "2. Alternatively, join the same private ZeroTier network. The owner must authorize both PCs and allow broadcast traffic.\n\n"+
                "3. Select Virtual LAN, refresh, and choose your own adapter on each PC. Use different guest slots. Decline WaW online profile creation.\n\n"+
                "4. Choose Host LAN and Find LAN. In the game, select Source: LAN, refresh, and join the host. No public port forwarding is needed.\n\n"+
                "Open the official Radmin VPN setup guide in your browser?";
            if(MessageBox.Show(this,steps,"Private LAN setup",MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes) return;
            try {Process.Start(new ProcessStartInfo("https://www.radmin-vpn.com/help/index.html"){UseShellExecute=true});}
            catch(System.ComponentModel.Win32Exception ex){MessageBox.Show(this,ex.Message,"Unable to open the guide");}
        }

        internal Coop(Entry item,float dpiScale,Func<List<LanAdapter>> networks=null)
        {
            scale=dpiScale;
            scan=networks??LanAdapter.Available;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;
            ShowInTaskbar=false;MaximizeBox=MinimizeBox=false;
            ClientSize=new Size(S(660),S(610));
            Text=Application.ProductName+"  /  Zombies co-op";
            Icon=Theme.AppIcon;
            BackColor=Theme.Background;ForeColor=Theme.Light;
            title=Theme.Typeface(23*scale,true);
            body=Theme.Typeface(14*scale);
            label=Theme.Typeface(14*scale,true);
            codeFont=Theme.Typeface(14*scale,false,"Consolas");
            code=Library.MatchCode(item);
            TextAt("STEAM   /   OFFLINE PROFILE     2 - 4 PLAYERS",label,Theme.Accent,24,16,600,22);
            TextAt(item.Title,title,Theme.Light,24,41,610,36);
            TextAt("Compare this map code with your friend. It checks the map version, not the lobby.",body,Theme.Muted,24,82,616,24);
            var codeText=TextAt(code,codeFont,Theme.Light,24,113,482,38);
            codeText.BackColor=Theme.Panel;
            feedback=TextAt("",body,Theme.Muted,24,193,612,24);
            Action("Copy code",516,113,120,delegate{
                try
                {
                    Clipboard.SetText(code);
                    if(Compare.Text.Trim().Length==0)
                    {
                        feedback.Text="Map code copied.";
                        feedback.ForeColor=Theme.Good;
                    }
                }
                catch(System.Runtime.InteropServices.ExternalException ex){feedback.Text=ex.Message;feedback.ForeColor=Theme.Error;}
            });
            Compare=new TextBox {Bounds=R(24,164,612,28),Font=codeFont,ForeColor=Theme.Light,
                BackColor=Theme.Panel,BorderStyle=BorderStyle.FixedSingle,AccessibleName="Friend's map code",MaxLength=512};
            Controls.Add(Compare);

            Home=Action("Home LAN",24,232,131,delegate{RefreshNetworks(false);});
            Remote=Action("Virtual LAN",163,232,132,delegate{RefreshNetworks(true);});
            Action("Setup guide",390,232,126,delegate{Setup();});
            Action("Refresh",524,232,112,delegate{RefreshNetworks(Remote.Chosen);});
            TextAt("THIS PC'S ADAPTER",label,Theme.Muted,24,278,420,24);
            TextAt("GUEST SLOT",label,Theme.Muted,460,278,176,24);
            Adapters=Picker("Local network adapter",24,306,425);
            Adapters.DropDownWidth=S(550);
            Player=Picker("Guest player number",460,306,176);
            Player.Items.AddRange(new object[]{"Player 2   /   28961","Player 3   /   28962","Player 4   /   28963"});
            Player.SelectedIndex=0;
            networkNote=TextAt("",body,Theme.Muted,24,337,612,52);
            Host=Action("Host LAN",24,406,144,delegate{Pick(PlayMode.HostLan);});
            Join=Action("Find LAN",24,468,144,delegate{Pick(PlayMode.JoinLan);});
            TextAt("Host: use Game Setup to choose Nazi Zombies and this map. Wait for your friend before starting.",body,Theme.Light,186,396,446,58);
            TextAt("Guest: choose a different slot per guest. In Find Game set Source to LAN, refresh and join the host.",body,Theme.Light,186,458,446,58);
            TextAt("Decline online profile creation. If WaW opens its main menu, select Cooperative, then Host LAN or Find Game.",body,Theme.Accent,24,531,470,62);
            CancelButton=Action("Back",516,543,120,delegate{DialogResult=DialogResult.Cancel;});
            Compare.TextChanged+=delegate {UpdateReady();};
            Adapters.SelectedIndexChanged+=delegate{UpdateReady();};
            RefreshNetworks(false);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){title.Dispose();body.Dispose();label.Dispose();codeFont.Dispose();}
            base.Dispose(disposing);
        }
    }
}
