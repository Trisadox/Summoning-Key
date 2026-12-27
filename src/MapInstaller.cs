using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace SummoningKey
{
    internal static class MapInstaller
    {
        internal const string Receipt="summoning-key-source.txt";
        const long MaxSize=12L*1024*1024*1024;
        static readonly Regex DataFile=new Regex(@"(?i)\A(?:[a-z0-9_][a-z0-9_ .-]*\.(?:ff|arena|iwd|csv|files)|ugx_userconfig\.cfg|disableXboxController\.cfg)\z");
        static readonly Regex Device=new Regex(@"(?i)\A(?:con|prn|aux|nul|com\d|lpt\d)(?:\.|$)");

        static bool ValidSegment(string name)
        {
            return name.Length<=100 && Library.SafeModFolder.IsMatch(name) && !name.EndsWith(".") &&
                !name.EndsWith(" ") && !Device.IsMatch(name);
        }

        internal static string Extractor()
        {
            string folder=Path.Combine(Application.StartupPath,"7zip");
            string tool=Path.Combine(folder,"7z.exe");
            CheckTool(tool,"DC0493429FE28136FCB177A0E77C9875CBB3B0BFF5F2F8EEBA4DF302E98CEF76");
            CheckTool(Path.Combine(folder,"7z.dll"),"500DB9EB17F3C21B729BA41DD02ECFE1823DA05028C7E4BA129084CC74CC364E");
            return tool;
        }
        static void CheckTool(string path,string digest)
        {
            if(File.Exists(path))
                using(var sha=SHA256.Create())
                using(var input=File.OpenRead(path))
                    if(BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==digest) return;
            throw new InvalidDataException("Missing or incorrect 7-Zip helper. Extract the entire Summoning-Key-Windows.zip and keep the 7zip folder beside Summoning Key.exe. You can still use Download.");
        }

        static void Run(string tool,string args,CancellationToken stop,Action<Stream> read)
        {
            stop.ThrowIfCancellationRequested();
            var info=new ProcessStartInfo(tool,args){UseShellExecute=false,CreateNoWindow=true,
                WorkingDirectory=Path.GetDirectoryName(tool),RedirectStandardOutput=true,RedirectStandardInput=true,
                RedirectStandardError=true};
            using(var process=Process.Start(info))
            {
                process.StandardInput.Close();
                process.BeginErrorReadLine();
                Action terminate=delegate{
                    try {if(!process.HasExited) process.Kill();}
                    catch(InvalidOperationException){if(!process.HasExited) throw;}
                };
                using(stop.Register(terminate))
                {
                    try {read(process.StandardOutput.BaseStream);process.WaitForExit();}
                    finally {if(!process.HasExited){terminate();process.WaitForExit();}}
                }
                stop.ThrowIfCancellationRequested();
                if(process.ExitCode!=0) throw new InvalidDataException("Cannot unpack this package. Use Download for manual installation.");
            }
        }
        static string[] Members(string manifest)
        {
            var paths=new List<string>();
            long total=0;
            foreach(string block in manifest.Replace("\r","").Split(new[]{"\n\n"},StringSplitOptions.RemoveEmptyEntries))
            {
                var path=Regex.Match(block,@"(?m)^Path = ([^\n]+)$").Groups[1].Value.Replace('/','\\');
                string leaf=Path.GetFileName(path);
                if(!DataFile.IsMatch(leaf)) continue;
                var parts=path.Split('\\');
                if(parts.Length>8 || !parts.All(ValidSegment))
                    throw new InvalidDataException("Unsupported map path in the archive: "+path);
                if(Regex.IsMatch(block,@"(?m)^(?:Encrypted = \+|Folder = \+|(?:Symbolic Link|Hard Link|Alternate Stream) = .+)"))
                    throw new InvalidDataException("Expected an unencrypted regular map file: "+path);
                var size=Regex.Match(block,@"(?m)^Size = (\d+)$");
                long bytes;
                if(size.Success)
                {
                    if(!Int64.TryParse(size.Groups[1].Value,out bytes) || bytes>MaxSize-total)
                        throw new InvalidDataException("Map exceeds the 12 GB extraction limit.");
                    total+=bytes;
                }
                paths.Add(path);
            }
            if(paths.Count==0 || paths.Count>256 || paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Count ||
                paths.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=1 ||
                !paths.Any(p=>String.Equals(Path.GetFileName(p),"mod.ff",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Expected a single WaW mod folder containing mod.ff. Use Download for this package.");
            return paths.ToArray();
        }
        static string Unpack(string tool,string package,string stage,CancellationToken stop)
        {
            string format;
            switch(Path.GetExtension(package).ToLowerInvariant())
            {
                case ".exe":format="nsis";break;
                case ".zip":format="zip";break;
                case ".7z":format="7z";break;
                case ".rar":
                    using(var input=File.OpenRead(package)) {input.Position=6;format=input.ReadByte()==1?"rar5":"rar";}
                    break;
                default:throw new InvalidDataException("Unsupported map package.");
            }
            string args=" -t"+format+" -sccUTF-8 -bd -spd -p- -- \""+package+"\"";
            string manifest=null;
            Run(tool,"l -slt -ba"+args,stop,stream=>{
                using(var reader=new StreamReader(stream,Encoding.UTF8))
                {
                    var buffer=new char[1048576];
                    int count=reader.ReadBlock(buffer,0,buffer.Length);
                    if(count==buffer.Length) throw new InvalidDataException("Archive has too many entries.");
                    manifest=new string(buffer,0,count);
                }
            });
            var paths=Members(manifest);
            string folder=Path.GetFileName(Path.GetDirectoryName(paths[0]));
            if(String.IsNullOrEmpty(folder) || folder.Equals("mods",StringComparison.OrdinalIgnoreCase))
                folder=Path.GetFileNameWithoutExtension(package);
            if(!ValidSegment(folder) || folder.Equals(FieldOfView.Mod,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid map folder name. Use Download to install manually.");
            string target=Directory.CreateDirectory(Path.Combine(stage,"data",folder)).FullName;
            if(format=="nsis")
            {
                // NSIS is solid-compressed. Unpack only data members in one pass, never the installer or its plugins.
                string list=Path.Combine(stage,"members.txt");
                File.WriteAllLines(list,paths,new UTF8Encoding(false));
                Run(tool,"e -aos -sns- -scsUTF-8 -i@\""+list+"\" -o\""+target+"\""+args,stop,
                    s=>s.CopyTo(Stream.Null));
            }
            else
            {
                // Archive paths, links and permissions never reach the filesystem.
                long remaining=MaxSize;
                var buffer=new byte[131072];
                foreach(string path in paths)
                    using(var output=new FileStream(Path.Combine(target,Path.GetFileName(path)),FileMode.CreateNew,FileAccess.Write))
                        Run(tool,"e -so"+args+" \""+path+"\"",stop,s=>{
                            int count;
                            while((count=s.Read(buffer,0,buffer.Length))>0)
                            {
                                stop.ThrowIfCancellationRequested();
                                if((remaining-=count)<0) throw new InvalidDataException("Map exceeds the 12 GB extraction limit.");
                                output.Write(buffer,0,count);
                            }
                        });
            }
            var files=new DirectoryInfo(target).GetFileSystemInfos();
            if(files.Length!=paths.Length || files.Any(f=>!(f is FileInfo) || (f.Attributes&FileAttributes.ReparsePoint)!=0 || !DataFile.IsMatch(f.Name)) ||
                files.Cast<FileInfo>().Sum(f=>f.Length)>MaxSize || paths.Any(p=>!File.Exists(Path.Combine(target,Path.GetFileName(p)))))
                throw new InvalidDataException("The extracted map did not match its file list.");
            return target;
        }

        internal static string Install(string local,string package,Listing release,CancellationToken stop)
        {
            if(!MapIndex.Valid(release) || release.Source==Listing.Zwr) throw new InvalidDataException("Choose a map release.");
            string stage=Path.GetDirectoryName(package);
            string target=Unpack(Extractor(),package,stage,stop);
            var catalog=new Library(local);
            var maps=catalog.InspectPackage(target);
            if(maps.Length==0 || maps.Any(x=>x.Issue!=null) || new FileInfo(Path.Combine(target,"mod.ff")).Length==0)
                throw new InvalidDataException("No complete playable WaW map found. Nothing was installed.");
            catalog.Scan();
            string name=Path.GetFileName(target);
            string destination=Path.Combine(catalog.LocalMods,name);
            if(Directory.Exists(destination) || catalog.Maps.Any(x=>String.Equals(x.Mod,name,StringComparison.OrdinalIgnoreCase) ||
                x.InstalledFrom==release.Url || (!x.Stock && maps.Any(m=>m.Id.Length>=4 && String.Equals(x.Id,m.Id,StringComparison.OrdinalIgnoreCase)))))
                throw new IOException("A copy of this map already exists. No files were replaced.");
            // Keep the exact selection available even if the online listing or local cache disappears.
            File.WriteAllLines(Path.Combine(target,Receipt),new[]{release.Url,release.Row});
            Directory.CreateDirectory(catalog.LocalMods);
            stop.ThrowIfCancellationRequested();
            if(Manager.GameRunning()) throw new IOException("Close World at War before installing.");
            Directory.Move(target,destination);
            try
            {
                catalog.Scan();
                var installed=catalog.Maps.Where(x=>x.Folder==destination && x.Issue==null && x.InstalledFrom==release.Url).ToArray();
                if(!maps.All(m=>installed.Any(x=>x.Id==m.Id))) throw new InvalidDataException("WaW could not detect the installed map.");
                return installed[0].Title;
            }
            catch
            {
                Directory.Move(destination,target);
                throw;
            }
        }
    }
}
