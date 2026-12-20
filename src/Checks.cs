using System;
using System.IO;
using System.IO.Compression;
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
        static void CatalogChecks(string root)
        {
            var catalog=new UgxCatalog(Path.Combine(root,"Catalog"));
            string url="https://www.ugx-mods.com/forum/map-releases/29/blue-wood/999991/";
            string board="<h3 class=\"subject-topic-link\"><a href=\""+url+"\">Blue Wood V1.2</a></h3>"+
                "<span class=\"sub_info\">by <a href=\"/author\">A &amp; B</a></span>";
            catalog.ReadIndex(UgxCatalog.ParseBoard(board));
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
            Verify(hogwarts.Id=="Hogwarts" && hogwarts.Title=="Hogwarts" && hogwarts.Topic!=null &&
                hogwarts.Topic.Key=="ugx-11068" && hogwarts.Artwork.Single().Name=="images/ugx_mod_loadscreen_template.iwi",
                "UGX customization room, versioned release or loading artwork not handled");
            Verify(lib.Maps.Count==12 && lib.Maps.Count(x=>x.Stock)==4,"Deduplication and exclusion of non-map files: "+String.Join(", ",lib.Maps.Select(x=>x.Id)));
            Verify(lib.Warnings.Count==3 && lib.Warnings.Any(w=>w.Contains("Nested map")),"Scan diagnostics");
            Entry map=lib.Maps.Single(x=>x.Id=="hallway");
            Verify(map.Title=="The Hall","Arena title");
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
            Verify(map.SpawnFov==78 && solo.StartsWith(prefix+" +set fs_game mods/map_pack +set deadair_fov 110 +set cg_fov_user 91.666667 ") && solo.EndsWith(" +map hallway"),"Custom spawn angle not compensated");
            Verify(lib.StartInfo(map,PlayMode.Solo,null,93).Arguments.Contains(" +set deadair_fov 93 +set cg_fov_user 77.5 "),"Custom map lost selected FOV");
            Verify(!lib.StartInfo(map,PlayMode.Solo,null,65).Arguments.Contains("cg_fovComp"),"Stock framing received a wide-angle correction");
            const string framing="|+set|cg_fov_default|65|+set|cg_fovCompMax|120|+set|cg_gun_fovcomp_x|-5.5|+set|cg_gun_fovcomp_y|0|+set|cg_gun_fovcomp_z|-1.222222|+set|cg_fovComp_fovscale|0|+set|cg_fovComp_enable|1";
            // Have a local test receiver parse the same Windows argument vector without starting a game.
            var info=lib.StartInfo(map,PlayMode.Solo);
            Verify(info.FileName==lib.Steam && !info.UseShellExecute && info.WorkingDirectory==steam,"Steam launch target");
            info.FileName=Application.ExecutablePath;
            info.RedirectStandardOutput=true;
            using(var child=System.Diagnostics.Process.Start(info))
            {
                string received=child.StandardOutput.ReadToEnd().Trim();
                child.WaitForExit();
                Verify(child.ExitCode==0 && received=="-applaunch|10090|+set|fs_game|mods/map_pack|+set|deadair_fov|110|+set|cg_fov_user|91.666667"+framing+"|+map|hallway",
                    "Windows argument handling: "+received);
            }
            Verify(lib.StartInfo(map,PlayMode.Menu).Arguments==prefix+" +set fs_game mods/map_pack","Mod menu");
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
            string popup=SoloQuit.Prepare(kino,PlayMode.Solo);
            Verify(File.Exists(popup) && SoloQuit.Prepare(kino,PlayMode.Solo)==popup,"Kino solo menu not installed");
            SoloQuit.Prepare(kino,PlayMode.HostLan);
            Verify(!File.Exists(popup) && Library.MatchCode(kino)==originalCode,"Solo popup changed the co-op map code");
            File.WriteAllText(popup,"other mod extension");
            Verify(SoloQuit.Prepare(kino,PlayMode.Solo)==null,"Existing mod extension not respected");
            SoloQuit.Remove(popup);
            Verify(File.ReadAllText(popup)=="other mod extension","Another mod extension was deleted");
            string customPopup=SoloQuit.Prepare(map,PlayMode.Solo);
            Verify(File.Exists(customPopup),"New custom map missing solo quit");
            SoloQuit.Prepare(map,PlayMode.JoinLan);
            Verify(!File.Exists(customPopup),"New custom map kept solo quit for LAN");
            Verify(SoloQuit.Prepare(lib.Maps.First(x=>x.Stock),PlayMode.Solo)==null,"Stock map received third-party menu");
            var kinoInfo=lib.StartInfo(kino,PlayMode.Solo);
            kinoInfo.FileName=Application.ExecutablePath;
            kinoInfo.RedirectStandardOutput=true;
            using(var child=Process.Start(kinoInfo))
            {
                string received=child.StandardOutput.ReadToEnd().Trim();
                child.WaitForExit();
                Verify(child.ExitCode==0 && received=="-applaunch|10090|+set|fs_game|mods/Kino Rezurrection 1.06|+set|deadair_fov|110|+set|cg_fov_user|100.704225"+framing+"|+map|d",
                    "Mod folder must be one Windows argument: "+received);
            }
            Verify(lib.LogPaths(kino).Contains(Path.Combine(kinoDir,"console.log")),"Spaced mod log path");
            string kinoPrefix=prefix+" +set fs_game \"mods/Kino Rezurrection 1.06\"";
            Verify(lib.StartInfo(kino,PlayMode.Menu).Arguments==kinoPrefix,"Mod menu did not quote the folder");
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
            foreach(var stock in lib.Maps.Where(x=>x.Stock))
            {
                foreach(int fov in new[]{65,93,110,120})
                {
                    string args=lib.StartInfo(stock,PlayMode.Solo,null,fov).Arguments;
                    Verify(args==prefix+" +set logfile 2 +set com_startupIntroPlayed 1"+(fov==65?"":" +set fs_game mods/deadair_camera")+
                        " +set deadair_fov "+fov+" +map "+stock.Id,"Original FOV launch: "+stock.Id);
                    Verify(lib.LogPaths(stock,fov).All(path=>path.Contains(fov==65?"\\main\\":"\\mods\\deadair_camera\\")),"Wrong auto-exit path");
                }
                Verify(lib.StartInfo(stock,PlayMode.Menu).Arguments==prefix,"Open menu must not launch a level");
            }
            var home=new LanAdapter("home","Wi-Fi",IPAddress.Parse("192.168.1.8"),false);
            var remote=new LanAdapter("vpn","ZeroTier",IPAddress.Parse("10.147.17.8"),true);
            var lan=new LanOptions(remote,2);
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
                Verify(cmd.StartsWith(prefix+" +set fs_game mods/map_pack ") && !cmd.Contains("+map "),"Co-op must load the mod, not a solo map");
                Verify(cmd.Contains("+set net_ip 10.147.17.8 ") && !cmd.Contains("main_online") &&
                    !cmd.Contains("xsigninlive") && !cmd.Contains("HostOnline"),"Not using private LAN");
                if(mode==PlayMode.HostLan) Verify(cmd.Contains("+xstartpublicpartyhost") && cmd.Contains("+set ui_mapname hallway") &&
                    cmd.Contains("+systemlink 1") && cmd.Contains("+set net_port 28960 "),"Host setup");
                if(mode==PlayMode.JoinLan) Verify(cmd.Contains("+set ui_netSource 0 +openmenu pc_join_unranked") &&
                    cmd.Contains("+set net_port 28961 ") && !cmd.Contains("partyhost"),"Join browser");
                string original=lib.StartInfo(lib.Maps.First(x=>x.Stock),mode,lan).Arguments;
                Verify(!original.Contains("+devmap") && !original.Contains("+map ") && !original.Contains("com_startupIntroPlayed") &&
                    !original.Contains("deadair_") && !cmd.Contains("deadair_"),"Stock co-op used the solo camera or map");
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
        const string Loaded="LOADING... maps/nazi_zombie_backrooms.d3dbsp\r\nCL_InitCGame:  0.06 seconds\r\n";
        const string Tag="test-launch";
        const string Marker="      dvar set deadair_launch "+Tag+"\r\n";
        const string Left="Disconnecting: Disconnected from server\r\n      dvar set sv_disableClientConsole 0\r\n----- Server Shutdown -----\r\n";
        const string Menu="Unloaded fastfile nazi_zombie_backrooms\r\nLoading fastfile ui\r\nLoading fastfile 'ui'\r\n";
        const string Ready="Controller #0 signed in locally\r\nSave Message First Frame Shown: 9743\r\n";
        const string LostDevice="DB_BeginRecoverLostDevice()...\r\nR_ReleaseWorld()...\r\n";
        static void SessionChecks(string root)
        {
            string path=Path.Combine(root,"console.log");
            File.WriteAllText(path,"logfile opened on previous session\n"+Marker+Loaded+Left+Menu+Ready);
            var log=new MatchLog(path,"nazi_zombie_backrooms",Tag);
            Verify(!log.ReturnedToMenu() && !log.Identified,"Stale log");
            File.WriteAllText(path,"\nlogfile opened on current session\n      deadair_launch \""+Tag+"\"\n"+Menu+Left+Menu+Ready);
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
        [STAThread]
        public static void Main(string[] args)
        {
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
                    Verify(photos>0,"No preview from the linked release");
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
                CatalogChecks(tmp.FullName); InstallChecks(tmp.FullName); Fixtures(tmp.FullName);
                SessionChecks(tmp.FullName); CoopChecks(tmp.FullName);
                SampleLibrary(tmp.FullName);
            }
            finally {tmp.Delete(true);}
        }
        static void SampleLibrary(string root)
        {
            // Never put a player's installed mods, paths or network names in a release image.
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
                    Verify(info.Arguments=="-applaunch 10090 +set logfile 2 +set fs_game mods/nazi_zombie_backrooms +set deadair_fov 110 +map nazi_zombie_backrooms","Backrooms launch mismatch");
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
                using(var bmp=new Bitmap(main.ClientSize.Width,main.ClientSize.Height))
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
                    foreach(var b in main.Controls.OfType<ActionButton>())
                    {
                        if(b.Text=="UGX details" && !((Entry)main.List.SelectedItem).Community) continue;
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
                    bmp.Save("Preview.png");
                }
                Verify(main.List.Items.Count==lib.Maps.Count,"Initial list");
                main.Search.Text="nazi_zombie_factory";
                Verify(main.List.Items.Count==lib.Maps.Count(x=>x.Id=="nazi_zombie_factory"),"Search by identifier");
                main.Search.Text="!unlikely-no-map!";
                Verify(main.List.Items.Count==0,"Empty state");
                main.Search.Clear();
                Verify(main.List.Items.Count==lib.Maps.Count,"Reset search");
                locations=CheckMenu(main);
            }
            Verify(locations.IsDisposed,"Folder menu outlived the manager");
        }
    }
}
