using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mime;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SummoningKey
{
    internal sealed class MapDownload
    {
        readonly Uri link;
        readonly string label;
        internal readonly Uri BrowserPage;
        const long Limit=8L*1024*1024*1024;
        sealed class BrowserRequired : IOException
        {
            internal BrowserRequired():base("This host needs a browser. Choose Open mirror or Release page to continue."){}
        }
        static readonly Regex Package=new Regex(@"\.(exe|zip|rar|7z)\z",RegexOptions.IgnoreCase);
        static readonly Regex Button=new Regex(@"<a\b[^>]{0,4096}>",RegexOptions.IgnoreCase);
        static readonly Regex Href=new Regex(@"(?:^|\s)href\s*=\s*([""'])(.*?)\1",RegexOptions.IgnoreCase|RegexOptions.Singleline);
        static readonly Regex MediaKey=new Regex(@"\A/(?:(?:file|file_premium|download|view)/|\?)([a-zA-Z0-9]+)(?:/|\?|$)",RegexOptions.IgnoreCase);

        MapDownload(Uri url,string name,Uri page=null){link=url;label=name;BrowserPage=page;}
        public override string ToString(){return label;}

        static bool Secure(Uri url)
        {
            return url!=null && url.IsAbsoluteUri && url.Scheme=="https" && url.IsDefaultPort &&
                url.UserInfo.Length==0 && url.HostNameType==UriHostNameType.Dns;
        }
        static bool MediaPage(Uri url)
        {
            return Secure(url) && (url.Host=="www.mediafire.com" || url.Host=="mediafire.com") &&
                MediaKey.IsMatch(url.PathAndQuery);
        }
        static bool MediaFile(Uri url)
        {
            return Secure(url) && Regex.IsMatch(url.Host,@"^download\d+\.mediafire\.com$");
        }
        static bool Allowed(Uri url)
        {
            if(!Secure(url)) return false;
            return MediaPage(url) || MediaFile(url) ||
                (url.Host=="zombiemodding.com" && Regex.IsMatch(url.PathAndQuery,@"^/index\.php\?action=downloads;sa=downfile;id=\d+(;mirror=\d+)?$")) ||
                (url.Host=="callofdutyrepo.com" && url.AbsolutePath.StartsWith("/wp-content/uploads/",StringComparison.Ordinal) && Package.IsMatch(url.AbsolutePath)) ||
                (url.Host=="drive.google.com" && url.AbsolutePath=="/uc") ||
                (url.Host=="drive.usercontent.google.com" && url.AbsolutePath=="/download") ||
                (url.Host=="onedrive.live.com" && url.AbsolutePath.StartsWith("/download",StringComparison.Ordinal)) ||
                url.Host.EndsWith(".files.1drv.com",StringComparison.Ordinal) ||
                url.Host.EndsWith(".livefilestore.com",StringComparison.Ordinal);
        }
        static Uri Target(string tag)
        {
            var value=WebUtility.HtmlDecode(Href.Match(tag).Groups[2].Value).Trim();
            if(value.StartsWith("//",StringComparison.Ordinal)) value="https:"+value;
            if(value.StartsWith("http://",StringComparison.OrdinalIgnoreCase)) value="https://"+value.Substring(7);
            Uri url;
            return Uri.TryCreate(value,UriKind.Absolute,out url) && Secure(url)?url:null;
        }
        internal static MapDownload[] Find(Listing item,CancellationToken stop)
        {
            if(!MapIndex.Valid(item) || item.Source==Listing.Zwr) throw new InvalidDataException("Select a map release.");
            var html=Encoding.UTF8.GetString(UgxCatalog.Download(item.Url,3000000,stop,false,true));
            return Parse(item,html).GroupBy(c=>c.link.AbsoluteUri).Select(g=>g.First())
                .OrderByDescending(c=>MediaPage(c.link)).Take(16).ToArray();
        }
        internal static IEnumerable<MapDownload> Parse(Listing item,string html)
        {
            if(!MapIndex.Valid(item) || item.Source==Listing.Zwr) yield break;
            if(item.Source==Listing.Ugx) html=UgxCatalog.FirstPost(html);
            foreach(Match match in Button.Matches(html))
            {
                string tag=match.Value;
                Uri url=Target(tag);
                if(url==null) continue;
                bool standalone=item.Source==Listing.Ugx?!tag.Contains("forum-download"):item.Source==Listing.Repo &&
                    !tag.Contains("elementor-button") && !tag.Contains("codr-dl-btn") && !tag.Contains("codr-mirror-link");
                if(standalone && !MediaPage(url)) continue;
                if(item.Source==Listing.Zm)
                {
                    // Rebuild the public link from the listing ID, not the page's session-specific URL.
                    string primary=item.Url.Replace(";sa=view;down=",";sa=downfile;id=");
                    if(url.Host!="zombiemodding.com" || url.AbsolutePath!="/index.php") continue;
                    string action=Regex.Match(url.Query,@"[?&](action=downloads;sa=downfile;id=\d+(?:;mirror=1)?)\z").Groups[1].Value;
                    string canonical=url.GetLeftPart(UriPartial.Path)+"?"+action;
                    if(canonical==primary || canonical==primary+";mirror=1")
                        yield return new MapDownload(new Uri(canonical),canonical==primary?"ZombieModding  /  Primary":"ZombieModding  /  Mirror");
                    continue;
                }
                string name;
                Uri page=null;
                if(MediaPage(url))
                {
                    string path=Uri.UnescapeDataString(url.AbsolutePath).TrimEnd('/');
                    if(path.EndsWith("/file",StringComparison.OrdinalIgnoreCase)) path=path.Substring(0,path.Length-5);
                    string hint=path.Split('/').Last().Replace('+',' ');
                    if(hint.Contains(".") && !Package.IsMatch(hint)) continue;
                    if(standalone && (!Package.IsMatch(hint) || hint.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                        Listing.MatchKey(Path.GetFileNameWithoutExtension(hint))!=item.Key)) continue;
                    // Some authors link the T4M engine patch alongside the actual level.
                    if(Regex.IsMatch(hint,@"(?i)^T4M(?:[ _.-]|$)") && !item.Title.StartsWith("T4M",StringComparison.OrdinalIgnoreCase)) continue;
                    page=url;
                    name="MediaFire  /  "+(hint.Length>0?hint:"Map file");
                }
                else if(url.Host=="drive.google.com")
                {
                    var id=Regex.Match(url.PathAndQuery,@"(?:^/file/d/|[?&]id=)([A-Za-z0-9_-]{10,128})(?:/|&|$)");
                    if(!id.Success) continue;
                    page=new Uri("https://drive.google.com/file/d/"+id.Groups[1].Value+"/view");
                    url=new Uri("https://drive.google.com/uc?export=download&id="+id.Groups[1].Value);
                    name="Google Drive  /  Public file";
                }
                else if(url.Host=="onedrive.live.com") name="OneDrive  /  Direct download";
                else if(MediaFile(url) || url.Host=="callofdutyrepo.com") name=url.Host+"  /  "+url.Segments.Last();
                else continue;
                if(Allowed(url)) yield return new MapDownload(url,name,page);
            }
        }
        internal static Uri MediaButton(string html)
        {
            foreach(Match match in Button.Matches(html))
            {
                if(!Regex.IsMatch(match.Value,@"\sid\s*=\s*[""']downloadButton[""']",RegexOptions.IgnoreCase)) continue;
                Uri url=Target(match.Value);
                if(MediaFile(url)) return url;
            }
            throw new BrowserRequired();
        }

        internal bool IsMediaFire {get{return MediaPage(BrowserPage);}}

        internal string ExpectedName
        {
            get
            {
                if(!IsMediaFire) return null;
                string path=BrowserPage.AbsolutePath.TrimEnd('/');
                if(path.EndsWith("/file",StringComparison.OrdinalIgnoreCase)) path=path.Substring(0,path.Length-5);
                string name=Uri.UnescapeDataString(path.Split('/').Last()).Replace('+',' ');
                return name.Length<=180 && Package.IsMatch(name) && name.IndexOfAny(Path.GetInvalidFileNameChars())<0?name:null;
            }
        }

        internal bool MatchesOrigin(Uri origin)
        {
            if(!IsMediaFire || !MediaFile(origin)) return false;
            var parts=origin.AbsolutePath.Split('/');
            return parts.Length>=3 && parts[parts.Length-2]==MediaKey.Match(BrowserPage.PathAndQuery).Groups[1].Value;
        }

        internal HttpWebResponse OpenPreferred(IEnumerable<MapDownload> alternatives,CancellationToken stop)
        {
            foreach(var candidate in new[]{this}.Concat(alternatives))
            {
                stop.ThrowIfCancellationRequested();
                try {return candidate.Open(stop);}
                catch(WebException ex)
                {
                    if(ex.Response!=null) ex.Response.Close();
                    stop.ThrowIfCancellationRequested();
                    if(ex.Status==WebExceptionStatus.TrustFailure || ex.Status==WebExceptionStatus.SecureChannelFailure) throw;
                    if(BrowserPage==null && candidate==this && !alternatives.Any()) throw;
                }
                catch(BrowserRequired){continue;}
            }
            // Do not scrape challenge pages or replay browser credentials.
            if(BrowserPage!=null) return null;
            throw new BrowserRequired();
        }

        internal HttpWebResponse Open(CancellationToken stop)
        {
            Uri url=link;
            for(int i=0;i<7;i++)
            {
                stop.ThrowIfCancellationRequested();
                if(!Allowed(url)) throw new BrowserRequired();
                var request=(HttpWebRequest)WebRequest.Create(url);
                request.UserAgent="Mozilla/5.0 SummoningKey/1.1";
                request.AllowAutoRedirect=false;
                request.Timeout=25000;request.ReadWriteTimeout=60000;
                using(stop.Register(request.Abort))
                {
                    var response=(HttpWebResponse)request.GetResponse();
                    bool keep=false;
                    try
                    {
                        if((int)response.StatusCode>=300 && (int)response.StatusCode<400)
                        {
                            Uri target;
                            if(!Uri.TryCreate(url,response.Headers["Location"],out target)) throw new BrowserRequired();
                            url=target;
                            continue;
                        }
                        if(response.StatusCode!=HttpStatusCode.OK) throw new BrowserRequired();
                        if(MediaPage(url) && response.ContentType.StartsWith("text/html",StringComparison.OrdinalIgnoreCase))
                        {
                            using(var reader=new StreamReader(response.GetResponseStream()))
                            {
                                var buffer=new char[1000000];
                                int length=reader.ReadBlock(buffer,0,buffer.Length);
                                url=MediaButton(new string(buffer,0,length));
                            }
                            continue;
                        }
                        if(response.ContentType.StartsWith("text/",StringComparison.OrdinalIgnoreCase) ||
                            response.ContentLength==0) throw new BrowserRequired();
                        if(response.ContentLength>Limit) throw new InvalidDataException("File exceeds the 8 GB in-app limit.");
                        FileName(response);
                        keep=true;
                        return response;
                    }
                    finally {if(!keep) response.Close();}
                }
            }
            throw new BrowserRequired();
        }
        internal static string FileName(HttpWebResponse response)
        {
            string header=response.Headers["Content-Disposition"];
            string name=String.IsNullOrWhiteSpace(header)?null:new ContentDisposition(header).FileName;
            if(String.IsNullOrWhiteSpace(name)) name=Uri.UnescapeDataString(response.ResponseUri.Segments.Last()).Replace('+',' ');
            if(name.Length>180 || !Package.IsMatch(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
               Regex.IsMatch(name,@"[\p{Cf}\p{Cc}]|^(?:con|prn|aux|nul|com\d|lpt\d)\.",RegexOptions.IgnoreCase))
                throw new InvalidDataException("This host did not return an EXE, ZIP, RAR or 7Z file. Open the release page instead.");
            return name;
        }
        internal static bool Matches(string extension,byte[] bytes,int count)
        {
            if(count<8) return false;
            string magic=BitConverter.ToString(bytes,0,8);
            switch(extension.ToLowerInvariant())
            {
                case ".exe":return magic.StartsWith("4D-5A");
                case ".zip":return magic.StartsWith("50-4B-03-04");
                case ".rar":return magic.StartsWith("52-61-72-21-1A-07");
                case ".7z":return magic.StartsWith("37-7A-BC-AF-27-1C");
                default:return false;
            }
        }
        // .NET Framework's path validation rejects NTFS alternate data streams.
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string name,uint access,FileShare share,IntPtr security,
            FileMode mode,FileAttributes attributes,IntPtr template);

        internal bool FromMirror(string path,DateTime since)
        {
            var file=new FileInfo(path);
            if(!IsMediaFire || !file.Exists || file.CreationTimeUtc<since || file.LastWriteTimeUtc<since ||
                !Package.IsMatch(file.Name) || file.Length<8 || file.Length>Limit ||
                (file.Attributes&FileAttributes.ReparsePoint)!=0) return false;
            const uint GenericRead=0x80000000;
            using(var handle=CreateFile(path+":Zone.Identifier",GenericRead,FileShare.Read,IntPtr.Zero,
                FileMode.Open,FileAttributes.Normal,IntPtr.Zero))
            {
                if(handle.IsInvalid) return false;
                using(var reader=new StreamReader(new FileStream(handle,FileAccess.Read)))
                {
                    if(reader.BaseStream.Length>16384) return false;
                    string line;
                    while((line=reader.ReadLine())!=null)
                    {
                        Uri origin;
                        if(line.StartsWith("HostUrl=",StringComparison.OrdinalIgnoreCase) &&
                            Uri.TryCreate(line.Substring(8),UriKind.Absolute,out origin)) return MatchesOrigin(origin);
                    }
                }
            }
            return false;
        }

        internal static string Import(Library library,Listing release,string file,CancellationToken stop)
        {
            string stage=Directory.CreateDirectory(Path.Combine(library.Data,"Install-"+Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string path=Path.Combine(stage,Path.GetFileName(file));
                using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                {
                    if(input.Length>Limit) throw new InvalidDataException("File exceeds the 8 GB in-app limit.");
                    Save(input,input.Length,path,stop,n=>{});
                }
                return MapInstaller.Install(library.Local,path,release,stop);
            }
            finally {Directory.Delete(stage,true);}
        }

        static void MarkInternet(string file)
        {
            const uint GenericWrite=0x40000000;
            using(var handle=CreateFile(file+":Zone.Identifier",GenericWrite,FileShare.None,IntPtr.Zero,
                FileMode.Create,FileAttributes.Normal,IntPtr.Zero))
            {
                if(handle.IsInvalid) throw new IOException("Could not apply Windows download protection. Choose a local NTFS folder.");
                using(var writer=new StreamWriter(new FileStream(handle,FileAccess.Write),Encoding.ASCII))
                    writer.Write("[ZoneTransfer]\r\nZoneId=3\r\n");
            }
        }
        internal static void Save(Stream input,long length,string path,CancellationToken stop,Action<long> progress)
        {
            string temp=Path.Combine(Path.GetDirectoryName(path),Path.GetRandomFileName()+".partial");
            bool created=false;
            try
            {
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    created=true;
                    var buffer=new byte[131072];
                    long total=0;
                    int n=0;
                    while(n<8)
                    {
                        stop.ThrowIfCancellationRequested();
                        int read=input.Read(buffer,n,8-n);
                        if(read==0) break;
                        n+=read;
                    }
                    if(!Matches(Path.GetExtension(path),buffer,n)) throw new InvalidDataException("File content does not match its extension.");
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    do
                    {
                        stop.ThrowIfCancellationRequested();
                        total+=n;
                        if(total>Limit || (length>=0 && total>length)) throw new InvalidDataException("Unexpected package size.");
                        output.Write(buffer,0,n);
                        if(clock.ElapsedMilliseconds>=180){progress(total);clock.Restart();}
                    } while((n=input.Read(buffer,0,buffer.Length))!=0);
                    if(length>=0 && total!=length) throw new InvalidDataException("Download interrupted. The file is incomplete.");
                    progress(total);
                }
                stop.ThrowIfCancellationRequested();
                MarkInternet(temp);
                stop.ThrowIfCancellationRequested();
                File.Move(temp,path);
                created=false;
            }
            finally {if(created) File.Delete(temp);}
        }
    }
}
