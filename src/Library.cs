using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.Win32;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SummoningKey
{
    internal enum PlayMode { Solo, Menu, HostLan, JoinLan }

    internal static class SteamPlayer
    {
        internal static string Current(string steam)
        {
            object user=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess","ActiveUser",null);
            return user is int?Read(steam,unchecked((uint)(int)user)):null;
        }

        internal static string Read(string steam,uint user)
        {
            if(user==0) return null;
            string file=Path.Combine(Path.GetDirectoryName(steam),"userdata",user.ToString(CultureInfo.InvariantCulture),
                "config","localconfig.vdf");
            if(!File.Exists(file)) return null;
            // Only friends/PersonaName belongs to the active player. Nested records
            // can contain other people's names, including on shared PCs.
            int depth=0;
            bool root=false,friends=false;
            string section=null;
            foreach(string raw in File.ReadLines(file,Encoding.UTF8))
            {
                string line=raw.Trim();
                if(line=="{")
                {
                    if(depth==0) root=String.Equals(section,"UserLocalConfigStore",StringComparison.OrdinalIgnoreCase);
                    if(depth==1) friends=String.Equals(section,"friends",StringComparison.OrdinalIgnoreCase);
                    depth++;
                    section=null;
                }
                else if(line=="}")
                {
                    if(--depth<=0) break;
                    section=null;
                }
                else if(line.StartsWith("\"",StringComparison.Ordinal))
                {
                    if(root && friends && depth==2)
                    {
                        var persona=Regex.Match(line,@"(?i)^""PersonaName""\s+""((?:[^""\\]|\\.)*)""$");
                        if(persona.Success) return Regex.Replace(persona.Groups[1].Value,@"\\."," ");
                    }
                    section=line.Length>=2 && line.IndexOf('"',1)==line.Length-1?line.Trim('"'):null;
                }
            }
            return null;
        }

        internal static string ForGame(string display)
        {
            if(String.IsNullOrWhiteSpace(display)) return null;
            // WaW parses '+' and ';' as command separators, even inside some quoted values.
            string name=Regex.Replace(display.Normalize(NormalizationForm.FormKC),@"[^\p{L}\p{Nd}\p{M}_.!'()\[\]#@&-]+"," ").Trim();
            // The in-game name editor allows 20 characters; clientInfo stores 32 bytes including NUL.
            if(name.Length>20) name=name.Substring(0,20);
            while(Encoding.UTF8.GetByteCount(name)>31) name=name.Substring(0,name.Length-1);
            return String.IsNullOrWhiteSpace(name)?null:name.TrimEnd();
        }
    }

    internal sealed class Entry
    {
        public string Id, Folder, Mod, Origin, Description, Cover, Issue;
        public string Title {get;set;}
        public long Bytes;
        public bool Stock { get { return Mod == null; } }
        public bool Kino { get { return Id=="d" && String.Equals(Mod,"Kino Rezurrection 1.06",StringComparison.OrdinalIgnoreCase); } }
        public bool TrackSoloExit { get { return Stock || String.Equals(Id,BackroomsBundle.Mod,StringComparison.OrdinalIgnoreCase); } }
        public bool Community {get{return !TrackSoloExit;}}
        public int SpawnFov=65;
        public string OriginalTitle, MatchChoice, InstalledFrom;
        internal Listing ReleaseInfo;
        internal bool MultiMap;
        internal string SourceLabel
        {
            get {return Stock?"Original":ReleaseInfo!=null?ReleaseInfo.Source:Topic!=null?Listing.Ugx:"Local map";}
        }
        internal string SourceUrl
        {
            get {return ReleaseInfo!=null?ReleaseInfo.Url:Topic!=null?Topic.Url:null;}
        }
        internal string Badge
        {
            get
            {
                if(Stock) return "ORIGINAL MAP";
                string author=ReleaseInfo!=null && ReleaseInfo.Source==Listing.Zm?ReleaseInfo.Info:
                    SourceLabel==Listing.Ugx && Topic!=null?Topic.Author:null;
                return (SourceLabel+(String.IsNullOrWhiteSpace(author)?"":"  /  "+author)).ToUpperInvariant();
            }
        }
        public MapArt[] Artwork=new MapArt[0];
        public Release Topic;
        public string Command { get { return "map " + Id; } }
        public string Size { get { return (Bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB"; } }
    }

    internal sealed class Library
    {
        public readonly string Local, Home, LocalMods, Steam, Data, Preferences, FovPath, GalleryPath;
        internal readonly UgxCatalog Catalog;
        internal List<Listing> Listings {get;private set;}
        public string Game;
        internal bool ScanIncomplete;
        public readonly List<Entry> Maps = new List<Entry>();
        public readonly List<string> Warnings = new List<string>();
        private static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
        internal static readonly Regex SafeMapId = new Regex(@"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]*\z");
        internal static readonly Regex SafeModFolder = new Regex(@"\A[a-zA-Z0-9_][a-zA-Z0-9_. '-]*\z");
        private static readonly Regex MapKey = new Regex(@"(?im)(?:^|[\s{])""?map""?\s+""?([a-zA-Z0-9_.-]+)""?(?=\s|}|$)");
        private static readonly Regex TitleKey = new Regex(@"(?i)\bLongname""?\s+""([^""\r\n]{1,100})""");
        private static readonly Regex ModeKey = new Regex(@"(?i)\bgametype""?\s+""?([^""\r\n}]+)");
        private static readonly Regex Aux = new Regex(@"(?i)^(?:localized_|mp_|common(?:_|$)|code_post_|ui_|patch$|mod$|ugxm_customize_room$)|_(?:load|patch|geo|common|localized|preload|sound|sounds|fx|anim|anims|weapons|images|assets)$");
        private static readonly string[][] Originals = {
            new [] {"prototype","Nacht der Untoten","An abandoned bunker, boarded windows and the original three-room survival challenge."},
            new [] {"asylum","Verrückt","Fight through a divided asylum. Restore power to reconnect the wings and unlock the perk machines."},
            new [] {"sumpf","Shi No Numa","Use the central hut to reach four swamp outposts. Watch the water and listen for the hounds."},
            new [] {"factory","Der Riese","Link the factory teleporters to the mainframe and open the route to Pack-a-Punch."}
        };

        static string FindSteam()
        {
            string exe=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamExe",null) as string;
            if (!String.IsNullOrEmpty(exe) && Path.IsPathRooted(exe) &&
                CI.Equals(Path.GetFileName(exe),"steam.exe") && File.Exists(exe)) return Path.GetFullPath(exe);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam","steam.exe");
        }

        public Library(string local,string steam=null)
        {
            Local=local;
            Steam=steam??FindSteam();
            Home=Path.Combine(local,"Activision","CoDWaW");
            LocalMods=Path.Combine(Home,"mods");
            Data=Path.Combine(local,"SummoningKey");
            Preferences=Path.Combine(Data,"game-path.txt");
            FovPath=Path.Combine(Data,"fov.txt");
            GalleryPath=Path.Combine(Data,"Gallery");
            Catalog=new UgxCatalog(GalleryPath);
        }

        public static bool IsGame(string path)
        {
            return !String.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) &&
                File.Exists(Path.Combine(path,"CoDWaW.exe")) && Directory.Exists(Path.Combine(path,"main")) &&
                Directory.Exists(Path.Combine(path,"zone"));
        }
        private static bool ReadError(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is InvalidDataException ||
                e is ArgumentException || e is NotSupportedException;
        }
        private string Detect()
        {
            if (File.Exists(Preferences))
            {
                try {
                    string choice=File.ReadAllText(Preferences).Trim();
                    if (IsGame(choice)) return Path.GetFullPath(choice);
                    Warnings.Add("The saved game folder is not available. Choose the WaW folder again.");
                } catch(Exception e) { if (!ReadError(e)) throw; Warnings.Add(e.Message); }
            }
            string root=Path.GetDirectoryName(Steam);
            string vdf=Path.Combine(root,"steamapps","libraryfolders.vdf");
            var roots=new List<string>{root};
            try
            {
                if(File.Exists(vdf))
                    foreach(Match match in Regex.Matches(File.ReadAllText(vdf),"(?im)^\\s*\"path\"\\s+\"([^\"]+)\""))
                        roots.Add(match.Groups[1].Value.Replace(@"\\",@"\"));
            }
            catch(Exception e){if(!ReadError(e)) throw;Warnings.Add("Steam libraries: "+e.Message);}
            foreach(string dir in roots.Distinct(CI))
            {
                try {
                    string manifest=Path.Combine(dir,"steamapps","appmanifest_10090.acf");
                    if(!File.Exists(manifest)) continue;
                    string folder=Regex.Match(File.ReadAllText(manifest),"(?i)\"installdir\"\\s+\"([^\"/\\\\]+)\"").Groups[1].Value;
                    if(String.IsNullOrWhiteSpace(folder) || folder=="." || folder=="..") continue;
                    string game=Path.Combine(dir,"steamapps","common",folder);
                    if(IsGame(game)) return Path.GetFullPath(game);
                } catch(Exception e){if(!ReadError(e)) throw;Warnings.Add("Steam App 10090: "+e.Message);}
            }
            return null;
        }

        public void Choose(string dir)
        {
            if (!IsGame(dir)) throw new InvalidDataException("Choose the World at War directory containing CoDWaW.exe, main and zone.");
            Directory.CreateDirectory(Path.GetDirectoryName(Preferences));
            File.WriteAllText(Preferences,Path.GetFullPath(dir));
        }

        public string SetupIssue
        {
            get {
                if (!File.Exists(Steam)) return "Steam was not found. Install the Steam desktop client and sign in.";
                if (!IsGame(Game)) return "Choose your World at War folder using Game folder.";
                return null;
            }
        }

        public void Scan()
        {
            Maps.Clear(); Warnings.Clear(); ScanIncomplete=false;
            Game=Detect();
            var seen=new Dictionary<string,Entry>(CI);
            ScanRoot(LocalMods,"WaW mods",seen);
            if (Game!=null)
            {
                ScanRoot(Path.Combine(Game,"mods"),"Game mods",seen);
                try {
                    var zones=Directory.GetDirectories(Path.Combine(Game,"zone"))
                        .OrderByDescending(d=>CI.Equals(Path.GetFileName(d),"english")).ToList();
                    foreach (string[] spec in Originals)
                    {
                        string id="nazi_zombie_"+spec[0];
                        string folder=zones.FirstOrDefault(d=>File.Exists(Path.Combine(d,id+".ff")));
                        if (folder==null) continue;
                        var file=new FileInfo(Path.Combine(folder,id+".ff"));
                        Maps.Add(new Entry { Id=id, Title=spec[1], Description=spec[2], Folder=folder,
                            Origin="World at War", Cover=spec[0], Bytes=file.Length,
                            Issue=file.Length==0 ? "The installed map file is empty." : null });
                    }
                } catch(Exception e) { if (!ReadError(e)) throw; Warnings.Add("Game maps: "+e.Message); }
            }
            if(Maps.Any(m=>m.Community && m.Issue==null))
            {
                try {ApplyListings(MapIndex.Load(this));}
                catch(Exception ex)
                {
                    if(!ReadError(ex)) throw;
                    Warnings.Add("Cannot read release catalog: "+ex.Message);
                    ApplyListings(new List<Listing>());
                }
            }
            else Listings=null;
            Maps.Sort((a,b)=>a.Stock==b.Stock ? CI.Compare(a.Title,b.Title) : a.Stock.CompareTo(b.Stock));
        }

        internal void ApplyListings(List<Listing> rows)
        {
            Listings=rows;
            MapIndex.ApplySources(Maps,rows);
        }

        internal Entry[] InspectPackage(string directory)
        {
            var before=Maps.Count;
            ScanMod(directory,"WaW mods",new Dictionary<string,Entry>(CI));
            var entries=Maps.Skip(before).ToArray();
            Maps.RemoveRange(before,entries.Length);
            return entries;
        }

        private void ScanRoot(string root,string origin,Dictionary<string,Entry> seen)
        {
            if (!Directory.Exists(root)) return;
            string[] dirs;
            try { dirs=Directory.GetDirectories(root); }
            catch(Exception e) { if (!ReadError(e)) throw; Warnings.Add(origin+": "+e.Message); return; }
            foreach (string dir in dirs)
            {
                try { ScanMod(dir,origin,seen); }
                catch(Exception e) { if (!ReadError(e)) throw; ScanIncomplete=true; Warnings.Add(Path.GetFileName(dir)+": "+e.Message); }
            }
        }

        private static string ReadText(Stream input,int limit)
        {
            using (var reader=new StreamReader(input,Encoding.UTF8,true))
            {
                char[] text=new char[limit+1];
                int n=reader.ReadBlock(text,0,text.Length);
                if (n>limit) throw new InvalidDataException("Map metadata exceeds the size limit.");
                return new string(text,0,n);
            }
        }
        private static void ParseArena(string text,Dictionary<string,string> names,HashSet<string> other)
        {
            text=Regex.Replace(text,@"(?m)//[^\r\n]*","");
            foreach (string block in text.Split('}'))
            {
                Match map=MapKey.Match(block);
                if (!map.Success) continue;
                string id=map.Groups[1].Value;
                Match mode=ModeKey.Match(block);
                if (mode.Success && !Regex.IsMatch(mode.Groups[1].Value,@"(?i)\b(?:zom|zm|zombies?)\b"))
                { other.Add(id); continue; }
                string title=TitleKey.Match(block).Groups[1].Value.Trim();
                if (title.StartsWith("@") || Regex.IsMatch(title,@"^[A-Z0-9]+_[A-Z0-9_]+$")) title="";
                names[id]=Regex.Replace(title,@"\^\d","");
            }
        }
        private static string Friendly(string id)
        {
            string title=Regex.Replace(id,@"(?i)^(nazi_zombies?|zombies?|zm|ugxm?)_","");
            return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(title.Replace('_',' ').Replace('-',' ').ToLowerInvariant());
        }
        private void ScanMod(string dir,string origin,Dictionary<string,Entry> seen)
        {
            string mod=Path.GetFileName(dir);
            if (mod.StartsWith("mp_",StringComparison.OrdinalIgnoreCase)) return;
            var files=new DirectoryInfo(dir).GetFiles();
            var receipt=files.FirstOrDefault(f=>CI.Equals(f.Name,MapInstaller.Receipt) && f.Length<=8192);
            string[] record=receipt==null?new string[0]:File.ReadAllLines(receipt.FullName);
            string installedFrom=record.Length==0?null:record[0].Trim();
            var snapshot=record.Length<2?null:MapIndex.Read(record[1]).FirstOrDefault(x=>x.Url==installedFrom && x.Source!=Listing.Zwr);
            var ffs=files.Where(f=>CI.Equals(f.Extension,".ff")).ToArray();
            var iwds=files.Where(f=>CI.Equals(f.Extension,".iwd")).ToArray();
            if (ffs.Length==0 && iwds.Length==0)
            {
                foreach(string child in Directory.EnumerateDirectories(dir))
                    if (File.Exists(Path.Combine(child,"mod.ff")) || File.Exists(Path.Combine(child,Path.GetFileName(child)+".ff")))
                        Warnings.Add("Nested map: move "+Path.GetFileName(child)+" directly into "+Path.GetDirectoryName(dir)+".");
                return;
            }
            var names=new Dictionary<string,string>(CI);
            var other=new HashSet<string>(CI);
            bool broken=false, lostProperty=false;
            int spawnFov=0;
            var screens=new List<MapArt>();
            foreach (var f in iwds.Concat(files.Where(f=>CI.Equals(f.Extension,".arena"))))
            {
                try {
                    if (CI.Equals(f.Extension,".arena"))
                    {
                        using(var stream=f.OpenRead()) ParseArena(ReadText(stream,65536),names,other);
                    }
                    else using (var zip=ZipFile.OpenRead(f.FullName))
                    {
                        if (CI.Equals(mod,"nazi_zombie_backrooms") &&
                            zip.GetEntry("images/lz_lift.iwi")!=null && zip.GetEntry("images/lz_office.iwi")!=null &&
                            zip.GetEntry("sound/levelzero/signal.wav")!=null) lostProperty=true;
                        foreach(var entry in zip.Entries.Where(e=>e.FullName.EndsWith(".arena",StringComparison.OrdinalIgnoreCase)).Take(32))
                            using(var stream=entry.Open()) ParseArena(ReadText(stream,65536),names,other);
                        foreach(var entry in zip.Entries)
                        {
                            if(CI.Equals(entry.FullName,"maps/_zombiemode.gsc") && entry.Length<=1048576)
                            {
                                using(var stream=entry.Open())
                                {
                                    int detected=ModFov.Detect(ReadText(stream,1048576));
                                    if(detected!=0) spawnFov=detected;
                                }
                            }
                            var candidate=MapArt.FromArchive(f,entry);
                            if(candidate!=null) screens.Add(candidate);
                        }
                    }
                } catch(Exception e) {
                    if (!ReadError(e)) throw;
                    ScanIncomplete=true;
                    Warnings.Add(mod+" / "+f.Name+": "+e.Message);
                    if (CI.Equals(f.Extension,".iwd")) broken=true;
                }
            }
            var levels=ffs.Where(f=>!CI.Equals(f.Name,"mod_ex.ff") && !Aux.IsMatch(Path.GetFileNameWithoutExtension(f.Name))).ToArray();
            // An arena is the package's playable map list. Support zones can also
            // have map-like names, so infer from filenames only without a usable list.
            var ids=new HashSet<string>(names.Keys.Where(id=>!Aux.IsMatch(id)),CI);
            if(!levels.Any(f=>ids.Contains(Path.GetFileNameWithoutExtension(f.Name))))
            {
                var candidates=levels.Select(f=>Path.GetFileNameWithoutExtension(f.Name)).Where(id=>!other.Contains(id)).ToArray();
                var inferred=candidates.Where(id=>CI.Equals(id,mod) ||
                    Regex.IsMatch(id,@"(?i)^(nazi_zombies?|zm|zombies?)_") ||
                    screens.Any(s=>s.Matches(id))).ToArray();
                if(inferred.Length==0)
                    inferred=candidates.Where(id=>Regex.IsMatch(id,@"(?i)^ugxm?_") ||
                        (candidates.Length==1 && ffs.Any(a=>CI.Equals(a.Name,"mod.ff")))).ToArray();
                if(inferred.Length>0) ids=new HashSet<string>(inferred,CI);
            }
            if (ids.Count==0 && Regex.IsMatch(mod,@"(?i)^(nazi_zombies?|zm|zombies?)_") && !other.Contains(mod)) ids.Add(mod);
            foreach (string id in ids)
            {
                if (Aux.IsMatch(id)) continue;
                string key=mod+"/"+id;
                if (seen.ContainsKey(key))
                {
                    Warnings.Add("Duplicate "+key+" in "+dir+" and "+seen[key].Folder+". Keep one version for co-op.");
                    continue;
                }
                string title;
                if (!names.TryGetValue(id,out title) || String.IsNullOrWhiteSpace(title)) title=Friendly(id);
                var level=levels.FirstOrDefault(f=>CI.Equals(f.Name,id+".ff"));
                string issue=null;
                if (!SafeMapId.IsMatch(id)) issue="Use a map ID with letters, digits, dots, underscores or hyphens, without spaces.";
                else if (!SafeModFolder.IsMatch(mod)) issue="Start the mod folder with a letter, digit or underscore. Spaces, apostrophes, dots and hyphens are also allowed after that.";
                else if (level==null || level.Length==0) issue="Missing or empty "+id+".ff. Check this map's installation.";
                else if (broken) issue="An IWD archive could not be read. Check the map files.";
                var item=new Entry { Title=title, Id=id, Mod=mod, Origin=origin, Folder=dir, Issue=issue,InstalledFrom=installedFrom,
                    ReleaseInfo=snapshot,MultiMap=ids.Count>1,
                    Bytes=ffs.Concat(iwds).Sum(f=>f.Length), Cover="custom",
                    Description="A locally installed Zombies map. Launch directly into solo play or load the mod menu first." };
                if(item.Kino)
                {
                    item.Cover="kino";
                    item.Description="Fight through the theater with Black Ops weapons, survive the Hellhound rounds and call in helicopter support.";
                }
                if(item.Community && issue==null)
                {
                    item.OriginalTitle=item.Title;
                    item.SpawnFov=spawnFov!=0?spawnFov:item.Kino?71:65;
                    item.Artwork=MapArt.ForMap(screens,item,ids.Count==1);
                    Catalog.Apply(item);
                }
                if (CI.Equals(id,"nazi_zombie_backrooms"))
                {
                    item.Cover="backrooms";
                    item.Title=lostProperty ? "Backrooms: Lost Property" : "Backrooms: Level 00";
                    item.Description=lostProperty ? "Explore seven connected zones, from a fluorescent maze to a warehouse, utility tunnels and abandoned offices."
                        : "Follow the fluorescent lights through the Lobby, Records, Service and Transit. Restore power and open a route back to spawn.";
                }
                Maps.Add(item); seen[key]=item;
            }
        }

        public ProcessStartInfo StartInfo(Entry entry,PlayMode mode,LanOptions lan=null,int fov=FieldOfView.Default,string steamName=null)
        {
            if (SetupIssue!=null) throw new InvalidOperationException(SetupIssue);
            if (entry==null || !Maps.Contains(entry)) throw new InvalidOperationException("Select an installed map first.");
            if (entry.Issue!=null) throw new InvalidOperationException(entry.Issue);
            if (!SafeMapId.IsMatch(entry.Id) || (!entry.Stock && !SafeModFolder.IsMatch(entry.Mod)))
                throw new InvalidDataException("This map name cannot be passed to the game safely.");
            if (!File.Exists(Path.Combine(entry.Folder,entry.Id+".ff")))
                throw new FileNotFoundException("Map no longer installed. Refresh the library.");
            string args="-applaunch 10090";
            // Enabling the console log at startup can turn script warnings into fatal errors on custom maps.
            if(mode==PlayMode.Solo && entry.TrackSoloExit) args+=" +set logfile 2";
            if (!entry.Stock)
            {
                string folder="mods/"+entry.Mod;
                args+=" +set fs_game "+(folder.Contains(" ") || folder.Contains("'")?"\""+folder+"\"":folder);
            }
            string player=SteamPlayer.ForGame(steamName);
            if(player!=null) args+=" +set name \""+player+"\"";
            if(mode==PlayMode.HostLan || mode==PlayMode.JoinLan)
            {
                if(lan==null) throw new InvalidOperationException("Choose a LAN connection first.");
                args+=lan.Arguments(mode);
            }
            switch(mode)
            {
                case PlayMode.Solo:
                    if(fov<FieldOfView.Min || fov>FieldOfView.Max) throw new ArgumentOutOfRangeException("fov");
                    // The base game's startup cinematic interrupts the local map connection.
                    if (entry.Stock)
                    {
                        args+=" +set com_startupIntroPlayed 1";
                        if(UsesHelper(entry,fov)) args+=" +set fs_game mods/"+FieldOfView.Mod;
                    }
                    // Our own camera scripts set cg_fov, which T4M limits to 90 and then scales by
                    // cg_fov_user. With T4M, hold the scripts at 65 so the view is only scaled once.
                    bool scaled=ScalesView(entry);
                    string scripted=(scaled && !entry.Community?FieldOfView.Min:fov).ToString(CultureInfo.InvariantCulture);
                    args+=" +set sk_fov "+scripted;
                    if(CI.Equals(entry.Id,BackroomsBundle.Mod)) args+=" +set "+EarlierName.Fov+" "+scripted;
                    if(scaled) args+=ModFov.Arguments(fov,entry.SpawnFov);
                    if(entry.Community)
                    {
                        // Direct +map and startup +exec can race the mod's asset load.
                        // vstr queues the validated map command in WaW's frame loop.
                        // sk_go runs once. Our account menu also calls it, and may use sk_again
                        // if the map drops out before the player connects. See build_quit.py.
                        string start="; map "+entry.Id+"\"";
                        args+=" +set com_startupIntroPlayed 1 +set sk_state 1"+
                            " +set sk_go \"set sk_go 0; set sk_state 2"+start+
                            " +set sk_again \"set sk_again 0; set sk_state 3"+start+
                            " +set sk_solo \"wait 180; vstr sk_go\" +vstr sk_solo";
                    }
                    else args+=" +map "+entry.Id;
                    break;
                case PlayMode.Menu: break;
                case PlayMode.HostLan:
                    // These are the PC Host LAN menu actions. WaW uses onlinegame for
                    // network play too; systemlink selects LAN, not the online service.
                    args+=" +systemlink 1 +onlinegame 1 +exec default_systemlink.cfg"+
                        " +set party_maxplayers 4 +set xblive_privatematch 1 +set xblive_rankedmatch 0"+
                        " +set party_timerVisible 0 +xstartprivateparty +set ui_mptype 0"+
                        " +set sv_privateclients 1 +xstartpublicpartyhost +openmenu menu_xboxlive_lobby"+
                        " +set ui_gametype zom +set arcademode 0 +set zombiemode 1 +set ui_mapname "+entry.Id;
                    break;
                case PlayMode.JoinLan:
                    args+=" +systemlink 0 +splitscreen 0 +onlinegame 1 +set xblive_privatematch 0"+
                        " +set xblive_rankedmatch 0 +set party_timerVisible 0 +set ui_mptype 0"+
                        " +set ui_netSource 0 +openmenu pc_join_unranked";
                    break;
                default: throw new ArgumentOutOfRangeException("mode");
            }
            return new ProcessStartInfo(Steam,args) { WorkingDirectory=Path.GetDirectoryName(Steam),UseShellExecute=false };
        }

        // T4M only loads our quit menu from a mod folder, so with T4M the original maps
        // use the helper at every FOV. Without it, 65 FOV needs nothing beyond the base game.
        internal bool UsesHelper(Entry entry,int fov)
        {
            return entry.Stock && (fov!=FieldOfView.Min || LoadsExtensions);
        }

        // Community maps rely on T4M for their FOV whether or not it can be recognised.
        internal bool ScalesView(Entry entry)
        {
            return entry.Community || GraphicsContains("cg_fov_user");
        }

        internal bool LoadsExtensions {get{return GraphicsContains("\\mod_ex.ff");}}
        internal bool SupportsLodBias {get{return GraphicsContains("version_t4me");}}

        bool GraphicsContains(string text)
        {
            string path=Path.Combine(Game,"d3d9.dll");
            return File.Exists(path) && Encoding.ASCII.GetString(File.ReadAllBytes(path)).Contains(text);
        }

        internal IEnumerable<string> LogPaths(Entry entry,int fov=FieldOfView.Default)
        {
            string folder=entry.Stock ? (UsesHelper(entry,fov)?Path.Combine("mods",FieldOfView.Mod):"main") : Path.Combine("mods",entry.Mod);
            yield return Path.Combine(Game,folder,"console.log");
            yield return Path.Combine(Home,folder,"console.log");
        }

        public static string MatchCode(Entry entry)
        {
            if(entry.Stock) return "WAW / "+entry.Id;
            var files=Directory.GetFiles(entry.Folder).Where(f=>CI.Equals(Path.GetExtension(f),".ff") ||
                CI.Equals(Path.GetExtension(f),".iwd") || CI.Equals(Path.GetExtension(f),".arena")).OrderBy(f=>f,CI);
            var digest=new StringBuilder();
            using(var sha=SHA256.Create())
            {
                foreach(string file in files)
                    using(var stream=File.OpenRead(file))
                        digest.Append(Path.GetFileName(file).ToLowerInvariant()).Append(':').AppendLine(BitConverter.ToString(sha.ComputeHash(stream)));
                string hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(digest.ToString())),0,6).Replace("-","");
                string id=CI.Equals(entry.Mod,entry.Id)?entry.Id:entry.Mod+" / "+entry.Id;
                return id+" / "+hash;
            }
        }
    }
}
