using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace SummoningKey
{
    internal sealed class Release
    {
        public readonly string Url,Title,Author,Key,Name;
        public Release(string url,string title,string author)
        {
            Url=url;
            Key="ugx-"+url.TrimEnd('/').Split('/').Last();
            Title=title;
            Author=author;
            Name=UgxCatalog.Normalize(title);
        }
        public override string ToString(){return Title+"  /  "+Author;}
    }

    internal sealed class UgxCatalog
    {
        const string Forum="https://www.ugx-mods.com/forum/";
        static readonly Regex TopicUrl=new Regex(@"\Ahttps://www\.ugx-mods\.com/forum/(?:map-releases/29|ugx-team-releases/18)/[a-z0-9-]+/[0-9]+/\z");
        static readonly Regex Picture=new Regex(@"(?i)\Ahttps://(?:i\.postimg\.cc|i\.imgur\.com|i\.ibb\.co|images\.steamusercontent\.com|steamuserimages-a\.akamaihd\.net|www\.ugx-mods\.com)/[a-z0-9_./%+-]+\.(?:jpg|png|jpeg)\z");
        static readonly Regex ForumPicture=new Regex(@"\Ahttps://www\.ugx-mods\.com/forum/proxy\.php\?request=(https?%3A%2F%2F[a-z0-9_.%+-]{1,1024})&hash=[a-f0-9]{40}\z",RegexOptions.IgnoreCase);
        readonly Dictionary<string,Release> topics=new Dictionary<string,Release>();
        readonly string folder;
        public IEnumerable<Release> All {get{return topics.Values.OrderBy(r=>r.Title);}}
        public UgxCatalog(string directory)
        {
            folder=directory;
            ReadIndex(Encoding.UTF8.GetString(FieldOfView.Resource("ugx.tsv")));
            var file=Path.Combine(folder,"recent.tsv");
            if(File.Exists(file)) ReadIndex(File.ReadAllText(file));
            file=Path.Combine(folder,"linked.tsv");
            if(File.Exists(file)) ReadIndex(File.ReadAllText(file));
        }
        internal void ReadIndex(string data)
        {
            foreach(string line in data.Split('\n'))
            {
                var fields=line.TrimEnd('\r').Split('\t');
                if(fields.Length!=3 || !TopicUrl.IsMatch(fields[0]) || fields[1].Length>240 || fields[2].Length>80) continue;
                var release=new Release(fields[0],fields[1],fields[2]);
                topics[release.Key]=release;
            }
        }
        static string Clean(string title)
        {
            title=Regex.Replace(title,@"(?i)^(?:\s*\[(?:ugx|release|manager|updated?|t4m(?:/plutonium)?)\]\s*)+","");
            title=Regex.Replace(title,@"(?i)\s+(?:[-\u2013\u2014|]\s*)?[\[(]?(?:(?:with|powered by|w/)\s+)?UGX\s+Mod\b.*$","");
            return Regex.Replace(title,@"(?i)\s+(?:[\[(](?:T4M|v?\d|update|release|link|final|beta)|(?:ver(?:sion)?\.?\s*|v\s*)\d|\d+\.\d+|link up\b|update\b).*","").Trim(' ','-');
        }
        internal static string Normalize(string title)
        {
            string value=Clean(title.ToLowerInvariant().Replace('_',' '));
            value=Regex.Replace(value,@"^(?:nazi[ -]zombies?|zombies?|ugxm?|zm)[ -]+","");
            return Regex.Replace(value,@"[^a-z0-9]","");
        }
        internal Release Match(Entry map)
        {
            var names=new[]{map.OriginalTitle,map.Id,map.Mod}.Where(s=>!String.IsNullOrWhiteSpace(s))
                .Select(Normalize).Where(s=>s.Length>=3).Distinct().ToArray();
            var exact=topics.Values.Where(t=>names.Contains(t.Name)).ToArray();
            if(exact.Length>0) return exact.Length==1?exact[0]:null;
            // Only use a subtitle or edition alias when one release fits.
            var candidates=topics.Values.Where(t=>{
                string shortTitle=Regex.Split(Clean(t.Title),@"[,:\|]|\s+[-\u2013\u2014]\s+")[0];
                string alias=Normalize(Regex.Replace(shortTitle,@"(?i)\s+(?:remastered|remake|edition)$",""));
                return alias.Length>=7 && names.Contains(alias);
            }).Take(2).ToArray();
            return candidates.Length==1?candidates[0]:null;
        }

        string Preference(Entry map)
        {
            return Path.Combine(folder,"map-"+map.Mod+"+"+map.Id+".txt");
        }
        internal void Save(Entry map,string key,int angle)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Preference(map),new[]{key,angle.ToString()});
        }
        internal void Apply(Entry map)
        {
            string path=Preference(map);
            string[] pref=File.Exists(path)?File.ReadAllLines(path):new string[0];
            map.MatchChoice=pref.Length==0?"auto":pref[0];
            int angle;
            if(pref.Length>=2 && Int32.TryParse(pref[1],out angle) && angle>=50 && angle<=120)
                map.SpawnFov=angle;
            Release topic;
            if(map.MatchChoice=="local") return;
            if(pref.Length==0 || !topics.TryGetValue(pref[0],out topic)) topic=Match(map);
            if(topic==null) return;
            map.Topic=topic;
            if(map.Kino && topic.Key=="ugx-8435") return;
            string title=Clean(topic.Title);
            if(title.Length>0) map.Title=title==title.ToLowerInvariant()?
                System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(title):title;
            map.Description=topic.Title+"  /  by "+topic.Author+" on UGX-Mods";
        }

        internal static Release ReadLink(string url,CancellationToken stop)
        {
            url=url.Trim().Split('#','?')[0].TrimEnd('/')+"/";
            if(!TopicUrl.IsMatch(url))
                throw new InvalidDataException("Paste the first page of a www.ugx-mods.com World at War release.");
            string page=Encoding.UTF8.GetString(Download(url,2500000,stop));
            var post=Regex.Match(page,@"<div id=""msg_\d+"" class=""post post-type-post"">");
            var title=Regex.Match(page,@"<title>([^<]+?) in (?:Map Releases|UGX Team Releases)");
            var by=Regex.Matches(page.Substring(0,post.Index),@"title=""View the profile of ([^""]+)""");
            if(!post.Success || !title.Success || by.Count==0)
                throw new InvalidDataException("Could not read the release title or author.");
            return new Release(url,Plain(title.Groups[1].Value),Plain(by[by.Count-1].Groups[1].Value));
        }
        internal void Remember(Release release)
        {
            string line=release.Url+"\t"+release.Title+"\t"+release.Author;
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder,"linked.tsv"),line+Environment.NewLine);
            ReadIndex(line);
        }

        static byte[] Download(string url,int max,CancellationToken stop,bool image=false)
        {
            stop.ThrowIfCancellationRequested();
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.UserAgent="Mozilla/5.0 SummoningKey/1.0";
            request.AllowAutoRedirect=false;
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            request.Timeout=request.ReadWriteTimeout=10000;
            using(stop.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse())
            {
                // Some UGX proxy links serve an image; others redirect to the image host.
                if(image && (int)response.StatusCode>=300 && (int)response.StatusCode<400)
                {
                    Uri target;
                    if(!Uri.TryCreate(request.RequestUri,response.Headers["Location"],out target))
                        throw new InvalidDataException("Unsupported UGX image redirect.");
                    string next=UseHttps(target.AbsoluteUri);
                    if(!AllowedPicture(next)) throw new InvalidDataException("Unsupported UGX image redirect.");
                    response.Close();
                    return Download(next,max,stop);
                }
                if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>max)
                    throw new InvalidDataException("Unexpected response from "+request.Host);
                using(var stream=response.GetResponseStream())
                using(var buffer=new MemoryStream())
                {
                    byte[] bytes=new byte[16384];
                    int n;
                    while((n=stream.Read(bytes,0,bytes.Length))>0)
                    {
                        if(buffer.Length+n>max) throw new InvalidDataException("UGX download exceeds size limit.");
                        buffer.Write(bytes,0,n);
                    }
                    return buffer.ToArray();
                }
            }
        }
        static string Plain(string text)
        {
            return Regex.Replace(WebUtility.HtmlDecode(text),@"\s+"," ").Trim();
        }
        internal static string ParseBoard(string html)
        {
            var lines=new StringBuilder();
            foreach(Match m in Regex.Matches(html,@"class=""subject-topic-link""><a href=""([^""]+)"">([^<]+)</a></h3>.{0,300}?class=""sub_info"">by <a [^>]+>([^<]+)</a>",RegexOptions.Singleline))
            {
                string url=m.Groups[1].Value;
                if(!TopicUrl.IsMatch(url) || Regex.IsMatch(url,@"/(?:1173|2173|214)/$")) continue;
                lines.AppendLine(url+"\t"+Plain(m.Groups[2].Value)+"\t"+Plain(m.Groups[3].Value));
            }
            if(lines.Length==0) throw new InvalidDataException("UGX board format changed.");
            return lines.ToString();
        }
        internal string UpdateIndex(CancellationToken stop)
        {
            string file=Path.Combine(folder,"recent.tsv");
            var fresh=new StringBuilder();
            foreach(string section in new[]{"map-releases/29/","ugx-team-releases/18/"})
            {
                string html=Encoding.UTF8.GetString(Download(Forum+section,2000000,stop));
                fresh.Append(ParseBoard(html));
            }
            if(File.Exists(file)) fresh.Insert(0,File.ReadAllText(file));
            string result=String.Join("\n",fresh.ToString().Split('\n').Select(s=>s.Trim()).Where(s=>s.Length>0)
                .GroupBy(s=>s.Split('\t')[0]).Select(g=>g.Last()))+"\n";
            stop.ThrowIfCancellationRequested();
            Directory.CreateDirectory(folder);
            File.WriteAllText(file,result);
            return result;
        }
        static string UseHttps(string url)
        {
            return url.StartsWith("http://",StringComparison.OrdinalIgnoreCase)?"https://"+url.Substring(7):url;
        }

        static bool AllowedPicture(string url)
        {
            var proxy=ForumPicture.Match(url);
            if(proxy.Success)
            {
                // Validate the embedded image host too, but fetch only the signed UGX URL.
                url=UseHttps(Uri.UnescapeDataString(proxy.Groups[1].Value));
                if(Regex.IsMatch(url,@"(?i)\Ahttps://www\.mediafire\.com/convkey/[a-f0-9]+/[a-z0-9_-]+\.(?:jpg|jpeg|png)\z")) return true;
            }
            return Picture.IsMatch(url) && url.IndexOf("/Themes/",StringComparison.OrdinalIgnoreCase)<0;
        }
        internal static IEnumerable<string> Images(string html)
        {
            var post=Regex.Match(html,@"<div id=""msg_\d+"" class=""post post-type-post"">");
            if(!post.Success) throw new InvalidDataException("Could not identify the UGX release post.");
            string body=html.Substring(post.Index);
            int end=body.IndexOf("class=\"ugx-reactions-wrapper\"",StringComparison.Ordinal);
            if(end<0) throw new InvalidDataException("UGX post boundary missing.");
            body=body.Substring(0,end);
            foreach(Match m in Regex.Matches(body,@"(?i)<img\b[^>]{0,500}?\bsrc=""([^""]+)"""))
            {
                string url=UseHttps(WebUtility.HtmlDecode(m.Groups[1].Value));
                if(AllowedPicture(url)) yield return url;
            }
            foreach(Match m in Regex.Matches(body,@"https://www\.youtube(?:-nocookie)?\.com/embed/([\w-]{11})\b"))
                yield return "https://i.ytimg.com/vi/"+m.Groups[1].Value+"/hqdefault.jpg";
        }
        internal int Fetch(Release topic,CancellationToken stop)
        {
            if(!TopicUrl.IsMatch(topic.Url)) throw new InvalidDataException("Invalid UGX release URL.");
            string html=Encoding.UTF8.GetString(Download(topic.Url,2500000,stop));
            Directory.CreateDirectory(folder);
            int count=0;
            string error=null;
            foreach(string url in Images(html).Distinct().Take(12))
            {
                stop.ThrowIfCancellationRequested();
                try
                {
                    if(count>0 && url.StartsWith("https://i.ytimg.com/")) break;
                    byte[] bytes=Download(url,6000000,stop,true);
                    using(var stream=new MemoryStream(bytes))
                    using(var photo=Image.FromStream(stream,false,true))
                    {
                        if(photo.Width<400 || photo.Height<210 || photo.Width<photo.Height ||
                            photo.Width>photo.Height*3 || (long)photo.Width*photo.Height>16000000) continue;
                        int w=Math.Min(photo.Width,1280), h=w*photo.Height/photo.Width;
                        using(var thumb=new Bitmap(photo,w,h))
                        {
                            string path=Path.Combine(folder,topic.Key+"-"+count+".jpg");
                            using(var data=new MemoryStream())
                            {
                                thumb.Save(data,ImageFormat.Jpeg);
                                File.WriteAllBytes(path,data.ToArray());
                            }
                        }
                    }
                    if(++count==6) break;
                }
                catch(Exception ex)
                {
                    stop.ThrowIfCancellationRequested();
                    if(!(ex is WebException || ex is InvalidDataException || ex is ArgumentException || ex is OutOfMemoryException)) throw;
                    error=ex.Message;
                }
            }
            if(count==0 && error!=null) throw new InvalidDataException(error);
            return count;
        }
    }
}
