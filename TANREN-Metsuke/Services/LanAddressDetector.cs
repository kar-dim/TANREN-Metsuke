using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TANREN_Metsuke.Services;

// keep the adapter name too, it helps the user pick the network their phone is on
public sealed record LanAddress(string Ip, string AdapterName, bool Physical, bool HasGateway = false)
{
    public string Display => $"{AdapterName}: {Ip}";
}

// finds the private IPv4 addresses we can use. No loopback fallback, the phone can't reach that anyway
public static class LanAddressDetector
{
    public static List<LanAddress> GetAddresses() => Rank(NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(FromAdapter));

    // the first one is the default for the QR code. Virtual switches (WSL, Hyper-V, VirtualBox) say they are Ethernet
    // but have no gateway, the network with the phone does. The user can still pick any of them
    public static List<LanAddress> Rank(IEnumerable<LanAddress> addresses) => [.. addresses
        .DistinctBy(a => a.Ip)
        .OrderByDescending(a => a.HasGateway)
        .ThenByDescending(a => a.Physical)
        .ThenBy(a => a.AdapterName, StringComparer.OrdinalIgnoreCase)];

    private static IEnumerable<LanAddress> FromAdapter(NetworkInterface adapter)
    {
        var properties = adapter.GetIPProperties();
        var physical = adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211;
        var hasGateway = properties.GatewayAddresses
            .Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
        return properties.UnicastAddresses
            .Where(a => a.PrefixLength is >= 1 and <= 30 && IsLanAddress(a.Address))
            .Select(a => new LanAddress(a.Address.ToString(), adapter.Name, physical, hasGateway));
    }

    public static bool IsLanAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
            return false;
        // only the 3 private IPv4 ranges that local networks use
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168);
    }
}
