using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SummoningKey
{
    internal sealed class LanAdapter
    {
        public readonly string Id, Label;
        public readonly IPAddress Address;
        public readonly bool Virtual;

        internal LanAdapter(string id,string label,IPAddress address,bool isVirtual)
        {
            Id=id; Label=label; Address=address; Virtual=isVirtual;
        }

        public override string ToString(){return Label;}

        internal static bool Usable(IPAddress address)
        {
            if(address==null || address.AddressFamily!=AddressFamily.InterNetwork || IPAddress.IsLoopback(address)) return false;
            byte[] b=address.GetAddressBytes();
            return b[0]!=0 && b[0]<224 && !(b[0]==169 && b[1]==254);
        }

        internal static string Provider(string name)
        {
            foreach(string key in new[]{"ZeroTier","Radmin","Hamachi"})
                if(name.IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0) return key;
            return null;
        }

        internal static List<LanAdapter> Available()
        {
            var result=new List<LanAdapter>();
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if(n.OperationalStatus!=OperationalStatus.Up || n.NetworkInterfaceType==NetworkInterfaceType.Loopback)
                    continue;
                string info=n.Name+" "+n.Description;
                string provider=Provider(info);
                if(provider==null && (info.IndexOf("Tailscale",StringComparison.OrdinalIgnoreCase)>=0 ||
                    (n.NetworkInterfaceType!=NetworkInterfaceType.Ethernet &&
                     n.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211))) continue;
                foreach(var a in n.GetIPProperties().UnicastAddresses)
                {
                    if(!Usable(a.Address) || a.IPv4Mask==null) continue;
                    byte[] mask=a.IPv4Mask.GetAddressBytes();
                    if(mask[0]==0 || (mask[0]==255 && mask[1]==255 && mask[2]==255 && mask[3]>=254)) continue;
                    string label=(provider!=null?provider+"  /  ":"")+n.Name+"  -  "+a.Address;
                    result.Add(new LanAdapter(n.Id,label,a.Address,provider!=null));
                }
            }
            return result;
        }
    }

    internal sealed class LanOptions
    {
        readonly LanAdapter adapter;
        readonly int slot;
        internal LanOptions(LanAdapter adapter,int slot)
        {
            if(adapter==null || !LanAdapter.Usable(adapter.Address))
                throw new ArgumentException("Select a connected LAN adapter.");
            if(slot<2 || slot>4) throw new ArgumentOutOfRangeException("slot");
            this.adapter=adapter;
            this.slot=slot;
        }

        internal void Validate(IEnumerable<LanAdapter> current)
        {
            if(!current.Any(a=>a.Id==adapter.Id && a.Address.Equals(adapter.Address) && a.Virtual==adapter.Virtual))
                throw new InvalidOperationException("The selected network changed. Refresh the adapters and choose it again.");
        }

        internal string Arguments(PlayMode mode)
        {
            if(mode!=PlayMode.HostLan && mode!=PlayMode.JoinLan) throw new ArgumentException("Not a LAN action.");
            int port=mode==PlayMode.HostLan ? 28960 : 28959+slot;
            return " +set net_ip "+adapter.Address+" +set net_port "+port.ToString(CultureInfo.InvariantCulture);
        }
    }
}
