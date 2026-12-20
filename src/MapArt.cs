using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SummoningKey
{
    internal sealed class MapArt
    {
        static readonly Regex Screen=new Regex(@"^(?:(load_?screen|levelshot|preview|menu_map|map_preview|cover)(?:[_-](.+))?|(.+?)[_-](load_?screen|levelshot|preview|cover))$",RegexOptions.IgnoreCase);
        internal string Archive,Name;
        string key;
        int priority;

        internal static MapArt FromArchive(FileInfo file,ZipArchiveEntry entry)
        {
            if(!entry.FullName.StartsWith("images/",StringComparison.OrdinalIgnoreCase) ||
               !entry.FullName.EndsWith(".iwi",StringComparison.OrdinalIgnoreCase)) return null;
            string stem=Path.GetFileNameWithoutExtension(entry.Name).ToLowerInvariant();
            var result=new MapArt{Archive=file.FullName,Name=entry.FullName};
            if(stem=="ugx_mod_loadscreen_template" || stem=="menu_map_custom_zombies_menu" || stem=="menu_background")
            {
                result.priority=4;
                return result;
            }
            var m=Screen.Match(stem);
            if(!m.Success) return null;
            string id=m.Groups[2].Value+m.Groups[3].Value;
            bool mini=id.EndsWith("_mini",StringComparison.Ordinal);
            result.key=mini?id.Substring(0,id.Length-5):id;
            result.priority=mini?3:stem.StartsWith("menu_map_")?2:1;
            return result;
        }

        internal bool Matches(string id)
        {
            return !String.IsNullOrEmpty(key) && String.Equals(key,id,StringComparison.OrdinalIgnoreCase);
        }

        internal static MapArt[] ForMap(List<MapArt> screens,Entry map,bool single)
        {
            var names=new[]{map.Id,map.OriginalTitle,single?map.Mod:""}.Select(UgxCatalog.Normalize).Where(n=>n.Length>=3).ToArray();
            var choices=screens.Where(s=>s.Matches(map.Id) || (single && s.Matches(map.Mod)) ||
                (String.IsNullOrEmpty(s.key)?single:names.Contains(UgxCatalog.Normalize(s.key))));
            return choices.OrderBy(s=>s.Matches(map.Id)?0:1).ThenBy(s=>s.priority)
                .ThenByDescending(s=>String.Equals(Path.GetFileNameWithoutExtension(s.Archive),map.Mod,StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        internal static Image[] Originals(string game,Entry map)
        {
            string language=Path.GetFileName(map.Folder);
            string bank;
            switch(map.Cover)
            {
                case "prototype":bank="iw_04.iwd";break;
                case "asylum":bank="localized_"+language+"_iw04.iwd";break;
                case "sumpf":bank="localized_"+language+"_iw05.iwd";break;
                case "factory":bank="localized_"+language+"_iw06.iwd";break;
                default:return new Image[0];
            }
            string archive=Path.Combine(game,"main",bank);
            if(!File.Exists(archive)) return new Image[0];
            string name="images/loadscreen_zombie"+(map.Cover=="prototype"?"1":"_"+map.Cover);
            using(var zip=ZipFile.OpenRead(archive))
            {
                var cover=Decode(zip.GetEntry(name+".iwi"));
                if(cover==null) return new Image[0];
                try
                {
                    var mini=Decode(zip.GetEntry(name+"_mini.iwi"));
                    return mini==null?new Image[]{cover}:new Image[]{cover,mini};
                }
                catch {cover.Dispose();throw;}
            }
        }

        internal Bitmap Read()
        {
            using(var archive=ZipFile.OpenRead(Archive))
                return Decode(archive.GetEntry(Name));
        }

        // WaW stores its loading screens as IWi v6 textures, with the largest mip last.
        static Bitmap Decode(ZipArchiveEntry entry)
        {
                if(entry==null || entry.Length<28 || entry.Length>6000000) return null;
                using(var reader=new BinaryReader(entry.Open()))
                {
                    if(reader.ReadUInt32()!=0x06695749) return null;
                    int format=reader.ReadByte();
                    reader.ReadByte();
                    int w=reader.ReadUInt16(),h=reader.ReadUInt16();
                    if(format<11 || format>13 || w<128 || h<64 || w>2048 || h>2048 || w%4!=0 || h%4!=0) return null;
                    int size=w*h/(format==11?2:1);
                    if(entry.Length<28+size) return null;
                    reader.ReadBytes((int)entry.Length-size-10);
                    int[] pixels=new int[w*h],palette=new int[4];
                    for(int y=0;y<h;y+=4)
                    for(int x=0;x<w;x+=4)
                    {
                        // DXT3/5 precede each color block with a separate alpha block.
                        if(format!=11) reader.ReadUInt64();
                        int a=reader.ReadUInt16(),b=reader.ReadUInt16();
                        palette[0]=Rgb(a);palette[1]=Rgb(b);
                        bool opaque=a>b || format!=11;
                        palette[2]=Blend(palette[0],palette[1],opaque?2:1);
                        palette[3]=opaque?Blend(palette[1],palette[0],2):0;
                        uint bits=reader.ReadUInt32();
                        for(int i=0;i<16;i++,bits>>=2)
                            pixels[(y+i/4)*w+x+i%4]=palette[bits&3];
                    }
                    using(var image=new Bitmap(w,h,PixelFormat.Format32bppRgb))
                    {
                        var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,image.PixelFormat);
                        try {Marshal.Copy(pixels,0,data.Scan0,pixels.Length);}
                        finally {image.UnlockBits(data);}
                        int width=Math.Min(1280,w);
                        return new Bitmap(image,width,w==h?width*9/16:width*h/w);
                }
            }
        }

        static int Rgb(int color)
        {
            return ((color>>11)*255/31<<16) | (((color>>5)&63)*255/63<<8) | ((color&31)*255/31);
        }
        static int Blend(int a,int b,int weight)
        {
            int rgb=0;
            for(int shift=0;shift<=16;shift+=8)
                rgb|=(((a>>shift&255)*weight+(b>>shift&255))/(weight+1))<<shift;
            return rgb;
        }
    }
}
