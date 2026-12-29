using System.Net;

namespace RestaurantManagementSystem.Operations.Core;

public static class LanPolicy
{
    public static string? Network(string ip, int bits)
    {
        if (bits is < 8 or > 30 || !IPAddress.TryParse(ip, out var address) || address.ToString() != ip)
            return null;
        var bytes = address.GetAddressBytes();
        if (bytes.Length != 4 || !(bytes[0] == 10 ||
            bytes[0] == 172 && bytes[1] is >= 16 and <= 31 && bits >= 12 ||
            bytes[0] == 192 && bytes[1] == 168 && bits >= 16)) return null;
        for (var i = 0; i < 4; i++)
            bytes[i] &= (byte)(255 << Math.Clamp(8 * (i + 1) - bits, 0, 8));
        return $"{new IPAddress(bytes)}/{bits}";
    }

    public static bool SafeAdapter(string name, bool isPrivate) =>
        isPrivate && !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(['*','?','[',']',',']) < 0;
}
