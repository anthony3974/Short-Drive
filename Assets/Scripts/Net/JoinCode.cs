using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ShortDrive
{
    /// <summary>
    /// Finding a game by typing, for networks where the phones can't find each other on their own. The code is the end of the
    /// host's address on the local network: with the host at 192.168.1.42, the code is 42, and a phone on the same network
    /// fills in the rest. A full address also works, for networks bigger than that.
    /// </summary>
    public static class JoinCode
    {
        /// <summary>This phone's addresses on the local network, the likeliest first. Empty when it can't tell.</summary>
        public static List<IPAddress> LocalAddresses()
        {
            var found = new List<IPAddress>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Loopback || Ignored(nic.Name)) continue;
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                        Add(found, unicast.Address);
                }
            }
            catch (Exception)
            {
                // Newer Android versions don't let a game list its network interfaces.
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (found.Count == 0) TryJava(found);
#endif
            if (found.Count == 0) TryRouteTrick(found);
            found.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            return found;
        }

        // Connections that go out to the mobile network or to containers, never to the phone next to this one.
        static bool Ignored(string name)
        {
            name = name.ToLowerInvariant();
            foreach (var start in new[] { "rmnet", "ccmni", "docker", "veth", "virbr", "tun", "tap" })
                if (name.StartsWith(start)) return true;
            return false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Java can list a phone's addresses where the .NET way is refused (newer Android versions).
        static void TryJava(List<IPAddress> found)
        {
            try
            {
                using var interfaces = new UnityEngine.AndroidJavaClass("java.net.NetworkInterface");
                using var all = interfaces.CallStatic<UnityEngine.AndroidJavaObject>("getNetworkInterfaces");
                if (all == null) return;
                while (all.Call<bool>("hasMoreElements"))
                {
                    using var nic = all.Call<UnityEngine.AndroidJavaObject>("nextElement");
                    if (nic.Call<bool>("isLoopback") || !nic.Call<bool>("isUp") || Ignored(nic.Call<string>("getName"))) continue;
                    using var addresses = nic.Call<UnityEngine.AndroidJavaObject>("getInetAddresses");
                    while (addresses.Call<bool>("hasMoreElements"))
                    {
                        using var one = addresses.Call<UnityEngine.AndroidJavaObject>("nextElement");
                        string text = one.Call<string>("getHostAddress");
                        if (!text.Contains(":") && IPAddress.TryParse(text, out var address)) Add(found, address);
                    }
                }
            }
            catch (Exception)
            {
                // Then there's nothing to show; typing the whole address still works.
            }
        }
#endif

        // Asks the system which address it would send from toward a local one. A UDP "connect" sends nothing.
        static void TryRouteTrick(List<IPAddress> found)
        {
            foreach (var target in new[] { "192.168.0.1", "192.168.43.1", "10.0.0.1", "172.20.10.1", "172.16.0.1" })
            {
                try
                {
                    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    socket.Connect(IPAddress.Parse(target), 9);
                    if (socket.LocalEndPoint is IPEndPoint at) Add(found, at.Address);
                }
                catch (Exception)
                {
                    // No route that way.
                }
            }
        }

        static void Add(List<IPAddress> found, IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address)) return;
            var b = address.GetAddressBytes();
            if (b[0] == 169 && b[1] == 254) return;     // no address was handed out
            if (!found.Contains(address)) found.Add(address);
        }

        // Home networks and phone hotspots come first; they are all in the private ranges.
        static int Rank(IPAddress address)
        {
            var b = address.GetAddressBytes();
            if (b[0] == 192 && b[1] == 168) return 0;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return 1;
            if (b[0] == 10) return 2;
            return 3;
        }

        /// <summary>The code to read out for this address: its last number.</summary>
        public static string CodeFor(IPAddress address) => address.GetAddressBytes()[3].ToString();

        /// <summary>
        /// The address this text means, as seen from a phone at <paramref name="mine"/> (null when that is unknown):
        /// a whole address as it stands, or the last number joined to the front of this phone's own.
        /// </summary>
        public static bool TryParse(string text, IPAddress mine, out IPAddress address)
        {
            address = null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();

            if (text.Contains("."))
            {
                // IPAddress.TryParse takes "1.2" as 1.0.0.2, which is never what was meant.
                if (text.Split('.').Length != 4 || !IPAddress.TryParse(text, out var whole) ||
                    whole.AddressFamily != AddressFamily.InterNetwork) return false;
                address = whole;
                return true;
            }

            if (mine == null || !int.TryParse(text, out int last) || last < 1 || last > 254) return false;
            var bytes = mine.GetAddressBytes();
            bytes[3] = (byte)last;
            address = new IPAddress(bytes);
            return true;
        }

        /// <summary>The address that reaches every phone on this one's network, assuming 255.255.255.0.</summary>
        public static IPAddress BroadcastFor(IPAddress address)
        {
            var bytes = address.GetAddressBytes();
            bytes[3] = 255;
            return new IPAddress(bytes);
        }
    }
}
