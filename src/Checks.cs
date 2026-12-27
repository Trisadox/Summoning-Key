using System;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Net;

namespace SummoningKey
{
    internal static class Checks
    {
        static void Verify(bool value,string message)
        {
            if(!value) throw new InvalidDataException(message);
        }
        static void FileAt(string directory,string name,string body="map")
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,name),body);
        }
        static Dictionary<string,object> Receive(BinaryReader input,int opcode)
        {
            Verify(input.ReadInt32()==opcode,"Unexpected Discord opcode");
            int count=input.ReadInt32();
            Verify(count>0 && count<=65536,"Invalid Discord frame size");
            return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(input.ReadBytes(count)));
        }
        static void Reply(BinaryWriter output,int opcode,object message)
        {
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(message));
            output.Write(opcode);output.Write(bytes.Length);output.Write(bytes);output.Flush();
        }
        static void DiscordChecks()
        {
            Verify(!DiscordPresence.ValidId("not-a-token") && !DiscordPresence.ValidId("99999999999999999999"),"Reject non-IDs");
            const long started=1700000000;
            var map=new Entry{Title=new string('a',124)+"\U0001F30Dmore",Mod="Custom",Cover=@"local-C:\Private\Map.iwd|image"};
            var longName=DiscordPresence.Describe(map,PlayMode.Solo,false,started);
            Verify(Encoding.UTF8.GetByteCount(longName.details)<=128 && !longName.details.Contains("\ufffd"),"UTF-8 title clipping");
            Verify(DiscordPresence.Describe(map,PlayMode.HostLan,true,started).state=="Launching via Steam" &&
                DiscordPresence.Describe(map,PlayMode.Menu,false,started).state=="In the game menu","Launch states");
            var json=new JavaScriptSerializer();
            map.Title="Arena";
            map.Topic=new Release("https://example.org/untrusted/","Not a map","Unknown");
            var local=DiscordPresence.Describe(map,PlayMode.HostLan,false,started,"file:///Private/game.png");
            Verify(local.buttons.Length==1 && !json.Serialize(local).Contains("Private") &&
                local.Image.EndsWith("SummoningKey.png") && local.state.Contains("Hosting"),"Untrusted links and private covers");
            var original=DiscordPresence.Describe(new Entry{Title="Der Riese",Cover="factory"},PlayMode.Solo,false,started);
            Verify(json.Serialize(original.assets).Contains("factory.jpg") && original.state.Contains("solo"),"Original map artwork");
            map.Topic=new Release("https://www.ugx-mods.com/forum/map-releases/29/arena/300/","Arena","Example");
            const string picture="https://i.imgur.com/example.jpg";

            string prefix="summoning-check-"+Guid.NewGuid().ToString("N")+"-";
            const string fixture="123456789012345678";
            using(var server=new NamedPipeServerStream(prefix+"0",PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous))
            using(var input=new BinaryReader(server,Encoding.UTF8,true))
            using(var output=new BinaryWriter(server,Encoding.UTF8,true))
            {
                var connected=server.WaitForConnectionAsync();
                using(var client=new DiscordPresence(fixture,DiscordPresence.Describe(null,null,false,started),prefix))
                {
                    Verify(connected.Wait(4000),"No Discord IPC connection");
                    var exchange=Task.Run(delegate{
                        var hello=Receive(input,0);
                        Verify((int)hello["v"]==1 && (string)hello["client_id"]==fixture,"Discord handshake");
                        Reply(output,1,new {evt="READY"});
                        var first=Receive(input,1);
                        var args=(Dictionary<string,object>)first["args"];
                        Verify((string)first["cmd"]=="SET_ACTIVITY" && (int)args["pid"]>0 &&
                            (string)((Dictionary<string,object>)args["activity"])["state"]=="Browsing maps","Initial presence");
                        Reply(output,1,new {cmd="SET_ACTIVITY",nonce=first["nonce"]});
                        Verify(SpinWait.SpinUntil(()=>client.Connected,1500),"Discord acknowledgement");
                        Reply(output,3,new {ping=123});
                        Verify((int)Receive(input,4)["ping"]==123,"Discord ping");
                        client.Update(DiscordPresence.Describe(map,null,false,started));
                        map.Title="Verr\u00fcckt \"Night\"";
                        client.Update(DiscordPresence.Describe(map,null,false,started,picture));
                        var next=Receive(input,1);
                        var activity=(Dictionary<string,object>)((Dictionary<string,object>)next["args"])["activity"];
                        Verify((string)activity["details"]=="Verr\u00fcckt \"Night\"" &&
                            (string)activity["state"]=="UGX Mods \u00b7 Map selected" && (int)activity["type"]==0,"Selected Discord map");
                        var images=(Dictionary<string,object>)activity["assets"];
                        var buttons=(System.Collections.IList)activity["buttons"];
                        Verify((string)images["large_image"]==picture && ((string)images["small_image"]).EndsWith("SummoningKey.png") &&
                            ((string)images["large_text"]).Contains("Example"),"Public screenshot, app badge and author credit");
                        Verify(buttons.Count==2 && (string)((Dictionary<string,object>)buttons[0])["url"]==map.Topic.Url &&
                            Convert.ToInt64(((Dictionary<string,object>)activity["timestamps"])["start"])==started,"UGX button and elapsed timer");
                        Reply(output,1,new {cmd="SET_ACTIVITY",nonce=next["nonce"]});
                    });
                    Verify(exchange.Wait(8500),"Timed out waiting for map presence");
                }
                var clear=Task.Run(()=>Receive(input,1));
                Verify(clear.Wait(1500) && ((Dictionary<string,object>)clear.Result["args"])["activity"]==null,"Clear Discord on exit");
            }
        }
        static void CoopChecks(string root)
        {
            var first=new Library(Path.Combine(root,"Host"));
            var second=new Library(Path.Combine(root,"Friend"));
            FileAt(root,"invalid.zip","not the bundled release");
            bool rejected=false;
            try {BackroomsBundle.Install(Path.Combine(root,"invalid.zip"),second.LocalMods);}
            catch(InvalidDataException){rejected=true;}
            Verify(rejected && !Directory.Exists(second.LocalMods),"Invalid map bundle was accepted");
            if (!File.Exists("Backrooms.zip"))
            {
                Console.WriteLine("Optional Backrooms.zip absent; skipping friend pack checks.");
                return;
            }
            foreach(var lib in new[]{first,second})
            {
                BackroomsBundle.Install("Backrooms.zip",lib.LocalMods);
                lib.Scan();
            }
            var host=first.Maps.Single(x=>x.Id==BackroomsBundle.Mod);
            var friend=second.Maps.Single(x=>x.Id==BackroomsBundle.Mod);
            string code=Library.MatchCode(host);
            Verify(host.Issue==null && friend.Issue==null && host.Title=="Backrooms: Lost Property" &&
                code==Library.MatchCode(friend),"Different map copies after installation");
            Verify(Directory.GetFiles(friend.Folder).Length==4,"Unwanted files installed");
            rejected=false;
            try {BackroomsBundle.Install("Backrooms.zip",second.LocalMods);}
            catch(IOException){rejected=true;}
            Verify(rejected && code==Library.MatchCode(friend),"An existing installation was replaced");
            var networks=new List<LanAdapter>{new LanAdapter("home","Home Wi-Fi",IPAddress.Parse("192.168.1.10"),false)};
            using(var dialog=new Coop(friend,1,()=>networks))
            {
                dialog.Compare.Text="other map";
                Verify(!dialog.Join.Enabled && !dialog.Host.Enabled,"Mismatched code accepted");
                dialog.Compare.Text=code;
                Verify(dialog.Host.Enabled && dialog.Join.Enabled,"Matching code rejected");
                dialog.RefreshNetworks(true);
                Verify(!dialog.Host.Enabled && !dialog.Join.Enabled && dialog.Adapters.Items.Count==0,"Remote mode used physical Wi-Fi");
                networks.Add(new LanAdapter("virtual","Private ZeroTier network",IPAddress.Parse("10.147.17.8"),true));
                dialog.RefreshNetworks(true);
                Verify(dialog.Adapters.Items.Count==1 && dialog.Host.Enabled && dialog.Join.Enabled,"Virtual network not selectable");
                dialog.Compare.Text="mismatch";
                dialog.RefreshNetworks(true);
                Verify(!dialog.Host.Enabled && !dialog.Join.Enabled,"Refresh removed mismatch guard");
                dialog.Compare.Text=code;
                using(var bmp=new Bitmap(dialog.ClientSize.Width,dialog.ClientSize.Height))
                using(var gfx=Graphics.FromImage(bmp))
                {
                    gfx.Clear(dialog.BackColor);
                    foreach(Control c in dialog.Controls)
                    {
                        Verify(dialog.ClientRectangle.Contains(c.Bounds),"Co-op control outside dialog");
                        using(var face=new Bitmap(c.Width,c.Height))
                        {
                            if(c is ActionButton)
                                using(var g=Graphics.FromImage(face)) ((ActionButton)c).PaintButton(g);
                            else if(c is ComboBox)
                            {
                                var box=(ComboBox)c;
                                box.DrawToBitmap(face,c.ClientRectangle);
                                using(var g=Graphics.FromImage(face))
                                    Coop.PaintChoice(box,new DrawItemEventArgs(g,box.Font,new Rectangle(1,1,c.Width-20,c.Height-2),box.SelectedIndex,DrawItemState.None));
                            }
                            else c.DrawToBitmap(face,c.ClientRectangle);
                            gfx.DrawImageUnscaled(face,c.Left,c.Top);
                        }
                    }
                    bmp.Save("CoopPreview.png");
                }
            }
            Console.WriteLine("Host and friend installation checks passed: "+code);
        }
        static void CheckModel(ZipArchive archive,string gun,string model,string world=null)
        {
            var item=archive.GetEntry("weapons/sp/"+gun);
            Verify(item!=null,"Missing weapon settings: "+gun);
            using(var reader=new StreamReader(item.Open()))
            {
                string body=reader.ReadToEnd();
                Verify(body.Contains("\\gunModel\\viewmodel_"+model+"\\") &&
                    body.Contains("\\worldModel\\weapon_"+(world??model)+"\\"),"Wrong model: "+gun);
            }
        }
        static void DownloadChecks(string root)
        {
            var item=new Listing(Listing.Ugx,"Example","https://www.ugx-mods.com/forum/map-releases/29/example/123/","Author");
            string tag="<a class=\"forum-download\" href=\"http://www.mediafire.com/file/abcdef/map.zip\">File</a>";
            string html="<div id=\"msg_12\" class=\"post post-type-post\">"+tag+
                tag.Replace("map.zip","textures.iwd")+tag.Replace("mediafire.com","mediafire.com.example.org")+
                "<div class=\"ugx-reactions-wrapper\">"+tag.Replace("map.zip","other.exe");
            Verify(MapDownload.Parse(item,html).Single().ToString().Contains("map.zip"),"Included unrelated dependency or forum reply");
            var zm=new Listing(Listing.Zm,"Map","https://zombiemodding.com/index.php?action=downloads;sa=view;down=42","");
            string primary="<a href=\"https://zombiemodding.com/index.php?action=downloads;sa=downfile;id=42\">Primary</a>";
            string mirror=primary.Replace("?action=","?extra=1&amp;action=").Replace("id=42","id=42;mirror=1");
            Verify(MapDownload.Parse(zm,primary+mirror+primary.Replace("42","43")).Count()==2,"Wrong ZombieModding download ID");
            bool refused=false;
            try {MapDownload.MediaButton("<a id=\"downloadButton\" href=\"https://example.org/other.exe\">");}
            catch(IOException){refused=true;}
            Verify(refused,"Unapproved host accepted");
            var repo=new Listing(Listing.Repo,"Alcatraz","https://callofdutyrepo.com/2017/06/05/alcatraz-by-whippytrout/","");
            string landing="https://www.mediafire.com/file/abc123/Alcatraz.exe/file";
            var media=MapDownload.Parse(repo,"<a href=\""+landing+"\">Download</a><a href=\"https://www.mediafire.com/file/def456/unrelated.exe\">Ad</a>").Single();
            Verify(media.BrowserPage.AbsoluteUri==landing && media.ExpectedName=="Alcatraz.exe" &&
                media.MatchesOrigin(new Uri("https://download12.mediafire.com/path/abc123/Alcatraz.exe")) &&
                !media.MatchesOrigin(new Uri("https://download12.mediafire.com/path/other/Alcatraz.exe")) &&
                !media.MatchesOrigin(new Uri("https://download12.mediafire.com.example.org/path/abc123/Alcatraz.exe")),
                "Browser handoff must match the selected MediaFire file, not just its filename");
            var updated=MapDownload.Parse(repo,"<a\n class=\"codr-dl-btn\"\n href=\"https://www.mediafire.com/file_premium/abc123/Alcatraz_v2.exe/file\">Download</a>"+
                "<a class=\"codr-mirror-link\" href=\"https://drive.google.com/open?id=12345678901\">Mirror</a>").ToArray();
            Verify(updated.Length==2 && updated[0].ExpectedName=="Alcatraz_v2.exe" &&
                updated[0].MatchesOrigin(new Uri("https://download12.mediafire.com/path/abc123/Alcatraz_v2.exe")),
                "New COD Repo download button or mirror not recognized");
            Verify(!MapDownload.Parse(item,html.Replace("map.zip","T4M_r42.1_Release.rar")).Any(),"T4M dependency was offered as a map");
            Verify(MapDownload.MediaButton("<a id = 'downloadButton' href='//download21.mediafire.com/path/abc/file.zip'>").Scheme=="https",
                "MediaFire button markup variation not recognized");

            var dir=Directory.CreateDirectory(Path.Combine(root,"download"));
            var path=Path.Combine(dir.FullName,"map.zip");
            byte[] data;
            using(var stream=new MemoryStream())
            {
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create,true))
                using(var writer=new StreamWriter(archive.CreateEntry("fixture.txt").Open())) writer.Write("example");
                data=stream.ToArray();
            }
            long finished=0;
            using(var input=new MemoryStream(data)) MapDownload.Save(input,data.Length,path,CancellationToken.None,n=>finished=n);
            Verify(finished==data.Length && File.ReadAllBytes(path).SequenceEqual(data),"Saved archive differs from transfer");
            using(var stop=new CancellationTokenSource())
            {
                bool cancelled=false;
                try {MapDownload.Save(new MemoryStream(data),data.Length,path+"2.zip",stop.Token,n=>stop.Cancel());}
                catch(OperationCanceledException){cancelled=true;}
                Verify(cancelled && dir.GetFiles().Length==1,"Cancellation left a file");
            }
            foreach(var content in new[]{data,Encoding.ASCII.GetBytes("<html>Sign in</html>")})
            {
                refused=false;
                try {MapDownload.Save(new MemoryStream(content),content.Length+5,path+"3.zip",CancellationToken.None,n=>{});}
                catch(InvalidDataException){refused=true;}
                Verify(refused && dir.GetFiles().Length==1,"Incomplete or non-package download saved");
            }
            refused=false;
            try {MapDownload.Save(new MemoryStream(data),data.Length,path,CancellationToken.None,n=>{});}
            catch(IOException){refused=true;}
            Verify(refused && dir.GetFiles().Length==1 && File.ReadAllBytes(path).SequenceEqual(data),"Replaced an existing file");
            Console.WriteLine("Download link selection, archive transfer, cancellation and cleanup passed.");
        }
        static void ArtworkChecks(List<Listing> rows)
        {
            var art=new PublicArtwork(rows);
            var topic=rows.Single(l=>l.Source==Listing.Ugx && l.Url.EndsWith("/2973/"));
            var cheese=new Entry{Title=topic.Title,Mod="Cheese Cube Unlimited v1.0",Id="nazi_zombie_ccube_u",
                Cover=@"local-C:\Maps\map.iwd",Topic=new Release(topic.Url,topic.Title,topic.Info)};
            var unlimited=rows.Single(l=>l.Source==Listing.Repo && l.Title=="Cheese Cube Unlimited");
            var classic=new Entry{Title="Cheese Cube",Mod="nazi_zombie_cheese",Cover="custom"};
            var chosen=DiscordPresence.Describe(cheese,null,false,42,art.Resolve(cheese,null));
            var playing=DiscordPresence.Describe(cheese,PlayMode.Solo,false,43,art.Resolve(cheese,"https://i.imgur.com/old.jpg"));
            Verify(chosen.Image==unlimited.Image && playing.Image==chosen.Image &&
                art.Resolve(classic,null)==rows.Single(l=>l.Source==Listing.Repo && l.Title=="Cheese Cube").Image &&
                art.Resolve(classic,null)!=chosen.Image,"Separate Cheese Cube editions and keep the map image during launch");
            var remaster=new Entry{Title="Minecraft Village Remastered",Mod="minecraft_village"};
            Verify(art.Resolve(remaster,null)==rows.Single(l=>l.Source==Listing.Repo && l.Title==remaster.Title).Image,
                "Base folder overrode the remastered title");
            var stock=new Entry{Title="Verr\u00fcckt",Id="nazi_zombie_asylum",Cover="asylum"};
            Verify(art.Resolve(stock,null)==rows.Single(l=>l.Url.EndsWith("/waw/high-round/verruckt")).Image,"Wrong original map artwork");
            var first=new Listing(Listing.Repo,"Winter v1","https://callofdutyrepo.com/2015/01/10/winter/","",
                "https://callofdutyrepo.com/wp-content/uploads/2015/winter.jpg");
            var second=new Listing(Listing.Repo,"Winter v2","https://callofdutyrepo.com/2018/03/02/winter/","",
                "https://callofdutyrepo.com/wp-content/uploads/2018/winter.jpg");
            var versions=new PublicArtwork(new[]{first,second});
            var map=new Entry{Title="Winter",Mod="winter"};
            Verify(versions.Resolve(map,null)==null,"Ambiguous versions must not borrow artwork");
            map.InstalledFrom=second.Url;
            Verify(versions.Resolve(map,null)==second.Image,"Exact installer receipt should disambiguate the public image");
            cheese.MatchChoice=cheese.Topic.Key;
            const string custom="https://i.imgur.com/override.jpg";
            Verify(art.Resolve(cheese,custom)==custom,"Manual UGX selection ignored");
        }
        static void EarlierNameChecks(Library lib)
        {
            string root=Path.Combine(lib.Local,"upgrade");
            var old=new Library(root,lib.Steam);
            old.Scan();
            string data=Path.Combine(root,EarlierName.Data), helper=Path.Combine(old.LocalMods,EarlierName.Camera);
            string logs=Path.Combine(old.Game,"mods",EarlierName.Camera);
            string progress=Path.Combine(old.Home,"players","profiles","$$$","mods");
            FileAt(data,"fov.txt","97");
            FileAt(data,"discord-app-id.txt","123456789012345678");
            FileAt(Path.Combine(data,"Gallery"),"saved.txt","cover");
            EarlierName.MoveSettings(old);
            Verify(!Directory.Exists(data) && FieldOfView.Read(old.FovPath)==97 &&
                File.ReadAllText(Path.Combine(old.GalleryPath,"saved.txt"))=="cover" &&
                File.Exists(Path.Combine(old.Data,"discord-app-id.txt")),"Earlier settings were not moved");
            FileAt(data,"fov.txt","70");
            FileAt(Path.Combine(data,"Gallery"),"second.txt","cover");
            EarlierName.MoveSettings(old);
            Verify(FieldOfView.Read(old.FovPath)==97 && File.ReadAllText(Path.Combine(data,"fov.txt"))=="70" &&
                File.Exists(Path.Combine(old.GalleryPath,"second.txt")),"Upgrade replaced a current setting or lost an earlier one");

            Directory.CreateDirectory(helper);
            File.WriteAllBytes(Path.Combine(helper,"camera_weapons.iwd"),FieldOfView.Resource("nazi_zombie_sumpf.iwd"));
            FileAt(logs,"console.log","log");
            FileAt(Path.Combine(progress,EarlierName.Camera),"mpdata","rank");
            EarlierName.RemoveCamera(old);
            Verify(!Directory.Exists(helper) && !Directory.Exists(logs),"Earlier camera helper was not removed");
            Verify(!Directory.Exists(Path.Combine(progress,FieldOfView.Mod)) &&
                File.ReadAllText(Path.Combine(progress,EarlierName.Camera,"mpdata"))=="rank","Player stats were moved to a folder name WaW rejects");
            FileAt(helper,"mod.ff","custom camera");
            FileAt(helper,"console.log","log");
            EarlierName.RemoveCamera(old);
            Verify(File.ReadAllText(Path.Combine(helper,"mod.ff"))=="custom camera" && File.Exists(Path.Combine(helper,"console.log")),
                "Upgrade removed a camera mod that is not ours");
        }
        static void BrowseChecks(Library lib)
        {
            int posts;
            const string snow="https://callofdutyrepo.com/2022/02/20/snow/";
            const string image="https://callofdutyrepo.com/wp-content/uploads/2022/snow.jpg";
            var repo=MapIndex.RepoPage("[{\"link\":\""+snow+"\",\"title\":{\"rendered\":\"Ice &amp; Snow\"},"+
                "\"content\":{\"rendered\":\"<img src=\\\""+image+"\\\">\"}},{\"link\":\"https://example.org/\",\"title\":{\"rendered\":\"Wrong host\"}}]",out posts).Single();
            Verify(repo.Title=="Ice & Snow" && repo.Image.EndsWith("snow.jpg") && MapIndex.Read(repo.Row).Single().Url==repo.Url,
                "CoD Repo title, thumbnail or cache round-trip failed");
            var card=MapIndex.RepoDirectory("<article class=\"codr-map-card\"><img data-src=\""+image+"\">"+
                "<h2 class=\"codr-map-title\">\n<a href=\""+snow+"\">Ice &amp; Snow</a></h2></article>").Single();
            Verify(posts==2 && card.Row==repo.Row && card.Date=="2022-02-20","Directory fallback disagrees with the feed");
            var merged=MapIndex.Merge(new[]{repo},new[]{new Listing(Listing.Repo,"Old title",snow,"2022-02-20 / 32 views")}).Single();
            Verify(merged.Title==repo.Title && merged.Info.EndsWith("32 views") && merged.Image==image,"Feed discarded saved views or new artwork");
            string board="https://zwr.gg/leaderboards/waw-bo1-customs/new-category";
            var category=MapIndex.RecordBoards("<a href=\""+board+"\"><span>New leaderboard</span></a>"+
                "<a href=\"https://zwr.gg/leaderboards/bo3/other\">Other</a>").Single();
            var record=MapIndex.ZwrPage("<a  href=\""+board+"/snow\"><img class=\"card\" src=\"https://zwr.gg/uploads/1/snow.png\">"+
                "<span>Ice &amp; Snow</span></a>",category.Key,category.Value).Single();
            Verify(record.Title==repo.Title && record.Info=="New leaderboard" && MapIndex.Valid(record),"New WaW record category or card missing");
            var cache=Path.Combine(lib.GalleryPath,Listing.Repo+".tsv");
            MapIndex.Save(cache,new[]{repo.Row},false,CancellationToken.None);
            Verify(MapIndex.Stale(lib,Listing.Repo) && MapIndex.Load(lib).Any(l=>l.Url==snow),"Partial refresh must be available and retryable");
            MapIndex.Save(cache,new[]{merged.Row},true,CancellationToken.None);
            Verify(!MapIndex.Stale(lib,Listing.Repo),"Successful refresh did not start the cooldown");
            File.Delete(cache);
            string missing=";sa=view;down=1\" class=\"title\">Test &amp; Trial</a><div class=\"context\">By <span>On 3rd</span>";
            string creator=";sa=view;down=2\" class=\"title\">Winter</a><div class=\"context\">By <a href=\"/author\">Snow</a>";
            var entries=MapIndex.ZmPage(missing+creator).ToArray();
            Verify(entries.Length==2 && entries[0].Title=="Test & Trial" && entries[0].Info=="" &&
                entries[1].Info=="Snow","Missing author swallowed another ZombieModding release");
            Verify(!MapIndex.Read(entries[0].Row.Replace("zombiemodding.com","example.org")).Any(),"External cached link accepted");
            var recent=MapIndex.ZmPage(creator+" <span>On 3rd Dec 26</span>").Single();
            Verify(MapIndex.Read(recent.Row).Single().Date=="2026-12-03","ZombieModding upload date lost");
            var dates=MapResult.Build(new[]{recent,repo,new Listing(Listing.Repo,"Sun","https://callofdutyrepo.com/2025/03/06/sun/",""),
                new Listing(Listing.Ugx,"Ice & Snow",
                "https://www.ugx-mods.com/forum/map-releases/29/ice/123/","Snow","","2026-12-04")},lib.Maps);
            Verify(MapResult.Filter(dates,"",null,false,0).First().Title==repo.Title &&
                MapResult.Filter(dates,"",Listing.Repo,false,0).First().Title=="Sun" &&
                MapResult.Filter(dates,"",null,false,10).First().Title=="Sun","Release dates crossed source filters");
            var all=MapIndex.Load(lib);
            ArtworkChecks(all);
            var maps=MapResult.Build(all,lib.Maps);
            var ranks=MapResult.Build(new[]{
                new Listing(Listing.Repo,"Ice","https://callofdutyrepo.com/2023/05/01/ice/","2023-05-01 / 10,100 views"),
                new Listing(Listing.Repo,"Spring","https://callofdutyrepo.com/2019/03/02/spring/","2019-03-02 / 99 views"),
                entries[1]},lib.Maps);
            Verify(MapResult.Filter(ranks,"",null,false,3).Select(m=>m.Views).SequenceEqual(new long[]{10100,99,-1}) &&
                MapResult.Filter(ranks,"",null,false,4).Select(m=>m.Views).SequenceEqual(new long[]{99,10100,-1}),"Numeric popularity sort and missing data");
            Verify(MapResult.Filter(ranks,"",null,false,5).Select(m=>m.Title).SequenceEqual(new[]{"Spring","Ice","Winter"}) &&
                MapResult.Filter(ranks,"",null,false,7).First().Author=="Snow","Oldest or creator sort");
            Verify(MapResult.Filter(maps,"",null,false,8).First().Installed!=null &&
                MapResult.Filter(maps,"",null,false,9).First().Records==maps.Max(m=>m.Records),"Installed and world record sorting");
            var hogwarts=MapResult.Filter(maps,"Gamefreak2ful Hogwarts",Listing.Repo,false,0).Single();
            Verify(hogwarts.Installed!=null && hogwarts.Links.Any(x=>x.Source==Listing.Zm) &&
                hogwarts.Links.Any(x=>x.Source==Listing.Ugx),"Cross-source release or installed marker lost");
            Verify(!MapResult.Filter(maps,"Hogwarts",null,true,1).Contains(hogwarts),"Hide installed maps failed");
            Verify(MapResult.Filter(maps,"Verruckt",Listing.Zwr,false,1).Any(x=>x.Installed!=null),"Original record did not match accent");
            var mixed=new Listing(Listing.Zwr,"Other game","https://zwr.gg/leaderboards/waw-bo1-customs/first-room/other","First room");
            Verify(!MapResult.Build(new[]{mixed},lib.Maps).Any(),"Mixed-game record without a WaW release");
            Console.WriteLine("Map browser: "+maps.Count+" grouped titles, "+String.Join(", ",
                Listing.Sources.Select(s=>s+": "+maps.Count(x=>x.Links.Any(l=>l.Source==s)))));
            using(var browser=new MapBrowser(lib,1))
            {
                var search=browser.Controls.OfType<TextBox>().Single();
                var results=browser.Controls.OfType<ListBox>().Single(x=>x.AccessibleName=="Map results");
                search.Text="hogwarts gamefreak2ful";
                Verify(results.Items.Count==1 && ((MapResult)results.SelectedItem).Installed!=null,"Browser search result mismatch");
                browser.Controls.OfType<CheckBox>().Single().Checked=true;
                Verify(results.Items.Count==0 && !browser.Controls.OfType<ActionButton>().Any(b=>b.Enabled && (b.Text=="Download" || b.Text=="Release page")),
                    "Stale link after empty search");
            }
        }
        static void RefreshOnline(MapBrowser browser,Library lib)
        {
            var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<120000)
            {
                Application.DoEvents();
                if(browser.Controls.OfType<ActionButton>().Any(b=>b.Text=="Update listings") &&
                    Listing.Sources.All(s=>!MapIndex.Stale(lib,s))) break;
                Thread.Sleep(30);
            }
            foreach(string site in Listing.Sources)
            {
                Verify(!MapIndex.Stale(lib,site),"Incomplete refresh: "+site);
                Console.WriteLine("Updated "+site);
            }
            var results=browser.Controls.OfType<ListBox>().Single(x=>x.AccessibleName=="Map results");
            var first=(MapResult)results.Items[0];
            Console.WriteLine("Newest release: "+first.Title+" "+first.Date(null));
            browser.Controls.OfType<ActionButton>().Single(b=>b.Text==Listing.Repo).PerformClick();
            browser.Controls.OfType<ComboBox>().Single().SelectedItem="Newest on COD Repo";
            var newest=(MapResult)results.Items[0];
            Verify(results.TopIndex==0 && newest.Date(Listing.Repo)==MapIndex.Load(lib).Where(x=>x.Source==Listing.Repo).Max(x=>x.Date),
                "Newest COD Repo release not visible at the top");
            Console.WriteLine("Newest on COD Repo: "+newest.Title+" "+newest.Date(Listing.Repo));
            browser.Controls.OfType<ActionButton>().Single(b=>b.Text=="All sources").PerformClick();
        }
        static void BrowseOnline(string root,bool refreshOnly)
        {
            var lib=new Library(root);
            using(var browser=new MapBrowser(lib,1))
            {
                browser.Opacity=0;
                browser.ShowInTaskbar=false;
                browser.Show();
                RefreshOnline(browser,lib);
                if(refreshOnly){browser.Close();return;}
                var search=browser.Controls.OfType<TextBox>().Single();
                var preview=browser.Controls.OfType<PictureBox>().Single();
                var links=browser.Controls.OfType<ListBox>().Single(x=>x.AccessibleName=="Map releases and records");
                var buttons=browser.Controls.OfType<ActionButton>().ToArray();
                search.Text="Hogwarts";
                buttons.Single(b=>b.Text==Listing.Ugx).PerformClick();
                Verify(((Listing)links.SelectedItem).Source==Listing.Ugx,"Wrong release selected");
                var download=buttons.Single(b=>b.Text=="Download");
                Verify(download.Enabled,"Missing download action");
                var alcatraz=MapIndex.Load(lib).Single(x=>x.Source==Listing.Repo && x.Title=="Alcatraz");
                var mirrors=MapDownload.Find(alcatraz,CancellationToken.None);
                Verify(mirrors.Length>0 && mirrors[0].IsMediaFire && mirrors[0].ExpectedName=="Alcatraz.exe","MediaFire mirror was missed");
                using(var file=mirrors[0].OpenPreferred(mirrors.Skip(1),CancellationToken.None))
                {
                    if(file!=null) Verify(MapDownload.FileName(file).EndsWith(".exe",StringComparison.OrdinalIgnoreCase),"Unexpected Alcatraz file");
                    Console.WriteLine(file==null?"Alcatraz: browser handoff available.":"Alcatraz: direct mirror available.");
                }
                var options=MapDownload.Find((Listing)links.SelectedItem,CancellationToken.None);
                using(var response=options.First(o=>o.ToString().StartsWith("MediaFire")).Open(CancellationToken.None))
                using(var reader=new BinaryReader(response.GetResponseStream()))
                {
                    var header=reader.ReadBytes(8);
                    Verify(response.ContentLength>1000000 && header.Length==8 &&
                        MapDownload.Matches(Path.GetExtension(MapDownload.FileName(response)),header,header.Length),"No valid public map package");
                    Console.WriteLine("Live UGX mirror: "+MapDownload.FileName(response)+" / "+response.ContentLength+" bytes, header only.");
                }
                search.Text="Leviathan";
                buttons.Single(b=>b.Text==Listing.Zwr).PerformClick();
                Verify(((Listing)links.SelectedItem).Source==Listing.Zwr && !download.Enabled && buttons.Any(b=>b.Text=="View leaderboard" && b.Enabled),
                    "Wrong records link");
                buttons.Single(b=>b.Text=="All sources").PerformClick();
                search.Text="Hogwarts";
                var clock=Stopwatch.StartNew();
                while(preview.Image==null && clock.ElapsedMilliseconds<16000){Application.DoEvents();Thread.Sleep(30);}
                Verify(preview.Image!=null && preview.Image.Width>200,"No live thumbnail");
                using(var frame=new Bitmap(browser.Width,browser.Height))
                {
                    browser.DrawToBitmap(frame,new Rectangle(Point.Empty,frame.Size));
                    frame.Save("BrowsePreview.png");
                }
                search.Clear();
                buttons.Single(b=>b.Text==Listing.Zwr).PerformClick();
                var update=buttons.Single(b=>b.Text=="Update listings");
                update.PerformClick();
                clock.Restart();
                while(update.Text=="Stop update" && clock.ElapsedMilliseconds<45000){Application.DoEvents();Thread.Sleep(30);}
                Verify(File.Exists(Path.Combine(lib.GalleryPath,Listing.Zwr+".tsv")) && update.Text=="Update listings","No live leaderboard refresh");
                Console.WriteLine("Live preview, catalog update and source switching passed.");
                browser.Close();
            }
        }
        static void CatalogChecks(string root)
        {
            var catalog=new UgxCatalog(Path.Combine(root,"Catalog"));
            string url="https://www.ugx-mods.com/forum/map-releases/29/blue-wood/999991/";
            string board="<h3 class=\"subject-topic-link\"><a href=\""+url+"\">Blue Wood V1.2</a></h3>"+
                "<span class=\"sub_info\">by <a href=\"/author\">A &amp; B</a></span>";
            catalog.ReadIndex(UgxCatalog.ParseBoard(board.Replace("</a></span>", "</a>, <span class=\"creator-post-time\"><span title=\"December 04, 2026, 02:09:30 pm\"></span></span>")));
            Verify(catalog.All.Single(t=>t.Url==url).Date=="2026-12-04","UGX original post date not captured");
            var map=new Entry {OriginalTitle="Blue Wood",Id="nazi_zombie_blue_wood",Mod="Blue Wood 1.2"};
            catalog.Apply(map);
            Verify(map.Topic!=null && map.Topic.Url==url && map.Topic.Author=="A & B","New UGX index entry not matched");
            catalog.ReadIndex(UgxCatalog.ParseBoard(board.Replace("999991","999992")));
            Verify(catalog.Match(map)==null,"Ambiguous UGX release was auto-selected");
            catalog.Save(map,"ugx-999992",75);
            catalog.Apply(map);
            Verify(map.Topic.Key=="ugx-999992" && map.SpawnFov==75,"Manual match or base FOV lost");
            string post="<img src=\"https://i.imgur.com/avatar.jpg\"><div id=\"msg_987\" class=\"post post-type-post\">"+
                "<img src=\"http://i.imgur.com/room.jpg\"><img src=\"http://localhost:8080/test.jpg\">"+
                "<iframe src=\"https://www.youtube.com/embed/HGTfhF61WSA\"></iframe><div class=\"ugx-reactions-wrapper\">"+
                "<img src=\"https://i.imgur.com/reply.jpg\">";
            Verify(UgxCatalog.Images(post).SequenceEqual(new[]{"https://i.imgur.com/room.jpg","https://i.ytimg.com/vi/HGTfhF61WSA/hqdefault.jpg"}),
                "UGX gallery included unrelated images or missed the video");
            string proxy="https://www.ugx-mods.com/forum/proxy.php?request=http%3A%2F%2Fwww.mediafire.com%2Fconvkey%2Fc2fa%2Fy7yzfi2n37s5cq7zg.jpg&hash=b09e5dfe754f11ce9a40aad8ac9caeaae87acd6c";
            string proxied=post.Replace("http://i.imgur.com/room.jpg",WebUtility.HtmlEncode(proxy));
            Verify(UgxCatalog.Images(proxied).First()==proxy &&
                !UgxCatalog.Images(proxied.Replace("www.mediafire.com","unrelated.example")).Any(u=>u.Contains("proxy.php")),
                "UGX image proxy matching");
            string imgur=proxy.Replace("www.mediafire.com%2Fconvkey%2Fc2fa%2Fy7yzfi2n37s5cq7zg","i.imgur.com%2F3iduB6l");
            Verify(UgxCatalog.Images(post.Replace("http://i.imgur.com/room.jpg",WebUtility.HtmlEncode(imgur))).First()==imgur,
                "Proxied gallery ignored a supported image host");
            Verify(UgxCatalog.Normalize("[T4M] ZM Frost Gate - With UGX Mod 1.1")==UgxCatalog.Normalize("nazi_zombie_frost_gate"),
                "Release tags obscured the map name");
            var village=new Entry{OriginalTitle="Minecraft Village",Id="nazi_zombie_fear_mc_2",Mod="minecraft_village"};
            Verify(catalog.Match(village).Key=="ugx-14863","Missing edition alias");
            catalog.ReadIndex(UgxCatalog.ParseBoard(board.Replace("999991","999993").Replace("Blue Wood V1.2","Minecraft Village Remake")));
            Verify(catalog.Match(village)==null,"Ambiguous edition alias was guessed");
            var simple=new Entry {OriginalTitle="Spongebob",Mod="Spongebob",Id="spongebob"};
            catalog.Apply(simple);
            Verify(simple.Topic!=null && simple.Topic.Key=="ugx-11404" && simple.SpawnFov==65,"Spongebob release not detected");
            Verify(ModFov.Detect("onPlayerSpawned()\n{\n/* \"cg_fov\", \"40\" */ self SetClientDvars(\"cg_fov\", \"82\");\n}")==82,
                "Commented spectator FOV interfered with spawn angle");
            Console.WriteLine("UGX release matching, artwork and base FOV checks passed.");
        }
        static void SourceChecks(string root)
        {
            var lib=new Library(Path.Combine(root,"Sources"));
            var rows=MapIndex.Load(lib);
            var school=rows.Single(l=>l.Source==Listing.Repo && l.Title=="Abandoned School");
            var folder=Path.Combine(lib.LocalMods,"Abandoned School");
            FileAt(folder,"mod.ff");FileAt(folder,"nazi_zombie_school.ff");
            FileAt(folder,"mod.arena","{ map \"nazi_zombie_school\" longname \"nazi_zombie_school\" gametype \"zom\" }");
            FileAt(folder,MapInstaller.Receipt,school.Url);
            Directory.CreateDirectory(lib.GalleryPath);
            using(var image=new Bitmap(80,40))
                image.Save(Path.Combine(lib.GalleryPath,school.ArtKey+"-0.jpg"),System.Drawing.Imaging.ImageFormat.Jpeg);
            using(var window=new Manager(lib))
            {
                window.Search.Text="Abandoned School";
                var map=(Entry)window.List.SelectedItem;
                Verify(map.Title==school.Title && map.SourceLabel==Listing.Repo && map.SourceUrl==school.Url &&
                    map.Description.Contains(school.Info) && map.Cover==school.ArtKey && map.Id=="nazi_zombie_school" &&
                    window.Banner.AccessibleName.Contains(Listing.Repo),"Legacy Repo receipt did not control library presentation");
                var activity=window.CurrentActivity();
                Verify(activity.details==school.Title && activity.state.Contains(Listing.Repo) && activity.Image==school.Image &&
                    new JavaScriptSerializer().Serialize(activity.buttons).Contains(school.Url),"Repo activity must use the same source as the library");
                lib.Catalog.Save(map,"local",76);
                lib.Scan();
                map=lib.Maps.Single(m=>m.Mod=="Abandoned School");
                Verify(map.SourceUrl==null && map.SpawnFov==76,"Local-only preference or base FOV ignored");
            }
            var zm=new Listing(Listing.Zm,"School Edition","https://zombiemodding.com/index.php?action=downloads;sa=view;down=123","Designer");
            var recorded=new Entry{Title="School",OriginalTitle="School",Id="school",Mod="school",InstalledFrom=zm.Url,
                Topic=new Release("https://www.ugx-mods.com/forum/map-releases/29/school/567/","School","Other")};
            MapIndex.ApplySources(new[]{recorded},new List<Listing>{zm});
            Verify(recorded.SourceLabel==Listing.Zm && recorded.Title==zm.Title && recorded.Description.Contains("Designer") &&
                recorded.Topic==null,"An approximate UGX match replaced a recorded source");
            var external=new Entry{Title="nazi_zombie_school",OriginalTitle="nazi_zombie_school",Id="nazi_zombie_school",Mod="Abandoned School"};
            MapIndex.ApplySources(new[]{external},new List<Listing>{school});
            Verify(external.SourceUrl==school.Url,"Unique externally installed folder was missed");
            var unknown=new Entry{Title="School",Id="unlisted",Mod="Abandoned School",InstalledFrom="file:///untrusted.exe"};
            MapIndex.ApplySources(new[]{unknown},new List<Listing>{school,new Listing(Listing.Zm,school.Title,zm.Url,zm.Info)});
            Verify(unknown.SourceUrl==null && unknown.Title=="School","Ambiguous release guessed or untrusted link exposed");
            Console.WriteLine("Release attribution, offline artwork, external folders and overrides passed.");
        }
        static void InstallChecks(string root)
        {
            var lib=new Library(Path.Combine(root,"InstallChecks"));
            string pack=Path.Combine(lib.LocalMods,"Workshop Pack");
            FileAt(pack,"mod.ff");
            FileAt(pack,"ugxm_lobby.ff");
            FileAt(pack,"zm_skin_selector.ff");
            FileAt(pack,"alpha.ff");
            FileAt(pack,"beta.ff");
            FileAt(pack,"mod.arena","{map \"alpha\" gametype \"zom\"}\n{map \"beta\" gametype \"zom\"}");
            using(var z=ZipFile.Open(Path.Combine(pack,"pack.iwd"),ZipArchiveMode.Create))
            {
                z.CreateEntry("images/levelshot_alpha.iwi");
                z.CreateEntry("images/menu_map_beta.iwi");
                z.CreateEntry("images/ugx_mod_loadscreen_template.iwi");
            }
            string solo=Path.Combine(lib.LocalMods,"Ice Keep");
            FileAt(solo,"mod.ff");
            FileAt(solo,"ice_keep.ff");
            FileAt(solo,"ugxm_wardrobe.ff");
            using(var z=ZipFile.Open(Path.Combine(solo,"art.iwd"),ZipArchiveMode.Create))
            {
                z.CreateEntry("images/ice_keep_loadscreen.iwi");
                z.CreateEntry("images/loadscreen_unrelated.iwi");
                z.CreateEntry("images/menu_background.iwi");
            }
            lib.Scan();
            var packMaps=lib.Maps.Where(x=>x.Folder==pack).ToArray();
            Verify(packMaps.Length==2 && packMaps.All(x=>x.Artwork.Single().Name.EndsWith("_"+x.Id+".iwi")),
                "Support files were listed or artwork crossed between maps in the same pack");
            var item=lib.Maps.Single(x=>x.Folder==solo);
            Verify(item.Id=="ice_keep" && item.Artwork.Length==2 && item.Artwork[0].Name=="images/ice_keep_loadscreen.iwi",
                "Metadata-free map or alternate loading screen was missed");
            FileAt(solo,"partial.iwd","installer in progress");
            lib.Scan();
            Verify(lib.ScanIncomplete,"Partial installer write did not request a retry");
            File.Delete(Path.Combine(solo,"partial.iwd"));
            lib.Scan();
            Verify(!lib.ScanIncomplete && lib.Maps.Single(x=>x.Folder==solo).Issue==null,"Installer retry did not recover");
        }
        static void PackageChecks(string root)
        {
            var lib=new Library(root);
            var release=new Listing(Listing.Repo,"Northern Lights","https://callofdutyrepo.com/2020/02/01/northern-lights/","");
            string package=Path.Combine(root,"fixture.zip");
            using(var zip=ZipFile.Open(package,ZipArchiveMode.Create))
            {
                foreach(string leaf in new[]{"mod.ff","nazi_zombie_ice_cave.ff","install.exe","other.dll"})
                    using(var file=new StreamWriter(zip.CreateEntry("wrapper/Explorer's Ice Cave/"+leaf).Open())) file.Write("fixture");
            }
            MapInstaller.Install(root,package,release,CancellationToken.None);
            lib.Scan();
            string folder=Path.Combine(lib.LocalMods,"Explorer's Ice Cave");
            var installed=MapResult.Build(new[]{release},lib.Maps).Single().Installed;
            Verify(installed!=null && installed.Folder==folder && installed.Issue==null && installed.Title==release.Title &&
                installed.SourceLabel==Listing.Repo && installed.SourceUrl==release.Url &&
                !File.Exists(Path.Combine(folder,"install.exe")) && !File.Exists(Path.Combine(folder,"other.dll")),
                "Package was not associated with the selected release or installed unrelated files");
            FileAt(folder,"mod.ff","keep this copy");
            bool refused=false;
            try {MapInstaller.Install(root,package,release,CancellationToken.None);}
            catch(IOException){refused=true;}
            Verify(refused && File.ReadAllText(Path.Combine(folder,"mod.ff"))=="keep this copy","Duplicate map replaced");
            string bad=Path.Combine(root,"unsafe.zip");
            using(var zip=ZipFile.Open(bad,ZipArchiveMode.Create))
            {
                zip.CreateEntry("../Bad/mod.ff");
                zip.CreateEntry("../Bad/nazi_zombie_bad.ff");
            }
            refused=false;
            try {MapInstaller.Install(root,bad,release,CancellationToken.None);}
            catch(InvalidDataException){refused=true;}
            Verify(refused && !Directory.Exists(Path.Combine(lib.LocalMods,"Bad")),"Accepted invalid archive paths");
            Console.WriteLine("Automatic ZIP install, association, data-only extraction and duplicate checks passed.");
        }
        static void BrowseInstall(Manager form,Library lib)
        {
            foreach(string source in Listing.Sources)
                FileAt(lib.GalleryPath,source==Listing.Ugx?"recent.tsv":source+".tsv","");
            using(var browser=new MapBrowser(lib,1))
            using(var poll=new System.Windows.Forms.Timer{Interval=100})
            {
                var search=browser.Controls.OfType<TextBox>().Single();
                var results=browser.Controls.OfType<ListBox>().Single(x=>x.AccessibleName=="Map results");
                var show=browser.Controls.OfType<ActionButton>().Single(b=>b.Text=="Show installed");
                search.Text="Cheese Cube Unlimited";
                browser.Opacity=0;browser.ShowInTaskbar=false;
                var clock=Stopwatch.StartNew();
                bool changed=false;
                browser.Shown+=delegate{
                    Verify(!show.Enabled,"Fixture map should not start installed");
                    string dir=Path.Combine(lib.LocalMods,"Cheese Cube Unlimited v1.0");
                    FileAt(dir,"mod.ff");FileAt(dir,"nazi_zombie_ccube_u.ff");
                    FileAt(dir,"mod.arena","{ map \"nazi_zombie_ccube_u\" longname \"nazi_zombie_ccube_u\" gametype \"zom\" }");
                    poll.Start();
                };
                poll.Tick+=delegate{
                    if(show.Enabled)
                    {
                        var row=(MapResult)results.SelectedItem;
                        changed=results.Items.Count==1 && row.Installed.Id=="nazi_zombie_ccube_u" &&
                            row.Links.Any(x=>x.Source==Listing.Repo) && row.Links.Any(x=>x.Source==Listing.Ugx) &&
                            row.Links.Any(x=>x.Source==Listing.Zwr);
                        browser.Controls.OfType<CheckBox>().Single().Checked=true;
                        changed=changed && results.Items.Count==0;
                        search.Text="Cheese Cube";
                        changed=changed && results.Items.Cast<MapResult>().Any(m=>m.Title=="Cheese Cube" && m.Installed==null);
                    }
                    if(changed || clock.ElapsedMilliseconds>8000){poll.Stop();browser.Close();}
                };
                browser.ShowDialog(form);
                Verify(changed,"Open browser missed the versioned Cheese Cube install or merged the original edition");
                Console.WriteLine("Live installed badges, subtitle matching and Hide installed passed.");
            }
        }
        static void WatchInstall(string root)
        {
            var lib=new Library(root);
            Directory.CreateDirectory(lib.LocalMods);
            using(var form=new Manager(lib))
            {
                Verify(form.Handle!=IntPtr.Zero,"No test handle for installer notifications");
                form.WatchFolders();
                string dir=Path.Combine(lib.LocalMods,"Frost Gate");
                FileAt(dir,"mod.ff");
                FileAt(dir,"ugxm_workshop.ff");
                FileAt(dir,"frost_gate.ff");
                FileAt(dir,"mod.arena","{map \"frost_gate\" longname \"Frost Gate\" gametype \"zom\"}");
                var clock=Stopwatch.StartNew();
                while(clock.ElapsedMilliseconds<6000 && !lib.Maps.Any(m=>m.Id=="frost_gate"))
                {
                    Application.DoEvents();
                    Thread.Sleep(40);
                }
                var selected=form.List.SelectedItem as Entry;
                Verify(selected!=null && selected.Id=="frost_gate" && lib.Maps.Count(m=>!m.Stock)==1,
                    "Installed map was not selected automatically or support zone was listed");
                Console.WriteLine("Automatic install detected and selected in "+clock.ElapsedMilliseconds+" ms.");
                BrowseInstall(form,lib);
            }
        }
        static void Fixtures(string root)
        {
            string steam=Path.Combine(root,"Steam Client");
            string secondDrive=Path.Combine(root,"Second Library");
            string game=Path.Combine(secondDrive,"steamapps","common","Test game data");
            string zones=Path.Combine(game,"zone","english");
            Directory.CreateDirectory(Path.Combine(game,"main"));
            foreach (string id in new[]{"factory","prototype","sumpf","asylum"})
            {
                FileAt(zones,"nazi_zombie_"+id+".ff");
                FileAt(zones,"nazi_zombie_"+id+"_load.ff");
            }
            FileAt(zones,"nazi_zombie_factory_patch.ff");
            FileAt(game,"CoDWaW.exe");
            Library lib=new Library(root,Path.Combine(steam,"steam.exe"));
            FileAt(steam,"steam.exe");
            FileAt(Path.Combine(steam,"steamapps"),"libraryfolders.vdf","\"libraryfolders\"\n{\n\"1\"\n{\n\"path\" \""+secondDrive.Replace("\\","\\\\")+"\"\n}\n}");
            FileAt(Path.Combine(secondDrive,"steamapps"),"appmanifest_10090.acf","\"installdir\" \"Test game data\"");
            FileAt(Path.Combine(root,"Plutonium","storage","t4","mods","nazi_zombie_old"),"nazi_zombie_old.ff");
            string stockMod=Path.Combine(lib.LocalMods,"nazi_zombie_hall");
            foreach(string key in new[]{"mod","nazi_zombie_hall","nazi_zombie_hall_patch","nazi_zombie_hall_load","localized_nazi_zombie_hall"})
                FileAt(stockMod,key+".ff");
            string second=Path.Combine(lib.LocalMods,"map_pack");
            FileAt(second,"mod.ff");
            FileAt(second,"zm_foo.ff");
            FileAt(second,"hallway.ff");
            using(var z=ZipFile.Open(Path.Combine(second,"pack.iwd"),ZipArchiveMode.Create))
            {
                using(var s=new StreamWriter(z.CreateEntry("mod.arena").Open()))
                    s.Write("{ map \"zm_foo\" longname \"Foo Bar\" gametype \"zom\" }\n{map \"hallway\" longname \"The Hall\" gametype \"zom\"}");
                using(var s=new StreamWriter(z.CreateEntry("maps/_zombiemode.gsc").Open()))
                    s.Write("onPlayerSpawned()\n{\n// \"cg_fov\", \"40\"\nself SetClientDvar(\"cg_fov\", 78);\n}\n");
            }
            FileAt(Path.Combine(lib.LocalMods,"mp_other"),"mp_other.ff");
            FileAt(Path.Combine(lib.LocalMods,"Wrapper","nazi_zombie_hidden"),"mod.ff");
            FileAt(Path.Combine(game,"mods","nazi_zombie_hall"),"nazi_zombie_hall.ff");
            FileAt(Path.Combine(lib.LocalMods,"nazi_zombie_broken"),"mod.ff");
            FileAt(Path.Combine(lib.LocalMods,"unsafe+quit"),"nazi_zombie_test.ff");
            string kinoDir=Path.Combine(lib.LocalMods,"Kino Rezurrection 1.06");
            FileAt(kinoDir,"d.ff");
            FileAt(kinoDir,"mod.ff");
            FileAt(kinoDir,"mod.arena","{ map \"mak\" gametype \"cmp arc\" }\n{ map \"d\" longname \"Kino: Rezurrection\" gametype \"zom\" }");
            string hogwartsDir=Path.Combine(lib.LocalMods,"Hogwarts");
            foreach(string key in new[]{"hogwarts","hogwarts_patch","mod","ugxm_customize_room","ugxm_customize_room_patch"})
                FileAt(hogwartsDir,key+".ff");
            FileAt(hogwartsDir,"mod.arena","{ map \"Hogwarts\" longname \"Hogwarts\" gametype \"zom\" }");
            using(var z=ZipFile.Open(Path.Combine(hogwartsDir,"hogwarts.iwd"),ZipArchiveMode.Create))
                z.CreateEntry("images/ugx_mod_loadscreen_template.iwi");
            FileAt(Path.Combine(lib.LocalMods,"nazi_zombie_bad"),"nazi_zombie_bad.ff");
            FileAt(Path.Combine(lib.LocalMods,"nazi_zombie_bad"),"bad.iwd","not an archive");
            lib.Scan();
            Verify(lib.Game==game && lib.SetupIssue==null,"Steam library detection");
            var hogwarts=lib.Maps.Single(x=>x.Folder==hogwartsDir);
            BrowseChecks(lib);
            Verify(hogwarts.Id=="Hogwarts" && hogwarts.Title=="Hogwarts" && hogwarts.Topic!=null &&
                hogwarts.Topic.Key=="ugx-11068" && hogwarts.Artwork.Single().Name=="images/ugx_mod_loadscreen_template.iwi",
                "UGX customization room, versioned release or loading artwork not handled");
            Verify(lib.Maps.Count==12 && lib.Maps.Count(x=>x.Stock)==4,"Deduplication and exclusion of non-map files: "+String.Join(", ",lib.Maps.Select(x=>x.Id)));
            Verify(lib.Warnings.Count==3 && lib.Warnings.Any(w=>w.Contains("Nested map")),"Scan diagnostics");
            Entry map=lib.Maps.Single(x=>x.Id=="hallway");
            Verify(map.Title=="The Hall","Arena title");
            EarlierNameChecks(lib);
            string prefix="-applaunch 10090";
            Verify(FieldOfView.Read(lib.FovPath)==110,"Preferred initial FOV");
            FieldOfView.Save(lib.FovPath,93);
            Verify(FieldOfView.Read(new Library(root,lib.Steam).FovPath)==93,"Saved slider value");
            bool invalid=false;
            try{FieldOfView.Save(lib.FovPath,121);}catch(ArgumentOutOfRangeException){invalid=true;}
            Verify(invalid && FieldOfView.Read(lib.FovPath)==93,"Out-of-range setting was accepted");
            FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_factory");
            Verify(File.Exists(Path.Combine(lib.LocalMods,FieldOfView.Mod,"mod.ff")),"Camera mod installation");
            string settings=Path.Combine(lib.LocalMods,FieldOfView.Mod,"camera_weapons.iwd");
            File.Delete(settings);
            FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_factory");
            using(var archive=ZipFile.OpenRead(settings))
            {
                foreach(string gun in new[]{"zombie_kar98k","zombie_gewehr43","zombie_mp40","zombie_thompson","zombie_mp40_upgraded"})
                {
                    var item=archive.GetEntry("weapons/sp/"+gun);
                    Verify(item!=null,"Missing original map weapon settings: "+gun);
                    using(var reader=new StreamReader(item.Open()))
                        Verify(reader.ReadToEnd().Contains("\\gunModel\\viewmodel_zombie_"),"Wrong first-person model: "+gun);
                }
                CheckModel(archive,"ptrs41_zombie","zombie_ptrs41");
                CheckModel(archive,"m2_flamethrower_zombie","zombie_flamethrower");
                CheckModel(archive,"panzerschrek_zombie","zombie_panzerschreck");
                Verify(archive.GetEntry("weapons/sp/zombie_colt")==null,"Overrode the existing starting pistol");
            }
            FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_sumpf");
            using(var archive=ZipFile.OpenRead(settings))
            {
                CheckModel(archive,"zombie_type99_rifle","zombie_type99_rifle");
                CheckModel(archive,"zombie_doublebarrel_sawed","zombie_db_shotgun_sawed");
                CheckModel(archive,"panzerschrek_zombie","ger_panzerschreck_at");
                Verify(archive.GetEntry("weapons/sp/ptrs41_zombie")==null,"Der Riese override leaked into Shi No Numa");
            }
            FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_asylum");
            using(var archive=ZipFile.OpenRead(settings))
            {
                CheckModel(archive,"m1garand_gl_zombie","usa_m1garand_rifle_grenade_mount","usa_m1garand_rifle_grenade");
                CheckModel(archive,"m7_launcher_zombie","usa_m1garand_rifle_grenade");
            }
            FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_prototype");
            Verify(!File.Exists(settings),"Verruckt overrides leaked into Nacht");
            FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_factory");
            File.WriteAllText(settings,"custom settings");
            bool protectedSettings=false;
            try {FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_prototype");} catch(InvalidDataException){protectedSettings=true;}
            Verify(protectedSettings && File.ReadAllText(settings)=="custom settings","Replaced custom weapon settings");
            File.Delete(settings);
            string camera=Path.Combine(lib.LocalMods,FieldOfView.Mod,"mod.ff");
            File.WriteAllText(camera,"custom camera");
            bool refused=false;
            try {FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_sumpf");} catch(InvalidDataException){refused=true;}
            Verify(refused && File.ReadAllText(camera)=="custom camera","Replaced an unrecognized camera mod");
            File.Delete(camera);
            FieldOfView.EnsureCamera(lib.LocalMods,"nazi_zombie_sumpf");
            lib.Scan();
            map=lib.Maps.Single(x=>x.Id=="hallway");
            Verify(!lib.Maps.Any(x=>x.Mod==FieldOfView.Mod),"Camera helper appeared as a map");
            Verify(lib.LogPaths(map).SequenceEqual(new[]{Path.Combine(game,"mods","map_pack","console.log"),
                Path.Combine(second,"console.log")}),"Mod log paths must use folder, not map ID");
            Verify(lib.LogPaths(lib.Maps.First(x=>x.Stock),65).SequenceEqual(new[]{Path.Combine(game,"main","console.log"),
                Path.Combine(lib.Home,"main","console.log")}),"Original map logs");
            string solo=lib.StartInfo(map,PlayMode.Solo).Arguments;
            Verify(map.SpawnFov==78 && solo.StartsWith(prefix+" +set fs_game mods/map_pack +set sk_fov 110 +set cg_fov_user 91.666667 ") &&
                !solo.Contains("+map ") && solo.EndsWith(" +vstr sk_solo"),"Community launch must defer the map without losing FOV");
            Verify(lib.StartInfo(map,PlayMode.Solo,null,93).Arguments.Contains(" +set sk_fov 93 +set cg_fov_user 77.5 "),"Custom map lost selected FOV");
            Verify(!lib.StartInfo(map,PlayMode.Solo,null,65).Arguments.Contains("cg_fovComp"),"Stock framing received a wide-angle correction");
            const string framing="|+set|cg_fov_default|65|+set|cg_fovCompMax|120|+set|cg_gun_fovcomp_x|-5.5|+set|cg_gun_fovcomp_y|0|+set|cg_gun_fovcomp_z|-1.222222|+set|cg_fovComp_fovscale|0|+set|cg_fovComp_enable|1";
            // One start, one retry from the account screen, and each command clears itself first.
            Func<string,string> solostart=id=>"|+set|com_startupIntroPlayed|1|+set|sk_state|1|+set|sk_go|set sk_go 0; set sk_state 2; map "+id+
                "|+set|sk_again|set sk_again 0; set sk_state 3; map "+id+"|+set|sk_solo|wait 180; vstr sk_go|+vstr|sk_solo";
            string account1=Path.Combine(steam,"userdata","101","config");
            string account2=Path.Combine(steam,"userdata","202","config");
            Func<string,string> persona=name=>"\"UserLocalConfigStore\"\n{\n\t\"friends\"\n\t{\n"+
                "\t\t\"303\"\n\t\t{\n\t\t\t\"PersonaName\" \"Other player\"\n\t\t}\n"+
                "\t\t\"PersonaName\"\t\t\""+name+"\"\n\t}\n}\n";
            FileAt(account1,"localconfig.vdf",persona("Frost Runner"));
            FileAt(account2,"localconfig.vdf",persona("Night Owl"));
            Verify(SteamPlayer.Read(lib.Steam,0)==null && SteamPlayer.Read(lib.Steam,303)==null,
                "Signed-out or missing Steam account borrowed another player's identity");
            string firstPlayer=SteamPlayer.Read(lib.Steam,101);
            Verify(firstPlayer=="Frost Runner" && SteamPlayer.Read(lib.Steam,202)=="Night Owl","Wrong Steam account or nested friend");
            FileAt(account1,"localconfig.vdf",persona("Changed Name"));
            Verify(SteamPlayer.Read(lib.Steam,101)=="Changed Name","Stale Steam display name after a rename");
            Verify(SteamPlayer.ForGame("A\"; +quit\\\r\nB")=="A quit B" && SteamPlayer.ForGame(" ;+\"")==null &&
                SteamPlayer.ForGame("01234567890123456789more")=="01234567890123456789" &&
                Encoding.UTF8.GetByteCount(SteamPlayer.ForGame(new string('\u754c',20)))<=31,"Unsafe or oversized scoreboard name");
            // Have a local test receiver parse the same Windows argument vector without starting a game.
            var info=lib.StartInfo(map,PlayMode.Solo,steamName:firstPlayer);
            Verify(info.FileName==lib.Steam && !info.UseShellExecute && info.WorkingDirectory==steam,"Steam launch target");
            info.FileName=Application.ExecutablePath;
            info.RedirectStandardOutput=true;
            using(var child=System.Diagnostics.Process.Start(info))
            {
                string received=child.StandardOutput.ReadToEnd().Trim();
                child.WaitForExit();
                Verify(child.ExitCode==0 && received=="-applaunch|10090|+set|fs_game|mods/map_pack|+set|name|Frost Runner|+set|sk_fov|110|+set|cg_fov_user|91.666667"+framing+solostart("hallway"),
                    "Windows argument handling: "+received);
            }
            Verify(lib.StartInfo(map,PlayMode.Menu).Arguments==prefix+" +set fs_game mods/map_pack","Open menu must not arm the account screen start");
            var kino=lib.Maps.Single(x=>x.Folder==kinoDir);
            Verify(kino.Issue==null && kino.Id=="d" && kino.Title=="Kino: Rezurrection" && kino.Cover=="kino","Kino metadata or cover mismatch");
            string gallery=Path.Combine(Path.GetDirectoryName(lib.Preferences),"Gallery");
            Directory.CreateDirectory(gallery);
            using(var photo=new Bitmap(64,36))
                foreach(int i in new[]{0,1,2}) photo.Save(Path.Combine(gallery,"kino-"+i+".jpg"),System.Drawing.Imaging.ImageFormat.Jpeg);
            using(var galleryForm=new Manager(new Library(root,lib.Steam)))
            {
                galleryForm.Search.Text="Kino";
                var banner=galleryForm.Banner;
                Verify(banner.Count==3 && banner.Index==0,"Kino gallery not loaded");
                banner.Step(-1);
                Verify(banner.Index==2,"Gallery did not wrap backwards");
                banner.Step(1);
                Verify(banner.Index==0,"Gallery did not wrap forwards");
                banner.Step(1);
                galleryForm.Search.Text="nazi_zombie_factory";
                Verify(banner.Count==1 && banner.Index==0,"Stock fallback retained a custom map image");
                galleryForm.Search.Text="no maps here";
                Verify(banner.Count==0,"Empty results retained a gallery");
            }
            string originalCode=Library.MatchCode(kino);
            string popup=SoloQuit.Prepare(lib,kino,PlayMode.Solo);
            Verify(File.Exists(popup) && SoloQuit.Prepare(lib,kino,PlayMode.Solo)==popup,"Kino solo menu not installed");
            SoloQuit.Prepare(lib,kino,PlayMode.HostLan);
            Verify(!File.Exists(popup) && Library.MatchCode(kino)==originalCode,"Solo popup changed the co-op map code");
            File.WriteAllText(popup,"other mod extension");
            Verify(SoloQuit.Prepare(lib,kino,PlayMode.Solo)==null,"Existing mod extension not respected");
            SoloQuit.Remove(popup);
            Verify(File.ReadAllText(popup)=="other mod extension","Another mod extension was deleted");
            File.WriteAllBytes(popup,new byte[1824]);
            Verify(SoloQuit.Prepare(lib,kino,PlayMode.Solo)==null && File.Exists(popup),"A mod extension the size of our earlier helper was replaced");
            string customPopup=SoloQuit.Prepare(lib,map,PlayMode.Solo);
            Verify(File.Exists(customPopup),"New custom map missing solo quit");
            SoloQuit.Prepare(lib,map,PlayMode.JoinLan);
            Verify(!File.Exists(customPopup),"New custom map kept solo quit for LAN");
            foreach(var original in lib.Maps.Where(x=>x.Stock))
            {
                string menu=SoloQuit.Prepare(lib,original,PlayMode.Solo);
                Verify(menu==Path.Combine(lib.LocalMods,FieldOfView.Mod,"mod_ex.ff") && File.Exists(menu),"Original map missing solo quit: "+original.Id);
                SoloQuit.Prepare(lib,original,PlayMode.HostLan);
                Verify(!File.Exists(menu),"Original map kept solo quit for LAN: "+original.Id);
            }
            string roomsDir=Path.Combine(lib.LocalMods,BackroomsBundle.Mod);
            Directory.CreateDirectory(roomsDir);
            string roomsMenu=SoloQuit.Prepare(lib,new Entry{Id=BackroomsBundle.Mod,Mod=BackroomsBundle.Mod,Folder=roomsDir},PlayMode.Solo);
            Verify(File.Exists(roomsMenu),"Backrooms missing solo quit");
            Directory.Delete(roomsDir,true);
            var kinoInfo=lib.StartInfo(kino,PlayMode.Solo);
            kinoInfo.FileName=Application.ExecutablePath;
            kinoInfo.RedirectStandardOutput=true;
            using(var child=Process.Start(kinoInfo))
            {
                string received=child.StandardOutput.ReadToEnd().Trim();
                child.WaitForExit();
                Verify(child.ExitCode==0 && received=="-applaunch|10090|+set|fs_game|mods/Kino Rezurrection 1.06|+set|sk_fov|110|+set|cg_fov_user|100.704225"+framing+solostart("d"),
                    "Mod folder must be one Windows argument: "+received);
            }
            Verify(lib.LogPaths(kino).Contains(Path.Combine(kinoDir,"console.log")),"Spaced mod log path");
            string kinoPrefix=prefix+" +set fs_game \"mods/Kino Rezurrection 1.06\"";
            Verify(lib.StartInfo(kino,PlayMode.Menu).Arguments==kinoPrefix,"Mod menu did not quote the folder");
            string castleDir=Path.Combine(lib.LocalMods,"Bowser's Castle");
            FileAt(castleDir,"mod.ff");FileAt(castleDir,"bcast.ff");
            FileAt(castleDir,"mod.arena","{ map \"bcast\" longname \"Bowsers Castle\" gametype \"zom\" }");
            var castle=lib.InspectPackage(castleDir).Single();
            lib.Maps.Add(castle);
            string castleArgs=lib.StartInfo(castle,PlayMode.Solo).Arguments;
            Verify(castleArgs.Contains(" +set fs_game \"mods/Bowser's Castle\" ") && castleArgs.Contains("; map bcast\" +set sk_again "),
                "Apostrophe in a mod folder broke the solo launch");
            lib.Maps.Remove(castle);
            for(int fov=65;fov<=120;fov++)
            {
                var user=Double.Parse(ModFov.UserValue(fov,71),System.Globalization.CultureInfo.InvariantCulture);
                Verify(Math.Abs(71*user/65-fov)<0.0001,"Kino camera does not match slider");
            }
            string profiles=Path.Combine(lib.Home,"players","profiles");
            FileAt(profiles,"active.txt","offline");
            string profile=Path.Combine(profiles,"offline");
            FileAt(profile,"config.cfg","seta cg_fov_user \"82\"\r\nseta cg_fov_default \"70\"\r\nseta cg_fovComp_enable \"0\"\r\nseta cg_fovComp_fovscale \"1\"");
            var fovSession=new ModFov(lib.Home,110,71);
            string config=Path.Combine(profile,"config.cfg");
            File.WriteAllText(config,"seta cg_fov_user \"100.704\"\r\nseta cg_fov_default \"65\"\r\nseta cg_fovComp_enable \"1\"\r\nseta cg_fovComp_fovscale \"0\"\r\nseta com_maxfps \"144\"");
            fovSession.Restore();
            Verify(File.ReadAllText(config)=="seta cg_fov_user \"82\"\r\nseta cg_fov_default \"70\"\r\nseta cg_fovComp_enable \"0\"\r\nseta cg_fovComp_fovscale \"1\"\r\nseta com_maxfps \"144\"","Community framing leaked after exit");
            File.WriteAllText(config,"seta cg_fov_user \"94\"\r\nseta cg_fovComp_enable \"1\"");
            fovSession.Restore();
            Verify(File.ReadAllText(config)=="seta cg_fov_user \"94\"\r\nseta cg_fovComp_enable \"0\"","Manual FOV change interfered with framing cleanup");
            File.WriteAllText(config,"seta cg_fov_user \"94\"");
            fovSession.Restore();
            Verify(File.ReadAllText(config)=="seta cg_fov_user \"94\"","Manual preference overwritten");
            File.WriteAllText(config,"seta r_lodBiasRigid \"-75.5\"\r\nseta cg_fov_user \"82\"");
            var renderOnly=new ModFov(lib.Home,null,65,true);
            File.WriteAllText(config,"seta r_lodBiasRigid \"-1000\"\r\nseta cg_fov_user \"94\"");
            renderOnly.Restore();
            Verify(File.ReadAllText(config)=="seta r_lodBiasRigid \"-75.5\"\r\nseta cg_fov_user \"94\"",
                "Rigid-distance fallback did not restore the previous bias or changed the LAN camera");
            File.WriteAllText(config,"seta r_lodBiasRigid \"-200\"");
            renderOnly.Restore();
            Verify(File.ReadAllText(config)=="seta r_lodBiasRigid \"-200\"","Manual bias adjustment was lost");
            string graphics=Path.Combine(lib.Game,"d3d9.dll");
            foreach(string dll in new[]{null,"DXVK","T4M %s\\%s\\mod_ex.ff\0cg_fov_user\0"})
            foreach(var stock in lib.Maps.Where(x=>x.Stock))
            {
                if(dll==null) File.Delete(graphics);
                else File.WriteAllText(graphics,dll);
                bool t4m=dll!=null && dll.StartsWith("T4M");
                foreach(int fov in new[]{65,93,110,120})
                {
                    string args=lib.StartInfo(stock,PlayMode.Solo,null,fov).Arguments;
                    Verify(args==prefix+" +set logfile 2 +set com_startupIntroPlayed 1"+(fov==65 && !t4m?"":" +set fs_game mods/summoning_key_camera")+
                        (t4m?" +set sk_fov 65"+ModFov.Arguments(fov,65):" +set sk_fov "+fov)+" +map "+stock.Id,"Original FOV launch: "+stock.Id);
                    Verify(!t4m || args.Contains(" +set cg_fov_user "+fov+" "),"T4M did not receive the slider value: "+stock.Id);
                    Verify(lib.LogPaths(stock,fov).All(path=>path.Contains(fov==65 && !t4m?"\\main\\":"\\mods\\summoning_key_camera\\")),"Wrong auto-exit path");
                }
                Verify(lib.StartInfo(stock,PlayMode.Menu).Arguments==prefix,"Open menu must not launch a level");
            }
            var home=new LanAdapter("home","Wi-Fi",IPAddress.Parse("192.168.1.8"),false);
            var remote=new LanAdapter("vpn","ZeroTier",IPAddress.Parse("10.147.17.8"),true);
            var lan=new LanOptions(remote,2);
            foreach(PlayMode mode in Enum.GetValues(typeof(PlayMode)))
            {
                string launch=lib.StartInfo(lib.Maps.First(x=>x.Stock),mode,lan,steamName:SteamPlayer.Read(lib.Steam,202)).Arguments;
                Verify(launch.Contains(" +set name \"Night Owl\"") && !launch.Contains("Frost Runner"),"Wrong scoreboard name: "+mode);
            }
            bool stale=false;
            try {lan.Validate(new[]{home});} catch(InvalidOperationException){stale=true;}
            Verify(stale,"Stale adapter allowed");
            lan.Validate(new[]{home,remote});
            Verify(!LanAdapter.Usable(IPAddress.Loopback) && !LanAdapter.Usable(IPAddress.Parse("169.254.8.9")) &&
                !LanAdapter.Usable(IPAddress.IPv6Loopback),"Unusable LAN address offered");
            Verify(LanAdapter.Provider("Famatech Radmin VPN Ethernet Adapter")=="Radmin" &&
                LanAdapter.Provider("ZeroTier One Virtual Port")=="ZeroTier" &&
                LanAdapter.Provider("Tailscale Tunnel")==null,"Incorrect virtual network support");
            foreach(var mode in new[]{PlayMode.HostLan,PlayMode.JoinLan})
            {
                string kinoLan=lib.StartInfo(kino,mode,lan).Arguments;
                Verify(kinoLan.StartsWith(kinoPrefix+" ") && !kinoLan.Contains("cg_fov") && !kinoLan.Contains("cg_gun"),"Kino LAN launch changed");
                string cmd=lib.StartInfo(map,mode,lan).Arguments;
                Verify(cmd.StartsWith(prefix+" +set fs_game mods/map_pack ") && !cmd.Contains("+map ") && !cmd.Contains("sk_solo"),"Co-op must load the mod, not a solo map");
                Verify(cmd.Contains("+set net_ip 10.147.17.8 ") && !cmd.Contains("main_online") &&
                    !cmd.Contains("xsigninlive") && !cmd.Contains("HostOnline"),"Not using private LAN");
                if(mode==PlayMode.HostLan) Verify(cmd.Contains("+xstartpublicpartyhost") && cmd.Contains("+set ui_mapname hallway") &&
                    cmd.Contains("+systemlink 1") && cmd.Contains("+set net_port 28960 "),"Host setup");
                if(mode==PlayMode.JoinLan) Verify(cmd.Contains("+set ui_netSource 0 +openmenu pc_join_unranked") &&
                    cmd.Contains("+set net_port 28961 ") && !cmd.Contains("partyhost"),"Join browser");
                string original=lib.StartInfo(lib.Maps.First(x=>x.Stock),mode,lan).Arguments;
                Verify(!original.Contains("+devmap") && !original.Contains("+map ") && !original.Contains("com_startupIntroPlayed") &&
                    !original.Contains("sk_") && !original.Contains(FieldOfView.Mod) && !cmd.Contains("sk_") && !cmd.Contains(FieldOfView.Mod),"Stock co-op used the solo camera or map");
            }
            for(int i=2;i<=4;i++)
                Verify(lib.StartInfo(map,PlayMode.JoinLan,new LanOptions(home,i)).Arguments.Contains("+set net_ip 192.168.1.8 +set net_port "+(28959+i)+" "),"Guest slot");
            Verify(!lib.StartInfo(map,PlayMode.Solo,lan).Arguments.Contains("net_ip"),"Solo received LAN settings");
            string first=Library.MatchCode(map);
            FileAt(second,"hallway.ff","new");
            Verify(first!=Library.MatchCode(map),"Same-sized build change must be detected");
            Verify(lib.Maps.Count(x=>x.Issue!=null)==3,"Broken folders are not playable");
            foreach(var bad in lib.Maps.Where(x=>x.Issue!=null))
            {
                bool denied=false;
                try {lib.StartInfo(bad,PlayMode.Solo);} catch(InvalidOperationException){denied=true;}
                Verify(denied,"Incomplete map launched");
            }
            File.Delete(Path.Combine(second,"hallway.ff"));
            bool removed=false;
            try {lib.StartInfo(map,PlayMode.Solo);} catch(FileNotFoundException){removed=true;}
            Verify(removed,"Removed map launched");
            File.Delete(lib.Steam);
            Verify(lib.SetupIssue!=null,"Missing client not detected");
            Console.WriteLine("Fixture checks passed.");
        }
        static byte[] TestModel(string name)
        {
            var data=new byte[320];
            using(var writer=new BinaryWriter(new MemoryStream(data)))
            {
                writer.Write(-1);
                writer.Write(new byte[]{1,1,3,0});
                writer.BaseStream.Position=32;
                writer.Write(-1L);
                writer.Write(300f);writer.Write((ushort)2);
                writer.BaseStream.Position=68;
                writer.Write(1200f);writer.Write((ushort)1);writer.Write((ushort)2);
                writer.BaseStream.Position=92;writer.Write((byte)1);
                writer.BaseStream.Position=192;writer.Write(84f);writer.Write((ushort)2);
                writer.BaseStream.Position=228;writer.Write(Encoding.ASCII.GetBytes(name));
            }
            return data;
        }
        static void VisibilityChecks(string root)
        {
            var map=new Entry{Folder=Path.Combine(root,"Custom map"),Mod="Custom map",Id="zombie_trial"};
            Directory.CreateDirectory(map.Folder);
            string path=Path.Combine(map.Folder,"zombie_trial_patch.ff");
            var broken=TestModel("zombie_vending_jugg");
            broken[74]=6;
            byte[] zone=new byte[36].Concat(TestModel("bo1_zombie_vending_doubletap_on"))
                .Concat(TestModel("zombie_3rd_perk_bottle_jugg")).Concat(broken)
                .Concat(TestModel("bo2_p6_zm_vending_electric_cherry_off")).ToArray();
            BitConverter.GetBytes(zone.Length-36).CopyTo(zone,0);
            using(var stream=File.Create(path)) PerkVisibility.WriteZone(stream,zone);
            var original=File.ReadAllBytes(path);
            Verify(PerkVisibility.Prepare(new Entry{Folder=map.Folder,Id=map.Id})==0 &&
                File.ReadAllBytes(path).SequenceEqual(original),"Stock map was modified");
            FileAt(map.Folder,"mod_ex.ff","custom extension");
            FileAt(map.Folder,"zombie_trial.ff","unsupported format");
            Verify(PerkVisibility.Prepare(map)==2,"Did not find both valid machine variants");
            Verify(PerkVisibility.Prepare(map)==2 && Directory.GetFiles(map.Folder,"*.bak").Length==1,
                "Recovery failed after an interrupted solo session");
            var expected=(byte[])zone.Clone();
            foreach(int offset in new[]{36+68,36+3*320+68}) BitConverter.GetBytes(1000000f).CopyTo(expected,offset);
            using(var stream=File.OpenRead(path))
            {
                var adjusted=PerkVisibility.ReadZone(stream);
                Verify(adjusted.SequenceEqual(expected) && PerkVisibility.Extend(adjusted)==0,
                    "Unexpected changes outside the last machine cutoffs, or patch not idempotent");
            }
            PerkVisibility.Restore(map);
            Verify(File.ReadAllBytes(path).SequenceEqual(original) && !Directory.GetFiles(map.Folder,"*.bak").Any() &&
                File.ReadAllText(Path.Combine(map.Folder,"mod_ex.ff"))=="custom extension","Original map not restored");
            var damaged=(byte[])original.Clone();
            damaged[damaged.Length-1]^=1;
            File.WriteAllBytes(path,damaged);
            Verify(PerkVisibility.Prepare(map)==0 && File.ReadAllBytes(path).SequenceEqual(damaged),"Invalid file modified");
            File.WriteAllBytes(path,original);
            PerkVisibility.Prepare(map);
            File.WriteAllText(path,"map update");
            bool refused=false;
            try {PerkVisibility.Restore(map);} catch(IOException){refused=true;}
            Verify(refused && File.ReadAllText(path)=="map update" &&
                File.ReadAllBytes(Directory.GetFiles(map.Folder,"*.bak").Single()).SequenceEqual(original),
                "An intervening map update or its original backup was lost");
            Console.WriteLine("Perk visibility: final mesh only, unsupported files, recovery and update conflicts passed.");
        }
        const string Loaded="LOADING... maps/nazi_zombie_backrooms.d3dbsp\r\nCL_InitCGame:  0.06 seconds\r\n";
        const string Tag="test-launch";
        const string Marker="      dvar set sk_launch "+Tag+"\r\n";
        const string Left="Disconnecting: Disconnected from server\r\n      dvar set sv_disableClientConsole 0\r\n----- Server Shutdown -----\r\n";
        const string Menu="Unloaded fastfile nazi_zombie_backrooms\r\nLoading fastfile ui\r\nLoading fastfile 'ui'\r\n";
        const string Ready="Controller #0 signed in locally\r\nSave Message First Frame Shown: 9743\r\n";
        const string LostDevice="DB_BeginRecoverLostDevice()...\r\nR_ReleaseWorld()...\r\n";
        static void SessionChecks(string root)
        {
            var attempt=new Attempt(new RecordingSettings());
            Verify(attempt.Observe(0,false,0,true,0)==RecordingAction.None &&
                attempt.Observe(200,true,1500,true,4)==RecordingAction.None &&
                attempt.Observe(400,true,1700,true,4)==RecordingAction.Start,"Start only on advancing gameplay");
            Verify(attempt.Observe(420,true,1700,true,5)==RecordingAction.None &&
                attempt.Observe(490,true,1700,true,4)==RecordingAction.Pause &&
                attempt.Observe(6000,true,1700,true,4)==RecordingAction.None &&
                attempt.Observe(6020,true,1710,true,4)==RecordingAction.None &&
                attempt.Observe(6230,true,1920,true,4)==RecordingAction.Resume,"A pause or cancelled restart must keep the same file");
            Verify(attempt.Observe(6350,true,1920,true,4)==RecordingAction.Pause &&
                attempt.Observe(6430,true,50,true,4)==RecordingAction.Stop &&
                attempt.Observe(6500,true,70,false,4)==RecordingAction.None &&
                attempt.Observe(6720,true,290,true,4)==RecordingAction.Start &&
                attempt.Observe(6900,false,0,true,0)==RecordingAction.Stop &&
                attempt.Observe(6950,false,0,true,0)==RecordingAction.None,"Same-map restart or quit did not finalize exactly once");
            foreach(int initial in new[]{0,4})
            {
                var fast=new Attempt(new RecordingSettings());
                int next=initial^4;
                fast.Observe(0,true,5000,true,initial);
                Verify(fast.Observe(200,true,5200,true,initial)==RecordingAction.Start &&
                    fast.Observe(300,true,5200,true,initial)==RecordingAction.Pause &&
                    fast.Observe(3000,true,5400,true,next)==RecordingAction.Stop &&
                    fast.Observe(3015,true,5415,true,next)==RecordingAction.None &&
                    fast.Observe(3030,true,5430,true,next)==RecordingAction.None &&
                    fast.Observe(3200,true,5600,true,next)==RecordingAction.Start &&
                    fast.Observe(3400,true,5800,true,next|1)==RecordingAction.None &&
                    fast.Observe(3600,true,6000,true,initial)==RecordingAction.Stop,
                    "Fast restart with an advancing clock must split once in either direction");
            }
            var continuous=new Attempt(new RecordingSettings{SplitRestarts=false,PauseMenus=false,BufferMs=0});
            continuous.Observe(0,true,10,true,0);
            Verify(continuous.Observe(10,true,20,true,0)==RecordingAction.Start &&
                continuous.Observe(900,true,20,true,0)==RecordingAction.None &&
                continuous.Observe(1200,true,25,true,4)==RecordingAction.Pause &&
                continuous.Observe(1400,false,0,false,0)==RecordingAction.None &&
                continuous.Observe(2200,true,50,true,4)==RecordingAction.None &&
                continuous.Observe(2250,true,100,true,4)==RecordingAction.Resume && continuous.Recording,
                "One-file mode must include pauses but exclude level reloads when selected");
            string path=Path.Combine(root,"console.log");
            File.WriteAllText(path,"logfile opened on previous session\n"+Marker+Loaded+Left+Menu+Ready);
            var log=new MatchLog(path,"nazi_zombie_backrooms",Tag);
            Verify(!log.ReturnedToMenu() && !log.Identified,"Stale log");
            File.WriteAllText(path,"\nlogfile opened on current session\n      sk_launch \""+Tag+"\"\n"+Menu+Left+Menu+Ready);
            Verify(!log.ReturnedToMenu(),"Startup is not a map exit");
            Verify(log.Identified,"Quoted session marker not detected");
            File.AppendAllText(path,Loaded.Replace("backrooms","factory")+Left+Menu+Ready);
            Verify(!log.ReturnedToMenu(),"A different map was played");
            File.AppendAllText(path,Loaded+"menu_map_nazi_zombie_backrooms\n");
            Verify(!log.ReturnedToMenu() && log.InMatch,"Pause menu");
            File.AppendAllText(path,Left+"------ Server Initialization ------\n"+Menu+Ready+Loaded);
            Verify(!log.ReturnedToMenu() && log.InMatch,"Restart");
            File.AppendAllText(path,Left+Menu);
            Verify(!log.ReturnedToMenu(),"UI loading is too early to close the game");
            File.AppendAllText(path,LostDevice);
            Verify(!log.ReturnedToMenu() && log.StalledCandidate,"Renderer recovery is not a completed menu");
            File.AppendAllText(path,"Controller #0 signed in loc");
            Verify(!log.ReturnedToMenu(),"Partial write");
            File.AppendAllText(path,"ally\r\n");
            Verify(log.ReturnedToMenu() && !log.StalledCandidate,"Completed disconnect");
            File.AppendAllText(path,"quitting...\n");
            Verify(!log.ReturnedToMenu(),"Already exiting");
            File.AppendAllText(path,Loaded+Left+Menu+LostDevice+Loaded);
            Verify(!log.ReturnedToMenu() && !log.StalledCandidate && log.InMatch,"Restart must cancel renderer recovery");
            File.AppendAllText(path,Left+Menu.Replace("nazi_zombie_backrooms","unrelated")+LostDevice+Ready);
            Verify(!log.ReturnedToMenu() && !log.StalledCandidate,"Wrong level unloaded");
            File.AppendAllText(path,Loaded+"----- Server Shutdown -----\r\n"+Menu+Ready);
            Verify(!log.ReturnedToMenu(),"Server shutdown without a player disconnect");

            // Use a disposable test window instead of Steam or WaW.
            string ready=Path.Combine(root,"ready");
            var info=new ProcessStartInfo(Application.ExecutablePath,"--session-window \""+ready+"\""){UseShellExecute=false};
            var library=new Library(root,Path.Combine(root,"Steam Client","steam.exe"));
            library.Game=Path.Combine(root,"WaW");
            var entry=new Entry{Id="nazi_zombie_backrooms",Mod="nazi_zombie_backrooms"};
            string[] paths=library.LogPaths(entry).ToArray();
            foreach(string file in paths) Directory.CreateDirectory(Path.GetDirectoryName(file));
            foreach(string file in paths)
            using(var session=new GameSession(Process.Start(info),GameSession.CreateLogs(library,entry,Tag)))
            {
                Verify(SpinWait.SpinUntil(()=>File.Exists(ready),5000),"Test window startup");
                string other=paths.Single(p=>p!=file);
                File.WriteAllText(other,"logfile opened on another launch\n"+Marker.Replace(Tag,"unrelated")+Loaded+Left+Menu+Ready);
                session.Poll();
                Verify(!session.ReturnToManager,"Accepted a different launch in the other log");
                File.WriteAllText(file,"logfile opened on receiver session\n"+Marker+Loaded);
                session.Poll();
                Verify(!session.Closing && !session.Exited,"Premature game close");
                File.AppendAllText(file,Left+Menu);
                session.Poll();
                Verify(!session.Closing && !session.Exited,"Closed during UI load");
                File.AppendAllText(file,Ready);
                Verify(SpinWait.SpinUntil(()=>{session.Poll();return session.Closing;},3000),"Window unavailable");
                Verify(SpinWait.SpinUntil(()=>session.Exited,4000) && session.ExitCode==0,"Normal window close");
                Verify(File.Exists(ready+".closed"),"Form did not close normally");
                Verify(!session.Recovered && session.ReturnToManager,"Normal exit incorrectly treated as a hang");
                File.Delete(ready);
                File.Delete(ready+".closed");
            }
            using(var session=new GameSession(Process.Start(info),new MatchLog(path,"nazi_zombie_backrooms",Tag)))
            {
                Verify(SpinWait.SpinUntil(()=>File.Exists(ready),5000),"Recovery test window startup");
                File.WriteAllText(path,"logfile opened on stalled session\n"+Marker+Loaded+Left+Menu+LostDevice);
                session.Poll();
                var elapsed=Stopwatch.StartNew();
                Verify(!session.Closing && !session.Exited,"Closed during device recovery");
                while(!session.Exited && elapsed.ElapsedMilliseconds<7500)
                {
                    Thread.Sleep(100);
                    session.Poll();
                }
                Verify(session.Exited && session.Recovered && session.ReturnToManager &&
                    elapsed.ElapsedMilliseconds>=4900,"Stalled game recovery");
            }
            Console.WriteLine("Map exit, stale log, startup, pause, restart, partial write and normal process close passed.");
        }
        static void TestWindow(string marker)
        {
            using(var window=new Form {Opacity=0,Text=Application.ProductName+" test receiver"})
            using(var timeout=new System.Windows.Forms.Timer {Interval=10000})
            {
                window.Shown+=delegate{File.WriteAllText(marker,"ready");};
                window.FormClosed+=delegate{if (File.Exists(marker)) File.WriteAllText(marker+".closed","closed");};
                timeout.Tick+=delegate{window.Close();};
                timeout.Start();
                Application.Run(window);
            }
        }
        static ContextMenuStrip CheckMenu(Manager main)
        {
            var popup=main.LocationsMenu();
            int count=popup.Items.Count;
            for(int i=0;i<3;i++)
            {
                bool clicked=false;
                var probe=popup.Items.Add("Check selection",null,delegate{clicked=true;});
                popup.Opacity=0;
                popup.Show(Point.Empty);
                try
                {
                    if (i==1) popup.Close(ToolStripDropDownCloseReason.Keyboard);
                    else probe.PerformClick();
                    Verify(clicked==(i!=1) && !popup.Visible,"Folder menu did not finish closing");
                    Verify(!popup.IsDisposed,"Menu disposed before WinForms completed the close");
                    Verify(count==main.LocationsMenu().Items.Count,"Folder menu duplicated items");
                }
                finally {if (popup.Visible) popup.Close();}
            }
            Console.WriteLine("Folder menu click, dismiss and reopen passed.");
            return popup;
        }
        [System.Runtime.InteropServices.DllImport("obs.dll")] static extern IntPtr obs_get_source_by_name(string name);
        [System.Runtime.InteropServices.DllImport("obs.dll")] static extern IntPtr obs_data_create_from_json(string json);
        [System.Runtime.InteropServices.DllImport("obs.dll")] static extern void obs_source_update(IntPtr source,IntPtr data);
        [System.Runtime.InteropServices.DllImport("obs.dll")] static extern void obs_data_release(IntPtr data);
        [System.Runtime.InteropServices.DllImport("obs.dll")] static extern void obs_source_release(IntPtr source);
        static void Card(uint color)
        {
            IntPtr source=obs_get_source_by_name("World at War");
            IntPtr settings=obs_data_create_from_json("{\"color\":"+color+"}");
            try {obs_source_update(source,settings);}
            finally {obs_data_release(settings);obs_source_release(source);}
        }
        static void RecordingChecks(string root)
        {
            string data=Path.Combine(root,"Recorder");
            var defaults=RecordingSettings.Load(data);
            string chosen=defaults.Resolve(id=>id=="obs_x264" || id=="av1_texture_amf");
            var options=defaults.VideoOptions(chosen);
            Verify(chosen=="av1_texture_amf" && defaults.Width==2560 && defaults.Height==1440 && defaults.Fps==60 &&
                (int)options["cqp"]==18 && (string)options["preset"]=="quality","Existing AMD recording quality changed");
            string cpu=defaults.Resolve(id=>id=="obs_x264");
            Verify((string)defaults.VideoOptions(cpu)["rate_control"]=="CRF","Automatic CPU selection did not map quality to CRF");
            var custom=new RecordingSettings{Width=1280,Height=720,Fps=30,Encoder="obs_nvenc_h264_tex",Preset="P4",
                Rate="VBR",Bitrate=5500,MaxBitrate=8000,Keyframe=3,BFrames=2,Volume=80,DateFirst=true,
                Profile="Main",Multipass="Two passes / full",Lookahead="Off",Adaptive="On",AudioOffset=-30,
                Folder=Path.Combine(data,"My videos \u2605"),Container="MP4",Channels=1,SampleRate=44100};
            custom.Save(data);
            var saved=SoloRecording.Unpack(SoloRecording.Pack(RecordingSettings.Load(data)));
            options=saved.VideoOptions(saved.Encoder);
            Verify(saved.Folder==custom.Folder && saved.SampleRate==44100 && saved.Volume==80 &&
                saved.FileName("sample",new DateTime(2026,1,2)).EndsWith(" sample.mp4") &&
                (int)options["bitrate"]==5500 && (int)options["max_bitrate"]==8000 &&
                (string)options["preset"]=="p4" && (int)options["bf"]==2 && (string)options["profile"]=="main" &&
                (string)options["multipass"]=="fullres" && !(bool)options["lookahead"] && (bool)options["adaptive_quantization"] &&
                saved.AudioOffset==-30,"Settings changed in storage or worker handoff");
            bool unavailable=false;
            try {saved.Resolve(id=>id=="obs_x264");} catch(InvalidOperationException){unavailable=true;}
            Verify(unavailable,"Explicit hardware choice silently switched to software");
            foreach(var invalid in new[]{new RecordingSettings{Width=1279},new RecordingSettings{Fps=0},
                new RecordingSettings{Encoder="unlisted"},new RecordingSettings{Folder=@"..\Other"},
                new RecordingSettings{AudioCodec="Opus",SampleRate=44100},
                new RecordingSettings{Encoder="obs_qsv11_v2",Preset="TU4",Rate="VBR",Bitrate=6000,MaxBitrate=4000}})
            {
                bool rejected=false;
                try {invalid.Save(data);} catch(InvalidDataException){rejected=true;}
                Verify(rejected && RecordingSettings.Load(data).Folder==custom.Folder,"Invalid settings replaced a working profile");
            }
            using(var dialog=new RecordingDialog(data,saved,1))
            {
                dialog.ShowInTaskbar=false;dialog.Opacity=0;dialog.Show();
                var fields=dialog.Controls.OfType<Panel>().SelectMany(panel=>panel.Controls.Cast<Control>()).ToArray();
                Func<string,ComboBox> combo=label=>fields.OfType<ComboBox>().Single(box=>box.AccessibleName==label);
                Func<string,ActionButton> click=label=>dialog.Controls.OfType<ActionButton>().Single(b=>b.Text==label);
                Verify(combo("Encoder preset").Text=="P4" && combo("Resolution").Text=="1280 x 720","Saved profile did not populate recording controls");
                combo("Encoder").SelectedItem=RecordingSettings.Encoders["obs_qsv11_v2"];
                combo("Encoder preset").SelectedItem="TU3";
                click("Save").PerformClick();
                var changed=RecordingSettings.Load(data);
                Verify(changed.Encoder=="obs_qsv11_v2" && (string)changed.VideoOptions(changed.Encoder)["target_usage"]=="TU3" &&
                    changed.Folder==custom.Folder,"Dialog did not save the selected Quick Sync preset");
            }
            defaults.Folder=@"D:\Recordings\Summoning Key";
            using(var dialog=new RecordingDialog(data,defaults,1))
            {
                dialog.ShowInTaskbar=false;dialog.Opacity=0;dialog.Show();
                foreach(string tab in new[]{"Video","Audio and files","Capture","Advanced"})
                {
                    dialog.Controls.OfType<ActionButton>().Single(b=>b.Text==tab).PerformClick();
                    using(var frame=new Bitmap(dialog.Width,dialog.Height))
                    {
                        dialog.DrawToBitmap(frame,new Rectangle(Point.Empty,frame.Size));
                        var origin=dialog.PointToScreen(Point.Empty);
                        using(var client=frame.Clone(new Rectangle(origin.X-dialog.Left,origin.Y-dialog.Top,
                            dialog.ClientSize.Width,dialog.ClientSize.Height),frame.PixelFormat))
                            client.Save("Recording-"+tab+".png");
                    }
                }
                dialog.Controls.OfType<ActionButton>().Single(b=>b.Text=="Reset defaults").PerformClick();
                dialog.Controls.OfType<ActionButton>().Single(b=>b.Text=="Cancel").PerformClick();
                Verify(RecordingSettings.Load(data).Encoder=="obs_qsv11_v2","Cancel should discard defaults");
            }
            Console.WriteLine("Recording profile persistence, menu, encoder mapping, validation and cancellation passed.");
        }
        static void RecordSample(string folder)
        {
            using(var obs=new ObsStudio(new RecordingSettings()))
            {
                obs.Initialize(true);
                obs.SetSource("color_source_v3",new {width=2560,height=1440,color=0xff3040b0u});
                Thread.Sleep(400);
                Verify(obs.Capturing,"No OBS video source");
                var attempt=new Attempt(obs.Settings);
                int saved=0;
                Action<long,int,int> sample=(now,time,flags)=>SoloRecording.Apply(obs,
                    attempt.Observe(now,true,time,obs.Capturing,flags),folder,"test",ref saved);
                sample(0,1000,4);
                sample(200,1200,4);
                Thread.Sleep(1400);
                sample(1600,2600,4);
                Card(0xffffffff); // White represents a menu and must never reach the file.
                Thread.Sleep(85);
                sample(1685,2600,4);
                Thread.Sleep(1600);
                Card(0xff20a030);
                sample(3285,2600,4);
                Thread.Sleep(obs.Settings.BufferMs+30);
                sample(3465,2780,4);
                Thread.Sleep(1200);
                sample(4665,3980,4);
                sample(4750,3980,4);
                Thread.Sleep(200);
                // A confirmed fast_restart switches servers without rewinding the clock.
                sample(4950,4000,0);
                Verify(saved==1 && !obs.Active,"The first file was not finalized on fast restart");
                Card(0xffcc3020);
                sample(4965,4015,0);
                Thread.Sleep(200);
                sample(5165,4215,0);
                Verify(obs.Active,"Recording did not restart after the pause buffer cleared");
                Thread.Sleep(1200);
                SoloRecording.Apply(obs,attempt.Observe(6365,false,0,false,0),folder,"test",ref saved);
                Verify(saved==2 && Directory.GetFiles(folder,"test *.mkv").Length==2,"Expected separate MKVs for both attempts");
            }
        }
        [STAThread]
        public static void Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--test-recording"){Environment.ExitCode=SoloRecording.Run(true);return;}
            if(args.Length==3 && args[0]=="--screenshots")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var library=new Library(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                using(var main=new Manager(library))
                {
                    main.CreateControl();
                    var map=library.Maps.Single(m=>m.Id==args[1] && m.Issue==null);
                    main.List.SelectedItem=map;
                    Verify(library.SetupIssue==null && library.Warnings.Count==0,"Resolve library warnings before capturing.");
                    Verify(library.Maps.All(m=>m.Stock || m.Cover!="custom"),"Wait for the installed map artwork to load.");
                    Console.WriteLine(main.Banner.AccessibleName);
                    SaveLibrary(main,"LibraryPreview.png");
                }
                SaveBrowser(library,args[2]);
                return;
            }
            if(args.Length==2 && args[0]=="--obs-sample"){RecordSample(args[1]);return;}
            if(args.Length==1 && args[0]=="--obs")
            {
                var directory=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"sk-obs-"+Guid.NewGuid().ToString("N")));
                try
                {
                    var info=SoloRecording.Prepare(directory.FullName,"--obs-sample \""+Environment.CurrentDirectory+"\"");
                    info.RedirectStandardError=info.RedirectStandardOutput=false;
                    using(var child=Process.Start(info))
                    {
                        child.WaitForExit();
                        Verify(child.ExitCode==0,"OBS sample recording failed.");
                    }
                }
                finally {directory.Delete(true);}
                return;
            }
            if(args.Length==1 && (args[0]=="--browse" || args[0]=="--refresh"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                var directory=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"sk-browse-"+Guid.NewGuid().ToString("N")));
                try {BrowseOnline(directory.FullName,args[0]=="--refresh");}
                finally {directory.Delete(true);}
                return;
            }
            if(args.Length==2 && args[0]=="--index-maps")
            {
                var items=MapIndex.Fetch(args[1],true,new Listing[0],CancellationToken.None,Console.WriteLine);
                if(args[1]==Listing.Repo)
                    items=MapIndex.Merge(items,MapIndex.Read(Encoding.UTF8.GetString(FieldOfView.Resource("maps.tsv"))));
                File.WriteAllLines(args[1]+".tsv",items.Select(x=>x.Row));
                Console.WriteLine(items.Count+" unique listings");
                return;
            }
            if(args.Length==1 && args[0]=="--install")
            {
                var directory=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"summoning-install-"+Guid.NewGuid().ToString("N")));
                try {WatchInstall(directory.FullName);}
                finally {directory.Delete(true);}
                return;
            }
            if(args.Length==1 && args[0]=="--ugx")
            {
                var directory=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ugx-preview-"+Guid.NewGuid().ToString("N")));
                try
                {
                    var catalog=new UgxCatalog(directory.FullName);
                    string recent=catalog.UpdateIndex(CancellationToken.None);
                    catalog.ReadIndex(recent);
                    var topic=catalog.All.Single(r=>r.Key=="ugx-11404");
                    var linked=UgxCatalog.ReadLink(topic.Url,CancellationToken.None);
                    Verify(linked.Author==topic.Author && linked.Title==topic.Title,"UGX author/title mismatch");
                    int photos=catalog.Fetch(topic,CancellationToken.None);
                    Verify(photos>0 && UgxCatalog.PublicCover(catalog.ReadCover(topic)),"No public preview from the linked release");
                    Console.WriteLine("UGX online: "+catalog.All.Count()+" releases, "+linked+" / "+photos+" preview(s)");
                }
                finally {directory.Delete(true);}
                return;
            }
            if (args.Length==2 && args[0]=="--session-window") {TestWindow(args[1]);return;}
            if (args.Length>0) {Console.WriteLine(String.Join("|",args)); return;}
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            var tmp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"summoning-check-"+Guid.NewGuid().ToString("N")));
            try
            {
                CatalogChecks(tmp.FullName); SourceChecks(tmp.FullName); InstallChecks(tmp.FullName); Fixtures(tmp.FullName);
                RecordingChecks(tmp.FullName); VisibilityChecks(tmp.FullName); SessionChecks(tmp.FullName); CoopChecks(tmp.FullName); DiscordChecks(); DownloadChecks(tmp.FullName);
                if(Directory.Exists(Path.Combine(Application.StartupPath,"7zip")))
                    PackageChecks(Directory.CreateDirectory(Path.Combine(tmp.FullName,"Package")).FullName);
                SampleLibrary(tmp.FullName);
            }
            finally {tmp.Delete(true);}
        }
        static void SampleLibrary(string root)
        {
            // Offline checks never use the player's own library or network settings.
            string sample=Path.Combine(root,"Preview");
            string steam=Path.Combine(sample,"Steam");
            string game=Path.Combine(steam,"steamapps","common","World at War");
            FileAt(steam,"steam.exe");
            FileAt(Path.Combine(steam,"steamapps"),"appmanifest_10090.acf","\"installdir\" \"World at War\"");
            FileAt(game,"CoDWaW.exe");
            Directory.CreateDirectory(Path.Combine(game,"main"));
            foreach(string name in new[]{"asylum","factory","prototype","sumpf"})
                FileAt(Path.Combine(game,"zone","english"),"nazi_zombie_"+name+".ff");
            var lib=new Library(sample,Path.Combine(steam,"steam.exe"));
            string mod=Path.Combine(lib.LocalMods,BackroomsBundle.Mod);
            FileAt(mod,"mod.ff");
            FileAt(mod,BackroomsBundle.Mod+".ff");
            using(var zip=ZipFile.Open(Path.Combine(mod,"example.iwd"),ZipArchiveMode.Create))
                zip.CreateEntry("mod.arena");
            lib.Scan();
            Verify(lib.Maps.Count==5 && lib.SetupIssue==null,"Sample library setup failed");
            foreach(var x in lib.Maps.Where(x=>x.Issue==null && lib.SetupIssue==null))
            {
                var info=lib.StartInfo(x,PlayMode.Solo);
                Console.WriteLine(info.Arguments);
                Verify(info.FileName==lib.Steam && !info.UseShellExecute && info.WorkingDirectory==Path.GetDirectoryName(lib.Steam),"Unexpected game launch target");
                if(x.Id=="nazi_zombie_backrooms")
                    Verify(info.Arguments=="-applaunch 10090 +set logfile 2 +set fs_game mods/nazi_zombie_backrooms +set sk_fov 110 +set "+EarlierName.Fov+" 110 +map nazi_zombie_backrooms","Backrooms launch mismatch");
                if(x.Id!="nazi_zombie_backrooms") continue;
                string graphics=Path.Combine(lib.Game,"d3d9.dll");
                File.WriteAllText(graphics,"cg_fov_user");
                foreach(int fov in new[]{65,80,110})
                    Verify(lib.StartInfo(x,PlayMode.Solo,null,fov).Arguments=="-applaunch 10090 +set logfile 2 +set fs_game mods/nazi_zombie_backrooms +set sk_fov 65 +set "+
                        EarlierName.Fov+" 65"+ModFov.Arguments(fov,65)+" +map nazi_zombie_backrooms","Backrooms FOV did not use T4M");
                File.Delete(graphics);
            }
            ContextMenuStrip locations;
            using(var main=new Manager(lib))
            {
                main.CreateControl();
                var sizes=new Dictionary<string,long>{
                    {"factory",74029440},{"prototype",47356128},{"asylum",65182304},{"sumpf",68465920},{"backrooms",61000443}
                };
                foreach(var item in lib.Maps) item.Bytes=sizes[item.Cover];
                main.List.SelectedItem=lib.Maps.Single(entry=>entry.Cover=="backrooms");
                Console.WriteLine("Selected gallery: "+main.Banner.AccessibleName);
                SaveLibrary(main,"Preview.png");
                Verify(main.List.Items.Count==lib.Maps.Count,"Initial list");
                main.Search.Text="nazi_zombie_factory";
                Verify(main.List.Items.Count==lib.Maps.Count(x=>x.Id=="nazi_zombie_factory"),"Search by identifier");
                Verify(main.CurrentActivity().details=="Der Riese","Presence follows selected title, not the file name");
                Verify(main.CurrentActivity().Image.Contains("zwr.gg/uploads/"),"Original map should use public map art");
                main.Search.Text="!unlikely-no-map!";
                Verify(main.List.Items.Count==0,"Empty state");
                Verify(main.CurrentActivity().state=="Browsing maps" && main.CurrentActivity().Image.EndsWith("SummoningKey.png"),
                    "Empty list clears the previous map and image");
                main.Search.Clear();
                Verify(main.List.Items.Count==lib.Maps.Count,"Reset search");
                locations=CheckMenu(main);
            }
            Verify(locations.IsDisposed,"Folder menu outlived the manager");
        }
        static void SaveLibrary(Manager main,string path)
        {
            using(var bmp=new Bitmap(main.ClientSize.Width,main.ClientSize.Height))
            {
                using(var g=Graphics.FromImage(bmp))
                {
                    using(var frame=new Bitmap(main.Width,main.Height))
                    {
                        main.DrawToBitmap(frame,new Rectangle(Point.Empty,main.Size));
                        g.DrawImageUnscaled(frame,-(main.Width-bmp.Width)/2,-(main.Height-bmp.Height)+(main.Width-bmp.Width)/2);
                    }
                    // Hidden forms don't include child HWNDs in DrawToBitmap.
                    using(var cover=new Bitmap(main.Banner.Width,main.Banner.Height))
                    using(var cg=Graphics.FromImage(cover))
                    {
                        main.Banner.Draw(cg);
                        g.DrawImageUnscaled(cover,main.Banner.Left,main.Banner.Top);
                    }
                    using(var slider=new Bitmap(main.Fov.Width,main.Fov.Height))
                    using(var sg=Graphics.FromImage(slider))
                    {
                        main.Fov.PaintSlider(sg);
                        g.DrawImageUnscaled(slider,main.Fov.Left,main.Fov.Top);
                    }
                    var record=main.Controls.OfType<CheckBox>().Single(c=>c.Text=="Record solo");
                    using(var face=new Bitmap(record.Width,record.Height))
                    {
                        record.DrawToBitmap(face,record.ClientRectangle);
                        g.DrawImageUnscaled(face,record.Left,record.Top);
                    }
                    foreach(var b in main.Controls.OfType<ActionButton>())
                    {
                        if(b.Text=="Map details" && !((Entry)main.List.SelectedItem).Community) continue;
                        Verify(main.ClientRectangle.Contains(b.Bounds),"Button outside the client area: "+b.Text);
                        using(var face=new Bitmap(b.Width,b.Height))
                        using(var bg=Graphics.FromImage(face))
                        {
                            b.PaintButton(bg);
                            g.DrawImageUnscaled(face,b.Left,b.Top);
                        }
                    }
                    for(int i=0;i<main.List.Items.Count && i*main.List.ItemHeight<main.List.Height;i++)
                    {
                        var r=new Rectangle(main.List.Left,main.List.Top+i*main.List.ItemHeight,main.List.Width,main.List.ItemHeight);
                        main.DrawRow(main.List,new DrawItemEventArgs(g,main.List.Font,r,i,i==main.List.SelectedIndex?DrawItemState.Selected:DrawItemState.None));
                    }
                }
                bmp.Save(path);
            }
        }
        static void SaveBrowser(Library lib,string query)
        {
            using(var browser=new MapBrowser(lib,1))
            {
                browser.Opacity=0;
                browser.ShowInTaskbar=false;
                browser.Show();
                var search=browser.Controls.OfType<TextBox>().Single();
                search.Text=query;
                var preview=browser.Controls.OfType<PictureBox>().Single();
                var results=browser.Controls.OfType<ListBox>().Single(b=>b.AccessibleName=="Map results");
                var update=browser.Controls.OfType<ActionButton>().Single(b=>b.Text=="Update listings" || b.Text=="Stop update");
                var clock=Stopwatch.StartNew();
                while((preview.Image==null || update.Text=="Stop update") && clock.ElapsedMilliseconds<90000)
                {
                    Application.DoEvents();
                    Thread.Sleep(30);
                }
                Verify(preview.Image!=null && update.Text=="Update listings","No completed source preview for "+query);
                Console.WriteLine("Browse maps: "+results.SelectedItem+" / "+preview.Image.Width+" x "+preview.Image.Height);
                search.Select(search.TextLength,0);
                using(var frame=new Bitmap(browser.Width,browser.Height))
                {
                    browser.DrawToBitmap(frame,new Rectangle(Point.Empty,frame.Size));
                    var origin=browser.PointToScreen(Point.Empty);
                    using(var client=frame.Clone(new Rectangle(origin.X-browser.Left,origin.Y-browser.Top,
                        browser.ClientSize.Width,browser.ClientSize.Height),frame.PixelFormat))
                        client.Save("CatalogPreview.png");
                }
                browser.Close();
            }
        }
    }
}
