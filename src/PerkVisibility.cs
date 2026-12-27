using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SummoningKey
{
    internal static class PerkVisibility
    {
        // PC T4 XModel: four 28-byte XModelLodInfo entries, followed by the
        // collision data and bounds. The inline name follows the 228-byte model.
        const int ModelSize=228,Lods=40,Stride=28;
        const float FarDistance=1000000f;
        const int ZoneLimit=384*1024*1024;
        const string Suffix=".sk-perks-";
        static readonly byte[] Header=Encoding.ASCII.GetBytes("IWffu100");
        static readonly byte[] Far=BitConverter.GetBytes(FarDistance);
        static readonly Regex Machine=new Regex(@"(?i)\A(?:[a-z0-9]+_)*(?:vending_[a-z0-9_]+|(?:perk_?machine|vendingmachine|perk_?a_?cola|wunderfizz)(?:_[a-z0-9_]+)?|pack_?a_?punch(?:_on|_off)?)\z",RegexOptions.CultureInvariant);

        internal static int Extend(byte[] zone)
        {
            int changes=0;
            for(int start=0;start+ModelSize<zone.Length;start++)
            {
                if(zone[start]!=255 || BitConverter.ToInt32(zone,start)!=-1 ||
                    zone[start+4]==0 || zone[start+5]==0 || zone[start+5]>zone[start+4] ||
                    zone[start+6]==0 || zone[start+7]>1 || BitConverter.ToInt64(zone,start+32)!=-1L) continue;
                int count=BitConverter.ToUInt16(zone,start+196);
                if(count<1 || count>4 || zone[start+209]!=0) continue;
                int name=start+ModelSize;
                int end=Array.IndexOf(zone,(byte)0,name,Math.Min(97,zone.Length-name));
                if(end<=name || !Machine.IsMatch(Encoding.ASCII.GetString(zone,name,end-name))) continue;
                // Reject material names, script strings, bottles and small accessories.
                float height=BitConverter.ToSingle(zone,start+192)-BitConverter.ToSingle(zone,start+180);
                if(!(height>=30 && height<=512)) continue;
                int surfaces=0;
                float distance=0;
                int last=0;
                for(int i=0;i<count;i++)
                {
                    int offset=start+Lods+i*Stride;
                    float next=BitConverter.ToSingle(zone,offset);
                    int size=BitConverter.ToUInt16(zone,offset+4);
                    if(!(next>distance) || size==0 || BitConverter.ToUInt16(zone,offset+6)!=surfaces ||
                        zone[offset+24]!=i) break;
                    distance=next;
                    surfaces+=size;
                    if(i==count-1) last=offset;
                }
                if(last==0 || surfaces!=zone[start+6] || distance>=FarDistance) continue;
                // Keep every near/far mesh transition; extend only the last mesh's cutoff.
                Buffer.BlockCopy(Far,0,zone,last,Far.Length);
                changes++;
                start=end;
            }
            return changes;
        }

        static uint Adler(byte[] bytes)
        {
            uint a=1,b=0;
            for(int i=0;i<bytes.Length;)
            {
                int end=Math.Min(i+5552,bytes.Length);
                while(i<end){a+=bytes[i++];b+=a;}
                a%=65521;b%=65521;
            }
            return (b<<16)|a;
        }

        static bool ReadBlock(Stream input,byte[] buffer,int offset=0)
        {
            while(offset<buffer.Length)
            {
                int n=input.Read(buffer,offset,buffer.Length-offset);
                if(n==0) return false;
                offset+=n;
            }
            return true;
        }

        // Only the unsigned PC format. Never guess at other versions or wrappers.
        internal static byte[] ReadZone(Stream input)
        {
            if(input.Length<32 || input.Length>ZoneLimit || input.Length%32!=0) return null;
            var header=new byte[14];
            if(!ReadBlock(input,header) || !header.Take(8).SequenceEqual(Header) || BitConverter.ToInt32(header,8)!=387 ||
                header[12]!=0x78 || (header[13]&32)!=0 || (0x7800+header[13])%31!=0) return null;
            byte[] zone;
            using(var inflater=new DeflateStream(input,CompressionMode.Decompress,true))
            {
                var length=new byte[4];
                if(!ReadBlock(inflater,length)) return null;
                int size=BitConverter.ToInt32(length,0);
                if(size<0 || size>ZoneLimit-36) return null;
                zone=new byte[size+36];
                Buffer.BlockCopy(length,0,zone,0,4);
                if(!ReadBlock(inflater,zone,4) || inflater.ReadByte()!=-1) return null;
            }
            // The zlib checksum precedes up to 31 zero bytes of fastfile alignment.
            var tail=new byte[(int)Math.Min(35,input.Length)];
            input.Position=input.Length-tail.Length;
            if(!ReadBlock(input,tail)) return null;
            uint checksum=Adler(zone);
            for(int i=tail.Length-4;i>=0;i--)
            {
                uint actual=(uint)(tail[i]<<24|tail[i+1]<<16|tail[i+2]<<8|tail[i+3]);
                if(actual==checksum) return zone;
                if(tail[i+3]!=0) break;
            }
            return null;
        }

        internal static void WriteZone(Stream output,byte[] zone)
        {
            output.Write(Header,0,Header.Length);
            output.Write(BitConverter.GetBytes(387),0,4);
            output.WriteByte(0x78);output.WriteByte(1);
            using(var deflate=new DeflateStream(output,CompressionLevel.Fastest,true))
                deflate.Write(zone,0,zone.Length);
            uint checksum=Adler(zone);
            for(int shift=24;shift>=0;shift-=8) output.WriteByte((byte)(checksum>>shift));
            while(output.Position%32!=0) output.WriteByte(0);
        }

        static string Digest(string file)
        {
            using(var hash=SHA256.Create())
            using(var stream=File.OpenRead(file))
                return BitConverter.ToString(hash.ComputeHash(stream),0,16).Replace("-","");
        }
        static bool Editable(string path)
        {
            return (File.GetAttributes(path)&(FileAttributes.ReadOnly|FileAttributes.ReparsePoint))==0;
        }
        static int PrepareFile(string file)
        {
            if(!File.Exists(file) || !Editable(file) || new FileInfo(file).Length>ZoneLimit || file.Length+Suffix.Length+69>=260) return 0;
            string original;
            byte[] zone;
            int count;
            using(var input=File.OpenRead(file))
            {
                zone=ReadZone(input);
                if(zone==null) return 0;
                count=Extend(zone);
                if(count==0) return 0;
                original=Digest(file);
            }
            string temp=Path.Combine(Path.GetDirectoryName(file),Path.GetRandomFileName());
            try
            {
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) WriteZone(output,zone);
                string backup=file+Suffix+original+"-"+Digest(temp)+".bak";
                if(File.Exists(backup) || !Editable(file) || Digest(file)!=original)
                    throw new IOException("Map files changed while preparing perk visibility: "+file);
                File.Replace(temp,file,backup);
                return count;
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }
        static string[] Files(Entry map)
        {
            return new[]{"mod.ff",map.Id+".ff",map.Id+"_patch.ff"};
        }
        internal static int Prepare(Entry map)
        {
            if(map.Stock || !EditableDirectory(map.Folder)) return 0;
            if(!Library.SafeMapId.IsMatch(map.Id)) throw new InvalidDataException("Invalid map ID for visibility adjustment.");
            Restore(map);
            try
            {
                int count=0;
                foreach(string name in Files(map))
                    count+=PrepareFile(Path.Combine(map.Folder,name));
                return count;
            }
            catch
            {
                Restore(map);
                throw;
            }
        }
        static bool EditableDirectory(string folder)
        {
            return Directory.Exists(folder) && (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0;
        }
        internal static void Restore(Entry map)
        {
            if(map.Stock || !EditableDirectory(map.Folder)) return;
            var errors=new List<string>();
            foreach(string backup in Directory.GetFiles(map.Folder,"*.ff"+Suffix+"*.bak"))
            {
                var match=Regex.Match(Path.GetFileName(backup),@"\A([a-zA-Z0-9_.-]+\.ff)\.sk-perks-([A-F0-9]{32})-([A-F0-9]{32})\.bak\z");
                if(!match.Success) continue;
                if(!Files(map).Contains(match.Groups[1].Value,StringComparer.OrdinalIgnoreCase)) continue;
                string file=Path.Combine(map.Folder,match.Groups[1].Value);
                try
                {
                    if(!Editable(backup) || !File.Exists(file) || !Editable(file) ||
                        Digest(backup)!=match.Groups[2].Value || Digest(file)!=match.Groups[3].Value)
                        throw new IOException("Map changed. Left the original backup at "+backup);
                    File.Replace(backup,file,null);
                }
                catch(IOException ex){errors.Add(ex.Message);}
                catch(UnauthorizedAccessException ex){errors.Add(ex.Message);}
            }
            if(errors.Count!=0) throw new IOException(String.Join(Environment.NewLine,errors));
        }
    }
}
