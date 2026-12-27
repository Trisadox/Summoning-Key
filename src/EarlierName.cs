using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace SummoningKey
{
    // The first release used another name for its data folder and camera helper.
    // This moves what it left behind, and is the only code that knows that name.
    internal static class EarlierName
    {
        internal const string Data="DeadAir", Camera="deadair_camera";
        // The released Backrooms map reads this setting. Its compiled script cannot be renamed.
        internal const string Fov="deadair_fov";
        static readonly string[] OurFiles={
            "99731E75829B9B9F6527A80C54ADA027A95BD7830BF73750C2C58EA581E77E45",
            "051F11F909F116824906BEDE2DD5D9068F4F718D7D8534E339C68DCD51A751E1",
            "97F69C08FB53E27154E1A835DD47A59BB8A2E5F3E2B2CFECFFE5132D483C087C",
            "611B40E7951C5C9DE9F1388CF3299995BCB621145DAF643242228FE89AC54629"};

        internal static void MoveSettings(Library library)
        {
            Merge(Path.Combine(library.Local,Data),library.Data);
        }

        // Leaves the player stats WaW saved for the earlier helper alone. The game rejects
        // them as corrupt under another folder name, and stops with an error at startup.
        internal static void RemoveCamera(Library library)
        {
            RemoveHelper(Path.Combine(library.LocalMods,Camera));
            if(library.Game!=null) RemoveHelper(Path.Combine(library.Game,"mods",Camera));
        }

        static void RemoveHelper(string folder)
        {
            if(!Directory.Exists(folder)) return;
            var files=Directory.GetFileSystemEntries(folder);
            if(!files.All(Ours)) return;
            foreach(string file in files) File.Delete(file);
            Directory.Delete(folder);
        }

        static bool Ours(string path)
        {
            string name=Path.GetFileName(path).ToLowerInvariant();
            if(!File.Exists(path)) return false;
            if(name=="console.log") return true;
            if(name!="mod.ff" && name!="camera_weapons.iwd") return false;
            var bytes=File.ReadAllBytes(path);
            using(var sha=SHA256.Create())
                if(OurFiles.Contains(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",""))) return true;
            return name=="camera_weapons.iwd" && FieldOfView.OurWeapons(bytes);
        }

        static void Merge(string from,string to)
        {
            if(!Directory.Exists(from)) return;
            if(!Directory.Exists(to)) {Directory.Move(from,to);return;}
            foreach(string file in Directory.GetFiles(from))
            {
                string target=Path.Combine(to,Path.GetFileName(file));
                if(!File.Exists(target)) File.Move(file,target);
            }
            foreach(string folder in Directory.GetDirectories(from)) Merge(folder,Path.Combine(to,Path.GetFileName(folder)));
            if(!Directory.EnumerateFileSystemEntries(from).Any()) Directory.Delete(from);
        }
    }
}