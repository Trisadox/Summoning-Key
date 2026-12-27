using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace SummoningKey
{
    internal sealed class Listing
    {
        internal const string Repo="Call of Duty Repo",Ugx="UGX Mods",Zm="ZombieModding",Zwr="Zombies World Records";
        internal static readonly string[] Sources={Repo,Ugx,Zm,Zwr};
        internal readonly string Source,Title,Url,Info,Image,Date,Key;
        internal Listing(string source,string title,string url,string info,string image="",string date="")
        {
            Source=source;Title=title;Url=url;Info=info;Image=image;
            Date=source==Repo?MapIndex.RepoDate(url):date;
            Key=MatchKey(title);
        }
        internal static string MatchKey(string value)
        {
            string key=UgxCatalog.Normalize(value.Replace("\u00fc","u").Replace("\u00dc","U"));
            return key.Length>=3?key:Regex.Replace(value.ToLowerInvariant(),@"\s+"," ").Trim();
        }
        internal static bool FolderConfirmsSubtitle(Entry entry,string title)
        {
            return !String.IsNullOrWhiteSpace(entry.Mod) && title.Contains(":") &&
                MatchKey(title.Split(':')[0])==MatchKey(entry.Mod);
        }
        public override string ToString(){return Source+"  /  "+Info;}
        internal string Row {get{return String.Join("\t",Source,Title,Info,Image,Url)+(Source==Repo || Date==""?"":"\t"+Date);}}
        internal string ArtKey
        {
            get
            {
                using(var hash=System.Security.Cryptography.SHA256.Create())
                    return "release-"+BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Url+"\n"+Image)),0,12).Replace("-","");
            }
        }
    }

    internal static class MapIndex
    {
        static readonly TimeSpan RefreshInterval=TimeSpan.FromMinutes(30);
        // WordPress category 4 is WAW MAPS, not the site's combined games feed.
        const string RepoFeed="https://callofdutyrepo.com/wp-json/wp/v2/posts?categories=4&per_page=50&_embed=wp:featuredmedia"+
            "&_fields=link,title,content,_links.wp:featuredmedia,_embedded.wp:featuredmedia&order=desc&orderby=";
        const string ZmRoot="https://zombiemodding.com/index.php?action=downloads";
        const string ZwrRoot="https://zwr.gg/leaderboards/";
        static readonly Regex RepoLink=new Regex(@"\Ahttps://callofdutyrepo\.com/\d{4}/\d{2}/\d{2}/[a-zA-Z0-9_%.-]+/\z");
        static readonly Regex ZmLink=new Regex(@"\Ahttps://zombiemodding\.com/index\.php\?action=downloads;sa=view;down=\d+\z");
        static readonly Regex ZwrLink=new Regex(@"\Ahttps://zwr\.gg/leaderboards/(?:waw/high-round|waw-bo1-customs/[a-z0-9-]+)/[a-z0-9-]+\z");
        static readonly Regex Photo=new Regex(@"\Ahttps://(?:callofdutyrepo\.com/wp-content/uploads/|zwr\.gg/uploads/)[a-zA-Z0-9_./%+-]+\.(?:jpg|jpeg|png)\z",RegexOptions.IgnoreCase);

        internal static string RepoDate(string url)
        {
            return RepoLink.IsMatch(url)?url.Substring("https://callofdutyrepo.com/".Length,10).Replace('/','-'):"";
        }
        internal static string Day(string text)
        {
            text=Text(text);
            if(text.StartsWith("Today",StringComparison.OrdinalIgnoreCase)) return DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            if(text.StartsWith("Yesterday",StringComparison.OrdinalIgnoreCase)) return DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            text=Regex.Replace(Regex.Match(text,@"^(?:[A-Za-z]+ \d{1,2}, \d{4}|\d{1,2}(?:st|nd|rd|th) [A-Za-z]+ \d{2,4})\b").Value,@"(?<=\d)(?:st|nd|rd|th)\b","");
            DateTime day;
            return DateTime.TryParseExact(text,new[]{"MMMM d, yyyy","d MMM yy","d MMM yyyy","d MMMM yy","d MMMM yyyy"},
                CultureInfo.InvariantCulture,DateTimeStyles.None,out day)?day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture):"";
        }
        internal static bool PublicPhoto(string url)
        {
            return !String.IsNullOrEmpty(url) && url.Length<=256 && Photo.IsMatch(url);
        }

        internal static void ApplySources(IEnumerable<Entry> maps,List<Listing> rows)
        {
            var releases=rows.Where(x=>x.Source!=Listing.Zwr && Valid(x)).ToList();
            var byUrl=releases.ToDictionary(x=>x.Url);
            var byName=releases.Where(x=>x.Source!=Listing.Ugx).ToLookup(x=>x.Key);
            foreach(var map in maps.Where(m=>m.Community && m.Issue==null))
            {
                var snapshot=map.ReleaseInfo;
                map.ReleaseInfo=null;
                if(map.MatchChoice=="local") continue;
                bool manual=map.Topic!=null && map.MatchChoice==map.Topic.Key;
                Listing source=null;
                if(!manual && !String.IsNullOrEmpty(map.InstalledFrom))
                {
                    if(!byUrl.TryGetValue(map.InstalledFrom,out source))
                    {
                        if(snapshot!=null && snapshot.Url==map.InstalledFrom) source=snapshot;
                        else
                        {
                            // Older receipts only contain a URL. Never open a raw, unvalidated receipt.
                            string title=String.IsNullOrWhiteSpace(map.OriginalTitle) || map.OriginalTitle==map.Id?map.Mod:map.OriginalTitle;
                            source=new[]{Listing.Repo,Listing.Ugx,Listing.Zm}.Select(site=>
                                new Listing(site,title,map.InstalledFrom,"")).FirstOrDefault(Valid);
                        }
                    }
                }
                if(source==null && map.Topic!=null)
                    source=new Listing(Listing.Ugx,map.Topic.Title,map.Topic.Url,map.Topic.Author);
                if(source==null)
                {
                    // A manual install has no source receipt. Don't guess between editions or sites.
                    var aliases=new[]{map.OriginalTitle,map.Id,map.MultiMap?null:map.Mod};
                    var matches=aliases.Where(a=>!String.IsNullOrWhiteSpace(a)).Select(Listing.MatchKey)
                        .Where(key=>key.Length>=3).Distinct().SelectMany(key=>byName[key]).Take(2).ToList();
                    if(matches.Count==1) source=matches[0];
                }
                if(source==null || !Valid(source)) continue;
                map.ReleaseInfo=source;
                if(source.Source==Listing.Ugx && map.Topic!=null && !map.MultiMap) continue;
                if(map.MultiMap) map.Title=map.OriginalTitle;
                if(!map.MultiMap)
                {
                    map.Title=source.Title;
                    if(map.Topic!=null && Listing.MatchKey(map.Topic.Title)!=source.Key &&
                        !Listing.FolderConfirmsSubtitle(map,map.Topic.Title)) map.Topic=null;
                }
                string info=source.Info;
                if(source.Source!=Listing.Repo && info!="") info="by "+info;
                map.Description=source.Source+"  /  "+source.Title+(info==""?"":"  /  "+info);
            }
        }

        internal static List<Listing> Load(Library library)
        {
            var rows=Read(Encoding.UTF8.GetString(FieldOfView.Resource("maps.tsv"))).ToList();
            foreach(string source in Listing.Sources.Where(s=>s!=Listing.Ugx))
            {
                string path=Saved(library,source);
                if(File.Exists(path)) rows.AddRange(Read(ReadCache(path)).Where(x=>x.Source==source));
            }
            string recent=Saved(library,Listing.Ugx);
            if(File.Exists(recent)) library.Catalog.ReadIndex(ReadCache(recent));
            rows.AddRange(library.Catalog.All.Select(r=>new Listing(Listing.Ugx,r.Title,r.Url,r.Author,"",r.Date)));
            return rows.GroupBy(x=>x.Url).Select(g=>{
                var last=g.Last();
                // Listings saved by older versions have no date.
                var dated=last.Date==""?g.LastOrDefault(x=>x.Date!=""):null;
                return dated==null?last:new Listing(last.Source,last.Title,last.Url,last.Info,last.Image,dated.Date);
            }).ToList();
        }
        static string Saved(Library library,string source)
        {
            return Path.Combine(library.GalleryPath,source==Listing.Ugx?"recent.tsv":source+".tsv");
        }
        static string ReadCache(string file)
        {
            // Other sources can finish and atomically replace their caches during a reload.
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using(var reader=new StreamReader(stream)) return reader.ReadToEnd();
        }
        internal static bool Stale(Library library,string source)
        {
            string file=Saved(library,source);
            if(!File.Exists(file)) return true;
            var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(file);
            return age<TimeSpan.Zero || age>=RefreshInterval;
        }
        // CoD Repo no longer publishes view counts, so keep the last known ones and the artwork already in use.
        internal static List<Listing> Merge(IEnumerable<Listing> fresh,IEnumerable<Listing> known)
        {
            var old=known.GroupBy(x=>x.Url).ToDictionary(g=>g.Key,g=>g.Last());
            return fresh.Select(x=>{
                Listing before;
                if(!old.TryGetValue(x.Url,out before)) return x;
                bool repo=x.Source==Listing.Repo;
                return new Listing(x.Source,x.Title,x.Url,repo && before.Info.Contains(" views")?before.Info:x.Info,
                    x.Image=="" || repo && before.Image!=""?before.Image:x.Image,x.Date==""?before.Date:x.Date);
            }).ToList();
        }
        internal static bool Refresh(Library library,string source,List<Listing> known,CancellationToken stop,Action<string> progress)
        {
            if(source==Listing.Ugx)
            {
                bool complete;
                library.Catalog.UpdateIndex(stop,out complete);
                return complete;
            }
            bool partial=false;
            var rows=Merge(Fetch(source,false,known,stop,progress,()=>partial=true),known);
            string file=Saved(library,source);
            if(File.Exists(file)) rows.AddRange(Read(File.ReadAllText(file)).Where(x=>x.Source==source));
            Save(file,rows.GroupBy(x=>x.Url).Select(g=>g.First().Row),!partial,stop);
            return !partial;
        }
        internal static void Save(string file,IEnumerable<string> rows,bool complete,CancellationToken stop)
        {
            string folder=Path.GetDirectoryName(file);
            Directory.CreateDirectory(folder);
            string temp=Path.Combine(folder,Path.GetRandomFileName());
            try
            {
                File.WriteAllLines(temp,rows);
                // A partial refresh must not put a failed source on cooldown.
                if(!complete) File.SetLastWriteTimeUtc(temp,DateTime.UtcNow-RefreshInterval);
                stop.ThrowIfCancellationRequested();
                if(File.Exists(file)) File.Replace(temp,file,null);
                else File.Move(temp,file);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }

        static string Text(string value)
        {
            return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(value,"<[^>]*>"," ")),@"\s+"," ").Trim();
        }
        internal static bool Valid(Listing item)
        {
            if(String.IsNullOrWhiteSpace(item.Title) || item.Title.Length>300 || item.Info.Length>200 || item.Url.Length>600 ||
                item.Image.Length>600 || (item.Image!="" && !Photo.IsMatch(item.Image))) return false;
            switch(item.Source)
            {
                case Listing.Repo:return RepoLink.IsMatch(item.Url);
                case Listing.Zm:return ZmLink.IsMatch(item.Url);
                case Listing.Zwr:return ZwrLink.IsMatch(item.Url);
                case Listing.Ugx:return UgxCatalog.TopicUrl.IsMatch(item.Url);
                default:return false;
            }
        }
        internal static IEnumerable<Listing> Read(string data)
        {
            foreach(var line in data.Split('\n'))
            {
                var parts=line.TrimEnd('\r').Split('\t');
                if(parts.Length!=5 && parts.Length!=6) continue;
                string date=parts.Length==6 && Regex.IsMatch(parts[5],@"\A\d{4}-\d{2}-\d{2}\z")?parts[5]:"";
                var item=new Listing(parts[0],parts[1],parts[4],parts[2],parts[3],date);
                if(Valid(item)) yield return item;
            }
        }
        internal static string Page(string url,CancellationToken stop)
        {
            for(int attempt=1;;attempt++)
            {
                try {return Encoding.UTF8.GetString(UgxCatalog.Download(url,2500000,stop,false,true));}
                catch(WebException ex)
                {
                    stop.ThrowIfCancellationRequested();
                    var response=ex.Response as HttpWebResponse;
                    if(attempt==2 || (response!=null && (int)response.StatusCode<500 && (int)response.StatusCode!=429)) throw;
                    if(response!=null) response.Close();
                }
                if(stop.WaitHandle.WaitOne(1500)) stop.ThrowIfCancellationRequested();
            }
        }
        static object Field(object value,params string[] path)
        {
            foreach(string name in path)
            {
                var list=value as object[];
                if(list!=null) value=list.FirstOrDefault();
                var item=value as Dictionary<string,object>;
                if(item==null || !item.TryGetValue(name,out value)) return null;
            }
            return value;
        }
        internal static IEnumerable<Listing> RepoPage(string json,out int posts)
        {
            object[] rows;
            try {rows=new JavaScriptSerializer{MaxJsonLength=2500000}.DeserializeObject(json) as object[];}
            catch(ArgumentException) {rows=null;}
            catch(InvalidOperationException) {rows=null;}
            if(rows==null) throw new InvalidDataException("CoD Repo feed format changed.");
            posts=rows.Length;
            return rows.Select(row=>{
                string url=Field(row,"link") as string??"";
                object media=Field(row,"_embedded","wp:featuredmedia");
                string img=Field(media,"media_details","sizes","large","source_url") as string??Field(media,"source_url") as string??"";
                if(!Photo.IsMatch(img))
                    img=Regex.Matches(Field(row,"content","rendered") as string??"",@"<img\b[^>]{0,500}?\bsrc=""([^""]+)""")
                        .Cast<Match>().Select(m=>m.Groups[1].Value).FirstOrDefault(Photo.IsMatch)??"";
                return new Listing(Listing.Repo,Text(Field(row,"title","rendered") as string??""),url,RepoDate(url),img);
            }).Where(Valid).ToList();
        }
        internal static IEnumerable<Listing> RepoDirectory(string html)
        {
            foreach(Match card in Regex.Matches(html,@"<article class=""codr-map-card"">(.*?)</article>",RegexOptions.Singleline))
            {
                string body=card.Groups[1].Value;
                var title=Regex.Match(body,@"class=""codr-map-title"">\s*<a href=""([^""]+)""[^>]*>(.*?)</a>",RegexOptions.Singleline);
                string url=title.Groups[1].Value;
                if(!RepoLink.IsMatch(url)) continue;
                string img=Regex.Match(body,@"\bsrc=""(https://callofdutyrepo\.com/wp-content/uploads/[^""]+)""").Groups[1].Value;
                yield return new Listing(Listing.Repo,Text(title.Groups[2].Value),url,RepoDate(url),Photo.IsMatch(img)?img:"");
            }
        }
        internal static IEnumerable<Listing> ZmPage(string html)
        {
            foreach(Match m in Regex.Matches(html,@"[;&]sa=view;down=(\d+)"" class=""title"">([^<]+)</a>\s*<div class=""context"">\s*By\s*(?:<a [^>]+>([^<]*)</a>)?\s*(?:<span>\s*On\s*([^<]+)</span>)?"))
                yield return new Listing(Listing.Zm,Text(m.Groups[2].Value),ZmRoot+";sa=view;down="+m.Groups[1].Value,Text(m.Groups[3].Value),"",Day(m.Groups[4].Value));
        }
        internal static string ZmCover(Listing item,CancellationToken stop)
        {
            if(item.Source!=Listing.Zm || !Valid(item)) return null;
            string html=Page(item.Url,stop);
            foreach(Match match in Regex.Matches(html,@"<img\b[^>]{0,500}?\bsrc=""([^""]+)""",RegexOptions.IgnoreCase))
            {
                string url=WebUtility.HtmlDecode(match.Groups[1].Value);
                const string prefix="https://improxy.zombiemodding.com/fetch/";
                if(url.StartsWith(prefix,StringComparison.Ordinal)) url=Uri.UnescapeDataString(url.Substring(prefix.Length));
                if(url.StartsWith("http://",StringComparison.Ordinal)) url="https://"+url.Substring(7);
                if(UgxCatalog.PublicCover(url)) return url;
            }
            return null;
        }
        internal static IEnumerable<Listing> ZwrPage(string html,string path,string category)
        {
            string prefix=ZwrRoot+path+"/";
            foreach(Match m in Regex.Matches(html,@"<a\s+href="""+Regex.Escape(prefix)+@"([a-z0-9-]+)""[^>]*>(.*?)</a>",RegexOptions.Singleline))
            {
                string body=m.Groups[2].Value;
                string img=Regex.Match(body,@"<img\b[^>]*\bsrc=""([^""]+)""").Groups[1].Value;
                string title=Regex.Match(body,@"<img\b[^>]*\balt=""([^""]+)""").Groups[1].Value;
                yield return new Listing(Listing.Zwr,Text(title==""?body:title),prefix+m.Groups[1].Value,category,Photo.IsMatch(img)?img:"");
            }
        }
        internal static Dictionary<string,string> RecordBoards(string html)
        {
            var boards=new Dictionary<string,string>();
            foreach(Match m in Regex.Matches(html,@"<a\s+href="""+Regex.Escape(ZwrRoot)+@"(waw-bo1-customs/[a-z0-9-]+)""[^>]*>(.*?)</a>",RegexOptions.Singleline))
            {
                string name=Text(m.Groups[2].Value);
                if(name!="" && name.Length<=100) boards[m.Groups[1].Value]=name;
            }
            if(boards.Count==0 || boards.Count>50) throw new InvalidDataException("Unexpected ZWR category list.");
            return boards;
        }
        static int LastPage(string html,string pattern)
        {
            return Regex.Matches(html,pattern).Cast<Match>().Select(m=>Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
        }

        internal static void ReadSection(Action read,Action incomplete,CancellationToken stop)
        {
            try {read();}
            catch(Exception ex)
            {
                stop.ThrowIfCancellationRequested();
                if(incomplete==null || !(ex is WebException || ex is IOException || ex is InvalidDataException)) throw;
                incomplete();
            }
        }
        // Sources list newest first, so keep reading pages until one has nothing new.
        internal static List<Listing> Fetch(string source,bool archive,IEnumerable<Listing> known,CancellationToken stop,Action<string> progress,Action incomplete=null)
        {
            var seen=new HashSet<string>(known.Select(x=>x.Url));
            bool more=false;
            var results=new List<Listing>();
            Action<string,IEnumerable<Listing>> add=(name,items)=>{
                var batch=items.Where(Valid).ToList();
                if(batch.Count==0) throw new InvalidDataException("No listings found on "+name+".");
                more=archive || batch.Any(x=>!seen.Contains(x.Url));
                results.AddRange(batch);
                progress(source+"   /   "+results.Count+" listings");
                if(stop.WaitHandle.WaitOne(350)) stop.ThrowIfCancellationRequested();
            };
            if(source==Listing.Repo)
            {
                // Check publication order and recent changes: imported releases can be backdated.
                foreach(string order in archive?new[]{"id"}:new[]{"date","modified"})
                {
                    ReadSection(delegate{
                        int posts=50;
                        more=true;
                        for(int i=1;more && posts==50 && i<=60;i++)
                        {
                            string json;
                            try {json=Page(RepoFeed+order+"&page="+i,stop);}
                            catch(WebException ex)
                            {
                                var response=ex.Response as HttpWebResponse;
                                if(i<=1 || response==null || response.StatusCode!=HttpStatusCode.BadRequest) throw;
                                response.Close();
                                break;
                            }
                            add("the CoD Repo feed",RepoPage(json,out posts));
                        }
                    },incomplete,stop);
                }
                if(!archive && results.Count==0)
                {
                    const string directory="https://callofdutyrepo.com/category/wawmaps/";
                    add(directory,RepoDirectory(Page(directory,stop)));
                }
            }
            else if(source==Listing.Zm)
            {
                // Only released WaW maps: Prototype, Verruckt, Shi No Numa, Der Riese and modded.
                foreach(int cat in new[]{34,31,32,33,67,10,22,23,24,66,25,26,27,28,29,30,7,8,9})
                {
                    ReadSection(delegate{
                        string url=ZmRoot+"&sa=categories&cat="+cat;
                        string first=Page(url,stop);
                        int last=LastPage(first,@"cat="+cat+@";start=(\d{1,4})");
                        more=false;
                        if(last>800) throw new InvalidDataException("Unexpected ZombieModding directory size.");
                        if(first.Contains("sa=view;down=")) add(url,ZmPage(first));
                        for(int n=20;more && n<=last;n+=20)
                        {
                            string page=url+";start="+n;
                            add(page,ZmPage(Page(page,stop)));
                        }
                    },incomplete,stop);
                }
            }
            else if(source==Listing.Zwr)
            {
                var boards=new Dictionary<string,string>{{"waw/high-round","High rounds"}};
                ReadSection(delegate{
                    foreach(var board in RecordBoards(Page(ZwrRoot+"waw-bo1-customs",stop)))
                        boards.Add(board.Key,board.Value);
                },incomplete,stop);
                foreach(var pair in boards)
                {
                    string url=ZwrRoot+pair.Key;
                    ReadSection(()=>add(url,ZwrPage(Page(url,stop),pair.Key,pair.Value)),incomplete,stop);
                }
            }
            if(results.Count==0) throw new InvalidDataException("No results from "+source+".");
            return results.GroupBy(m=>m.Url).Select(g=>g.First()).ToList();
        }
    }

    internal sealed class PublicArtwork
    {
        readonly Dictionary<string,Listing> releases;
        readonly ILookup<string,Listing> byName;

        internal PublicArtwork(IEnumerable<Listing> listings)
        {
            var images=listings.Where(l=>MapIndex.Valid(l) && MapIndex.PublicPhoto(l.Image)).ToList();
            releases=images.ToDictionary(l=>l.Url);
            byName=images.ToLookup(l=>Listing.MatchKey(Regex.Replace(l.Title,@"(?i)\s+(?:\(fixed\)|\[fixed\])\s*$","")));
        }

        static string Unique(IEnumerable<Listing> matches)
        {
            var images=matches.Select(l=>l.Image).Distinct().Take(2).ToArray();
            return images.Length==1?images[0]:null;
        }

        internal string Resolve(Entry map,string ugx)
        {
            if(map==null || map.Issue!=null || map.MatchChoice=="local") return null;
            string key=Listing.MatchKey(map.Title);
            if(map.Stock)
                return Unique(byName[key].Where(l=>l.Source==Listing.Zwr && l.Url.Contains("/waw/high-round/")));
            if(!map.Community) return null;

            // A deliberate UGX correction takes priority over an automatic name match.
            bool manual=map.Topic!=null && map.MatchChoice==map.Topic.Key;
            if(manual && UgxCatalog.PublicCover(ugx)) return ugx;
            if(!manual && map.ReleaseInfo!=null && map.ReleaseInfo.Source==Listing.Repo &&
                MapIndex.Valid(map.ReleaseInfo) && MapIndex.PublicPhoto(map.ReleaseInfo.Image)) return map.ReleaseInfo.Image;
            Listing source;
            if(!manual && map.InstalledFrom!=null && releases.TryGetValue(map.InstalledFrom,out source) && source.Source==Listing.Repo)
                return source.Image;

            var matches=byName[key];
            // The folder can confirm a short name, but never drop an edition such as "Remastered".
            if(!matches.Any() && map.Topic!=null && Listing.FolderConfirmsSubtitle(map,map.Topic.Title))
                matches=byName[Listing.MatchKey(map.Mod)];
            if(!matches.Any() && map.Topic==null && !String.IsNullOrEmpty(map.Mod) && !String.IsNullOrEmpty(map.Id) &&
                (String.Equals(map.OriginalTitle,map.Id,StringComparison.OrdinalIgnoreCase) || key==Listing.MatchKey(map.Id)))
                matches=byName[Listing.MatchKey(map.Mod)];
            string repo=Unique(matches.Where(l=>l.Source==Listing.Repo));
            if(repo!=null) return repo;
            string records=Unique(matches.Where(l=>l.Source==Listing.Zwr && l.Url.Contains("/waw-bo1-customs/")));
            if(records!=null) return records;
            if(UgxCatalog.PublicCover(ugx)) return ugx;
            return null;
        }
    }

    internal sealed class MapResult
    {
        internal static readonly string[] Sorts={"Newest releases","Name A to Z","Most sources",
            "Most viewed on COD Repo","Least viewed on COD Repo","Oldest releases",
            "Name Z to A","Creator A to Z","Installed first","Most record categories",
            "Newest on COD Repo","Oldest on COD Repo"};
        internal Listing[] Links;
        internal Entry Installed;
        internal string Title,Search,Summary,Author;
        internal long Views;
        internal int Records;
        internal string Key {get{return Links[0].Key;}}
        public override string ToString(){return Title;}
        internal string Date(string source)
        {
            // ZWR lists leaderboards, not publication dates. Use the matching WaW release.
            return Links.Where(l=>source==null || source==Listing.Zwr || l.Source==source)
                .Select(l=>l.Date).DefaultIfEmpty("").Max();
        }

        internal static List<MapResult> Build(IEnumerable<Listing> listings,IEnumerable<Entry> installed)
        {
            var local=installed.Where(x=>x.Issue==null).ToList();
            var names=new Dictionary<string,Entry>();
            foreach(var entry in local)
            {
                var aliases=new[]{entry.Title,entry.OriginalTitle,entry.Id,entry.Mod};
                foreach(string alias in aliases.Where(s=>!String.IsNullOrWhiteSpace(s)))
                {
                    string key=Listing.MatchKey(alias);
                    Entry previous;
                    names[key]=names.TryGetValue(key,out previous) && previous!=entry?null:entry;
                }
            }
            // A versioned folder can be the short release name while UGX adds a subtitle.
            var rows=listings.ToList();
            var keys=new HashSet<string>(rows.Select(x=>x.Key));
            var byTopic=local.Where(e=>e.Topic!=null).ToLookup(e=>e.Topic.Url);
            var results=new List<MapResult>();
            foreach(var group in rows.GroupBy(x=>{
                if(x.Source!=Listing.Ugx) return x.Key;
                var entry=byTopic[x.Url].FirstOrDefault();
                if(entry==null || String.IsNullOrWhiteSpace(entry.Mod)) return x.Key;
                string folder=Listing.MatchKey(entry.Mod);
                return keys.Contains(folder) && names[folder]==entry &&
                    Listing.FolderConfirmsSubtitle(entry,x.Title)?folder:x.Key;
            }))
            {
                var links=group.OrderBy(x=>Array.IndexOf(Listing.Sources,x.Source)).ThenByDescending(x=>x.Date,StringComparer.Ordinal).ToArray();
                // ZWR combines WaW and BO1. Include custom records only alongside a WaW release.
                if(links.All(x=>x.Source==Listing.Zwr && !x.Url.Contains("/waw/high-round/"))) continue;
                Entry match;
                names.TryGetValue(group.Key,out match);
                if(match==null) match=local.Find(e=>links.Any(x=>x.Url==e.InstalledFrom || (e.Topic!=null && x.Url==e.Topic.Url)));
                var repo=links.Where(x=>x.Source==Listing.Repo).OrderByDescending(x=>x.Url,StringComparer.Ordinal).FirstOrDefault();
                long views;
                if(repo==null || !Int64.TryParse(Regex.Match(repo.Info,@"([\d,]+) views\b").Groups[1].Value,
                    NumberStyles.AllowThousands,CultureInfo.InvariantCulture,out views)) views=-1;
                string author=links.Where(x=>x.Source==Listing.Ugx || x.Source==Listing.Zm).Select(x=>x.Info).FirstOrDefault(x=>x!="");
                string summary=String.Join("  /  ",links.Select(x=>x.Source==Listing.Repo?"COD Repo":x.Source==Listing.Zwr?"ZWR":x.Source).Distinct());
                results.Add(new MapResult{
                    Links=links,Installed=match,Title=links[0].Title,
                    Views=views,Author=author,Records=links.Count(l=>l.Source==Listing.Zwr),
                    Summary=summary+(author==null?"":"   \u00b7   "+author),
                    Search=Fold(group.Key+" "+String.Join(" ",links.Select(l=>l.Title+" "+l.Info)))
                });
            }
            return results;
        }
        static string Fold(string s)
        {
            return Regex.Replace(s.ToLowerInvariant().Replace('\u00fc','u'),@"[^\p{L}\d]+"," ").Trim();
        }
        internal static IEnumerable<MapResult> Filter(IEnumerable<MapResult> maps,string query,string source,bool hide,int sort)
        {
            string[] words=Fold(query).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            var matches=maps.Where(x=>(!hide || x.Installed==null) && (source==null || x.Links.Any(l=>l.Source==source))
                && words.All(w=>x.Search.Contains(w)));
            var az=StringComparer.CurrentCultureIgnoreCase;
            switch(sort)
            {
                case 1:return matches.OrderBy(x=>x.Title,az);
                case 2:return matches.OrderByDescending(x=>x.Links.Select(l=>l.Source).Distinct().Count()).ThenBy(x=>x.Title,az);
                case 3:return matches.OrderByDescending(x=>x.Views).ThenBy(x=>x.Title,az);
                case 4:return matches.OrderBy(x=>x.Views<0).ThenBy(x=>x.Views).ThenBy(x=>x.Title,az);
                case 5:case 11:
                    string site=sort==11?Listing.Repo:source;
                    return matches.OrderBy(x=>x.Date(site)=="").ThenBy(x=>x.Date(site),StringComparer.Ordinal).ThenBy(x=>x.Title,az);
                case 6:return matches.OrderByDescending(x=>x.Title,az);
                case 7:return matches.OrderBy(x=>x.Author==null).ThenBy(x=>x.Author,az).ThenBy(x=>x.Title,az);
                case 8:return matches.OrderBy(x=>x.Installed==null).ThenBy(x=>x.Title,az);
                case 9:return matches.OrderByDescending(x=>x.Records).ThenBy(x=>x.Title,az);
                case 10:return matches.OrderByDescending(x=>x.Date(Listing.Repo),StringComparer.Ordinal).ThenBy(x=>x.Title,az);
                default:return matches.OrderByDescending(x=>x.Date(source),StringComparer.Ordinal).ThenBy(x=>x.Title,az);
            }
        }
        internal string Subtitle(int sort,string source)
        {
            switch(sort)
            {
                case 3:case 4:return (Views<0?"Views unavailable":Views.ToString("N0")+" views")+"   /   "+Summary;
                case 0:case 5:case 10:case 11:{
                    string date=Date(sort>=10?Listing.Repo:source);
                    return (date==""?"No date":date)+"   /   "+Summary;
                }
                case 7:return (Author??"Unknown creator")+"   /   "+Links[0].Source;
                case 9:return Records==0?Summary:Records+(Records==1?" record category":" record categories")+"   /   "+Summary;
                default:return Summary;
            }
        }
    }
}
