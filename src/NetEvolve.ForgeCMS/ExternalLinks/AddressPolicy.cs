namespace NetEvolve.ForgeCMS.ExternalLinks;

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

/// <summary>
/// Decides which resolved addresses may be requested: only public ones. The table is fixed in code; no option,
/// configuration or service widens it.
/// </summary>
internal static class AddressPolicy
{
    // (network, prefix length) of the blocked IPv4 ranges.
    private static readonly (uint Network, int Prefix)[] BlockedV4 =
    [
        (Net(0, 0, 0, 0), 8),
        (Net(10, 0, 0, 0), 8),
        (Net(100, 64, 0, 0), 10),
        (Net(127, 0, 0, 0), 8),
        (Net(169, 254, 0, 0), 16),
        (Net(172, 16, 0, 0), 12),
        (Net(192, 0, 0, 0), 24),
        (Net(192, 0, 2, 0), 24),
        (Net(192, 88, 99, 0), 24),
        (Net(192, 168, 0, 0), 16),
        (Net(198, 18, 0, 0), 15),
        (Net(198, 51, 100, 0), 24),
        (Net(203, 0, 113, 0), 24),
        (Net(224, 0, 0, 0), 4),
        (Net(240, 0, 0, 0), 4),
        (Net(168, 63, 129, 16), 32),
    ];

    /// <summary>Returns <see langword="true"/> when the address is public and may be requested.</summary>
    internal static bool IsPublic(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var value = BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());
            foreach (var (network, prefix) in BlockedV4)
            {
                var mask = prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);
                if ((value & mask) == network)
                {
                    return false;
                }
            }

            return true;
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        Span<byte> b = stackalloc byte[16];
        _ = address.TryWriteBytes(b, out _);
        // Only 2000::/3, minus 2001::/23, 2001:db8::/32, 2002::/16 and 3fff::/20.
        return (b[0] & 0xE0) == 0x20
            && !(b[0] == 0x20 && b[1] == 0x01 && (b[2] & 0xFE) == 0)
            && !(b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8)
            && !(b[0] == 0x20 && b[1] == 0x02)
            && !(b[0] == 0x3f && b[1] == 0xff && (b[2] & 0xF0) == 0);
    }

    private static uint Net(byte a, byte b, byte c, byte d) => ((uint)a << 24) | ((uint)b << 16) | ((uint)c << 8) | d;
}
