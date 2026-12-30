using System.Net;
using System.Net.Sockets;

namespace K7.Server.Application.Common.Security;

public enum OutboundAddressClass
{
    /// <summary>Reachable by anyone on the internet.</summary>
    Public,

    /// <summary>The network of the server: loopback, LAN, container and VPN ranges.</summary>
    Local,

    /// <summary>Never contacted, whoever asks: cloud metadata, link-local, multicast, reserved.</summary>
    Blocked
}

/// <summary>
/// Sorts the addresses a request built from user input may reach. Applied to the address
/// being connected to, after name resolution, so a host name cannot hide its target.
/// </summary>
public static class OutboundAddress
{
    // Metadata services outside the link-local range: Alibaba Cloud, Azure, AWS over IPv6.
    private static readonly HashSet<IPAddress> MetadataAddresses =
    [
        IPAddress.Parse("100.100.100.200"),
        IPAddress.Parse("168.63.129.16"),
        IPAddress.Parse("fd00:ec2::254")
    ];

    public static bool IsAllowed(IPAddress address, bool allowLocalNetwork) => Classify(address) switch
    {
        OutboundAddressClass.Public => true,
        OutboundAddressClass.Local => allowLocalNetwork,
        _ => false
    };

    public static OutboundAddressClass Classify(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        // Compared by bytes: the scope of an IPv6 address would make two equal addresses differ.
        var bytes = address.GetAddressBytes();
        if (MetadataAddresses.Contains(new IPAddress(bytes)))
            return OutboundAddressClass.Blocked;

        return address.AddressFamily == AddressFamily.InterNetwork
            ? ClassifyIPv4(bytes)
            : ClassifyIPv6(address, bytes);
    }

    private static OutboundAddressClass ClassifyIPv4(byte[] b) => b switch
    {
        [0, ..] or [169, 254, ..] or [>= 224, ..] => OutboundAddressClass.Blocked,
        [10, ..] or [127, ..] or [192, 168, ..] => OutboundAddressClass.Local,
        [172, >= 16 and <= 31, ..] => OutboundAddressClass.Local,
        [100, >= 64 and <= 127, ..] => OutboundAddressClass.Local,
        [198, 18 or 19, ..] => OutboundAddressClass.Local,
        [192, 0, 0 or 2, _] or [198, 51, 100, _] or [203, 0, 113, _] => OutboundAddressClass.Local,
        _ => OutboundAddressClass.Public
    };

    private static OutboundAddressClass ClassifyIPv6(IPAddress address, byte[] b)
    {
        if (IPAddress.IsLoopback(address))
            return OutboundAddressClass.Local;

        if (address.IsIPv6LinkLocal || address.IsIPv6Multicast)
            return OutboundAddressClass.Blocked;

        if (address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal)
            return OutboundAddressClass.Local;

        return b switch
        {
            // NAT64 and 6to4 lead to the IPv4 address they carry.
            [0x00, 0x64, 0xff, 0x9b, 0, 0, 0, 0, 0, 0, 0, 0, ..] => ClassifyEmbedded(b[12..16]),
            [0x20, 0x02, ..] => ClassifyEmbedded(b[2..6]),

            // Local-use NAT64 and Teredo: the IPv4 target cannot be read reliably.
            [0x00, 0x64, 0xff, 0x9b, ..] or [0x20, 0x01, 0, 0, ..] => OutboundAddressClass.Blocked,

            // Unspecified and the deprecated IPv4-compatible form.
            [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, ..] => OutboundAddressClass.Blocked,

            [0x20, 0x01, 0x0d, 0xb8, ..] => OutboundAddressClass.Local,
            _ => OutboundAddressClass.Public
        };
    }

    private static OutboundAddressClass ClassifyEmbedded(byte[] ipv4) => Classify(new IPAddress(ipv4));
}
