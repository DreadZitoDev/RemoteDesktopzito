using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RemoteClanker.Client;

internal static class LocalNetwork
{
    /// <summary>
    /// IPv4 addresses of this machine that other computers can reach, best candidate first:
    /// interfaces with a default gateway (the real LAN/Wi-Fi adapter) rank above virtual ones.
    /// </summary>
    public static IReadOnlyList<IPAddress> GetAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up &&
                              nic.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
                .Select(nic => (Properties: nic.GetIPProperties(), nic))
                .OrderByDescending(item => item.Properties.GatewayAddresses.Any(gateway =>
                    gateway.Address.AddressFamily == AddressFamily.InterNetwork && !gateway.Address.Equals(IPAddress.Any)))
                .SelectMany(item => item.Properties.UnicastAddresses)
                .Select(unicast => unicast.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork &&
                                  !IPAddress.IsLoopback(address) &&
                                  !IsLinkLocal(address))
                .Distinct()
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    private static bool IsLinkLocal(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 169 && bytes[1] == 254;
    }
}
