using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace SonNuage.UI.Services;

/// <summary>
/// Contenu du QR code affiché par un appareil à connecter (une télé) : où le joindre sur le réseau local, et la clé
/// qui chiffre l'échange. La clé ne passe que par l'écran : il faut voir le QR code pour lui parler.
/// </summary>
/// <param name="DeviceName">Nom de l'appareil à connecter, montré avant de confirmer.</param>
public sealed record PairingLink(IReadOnlyList<IPAddress> Addresses, int Port, byte[] Key, string DeviceName)
{
    public const int KeyLength = 32;
    private const string Prefix = "sonnuage://pair?";

    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeyLength);

    public override string ToString() =>
        $"{Prefix}h={string.Join(',', Addresses)}&p={Port}&k={Convert.ToHexString(Key)}&n={Uri.EscapeDataString(DeviceName)}";

    /// <summary>Lit un QR code. Null si ce n'en est pas un de SonNuage, ou s'il vise autre chose que le réseau local.</summary>
    public static PairingLink? Parse(string? text)
    {
        if (text is null || !text.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        var values = new Dictionary<string, string>();
        foreach (var part in text[Prefix.Length..].Split('&'))
        {
            var equals = part.IndexOf('=');
            if (equals > 0) values[part[..equals]] = Uri.UnescapeDataString(part[(equals + 1)..]);
        }

        var addresses = new List<IPAddress>();
        foreach (var host in values.GetValueOrDefault("h", "").Split(','))
        {
            // Un QR code piégé ne doit pas faire envoyer une connexion au compte sur Internet.
            if (!IPAddress.TryParse(host, out var address) || !IsLocal(address)) return null;
            addresses.Add(address);
        }
        if (!int.TryParse(values.GetValueOrDefault("p"), out var port) || port is < 1 or > 65535) return null;
        if (DeviceIdentity.Clean(values.GetValueOrDefault("n")) is not { } name) return null;
        try
        {
            var key = Convert.FromHexString(values.GetValueOrDefault("k", ""));
            return key.Length == KeyLength ? new PairingLink(addresses, port, key, name) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Adresse IPv4 privée, ou cette machine.</summary>
    public static bool IsLocal(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] is 10 or 127 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }
}

/// <summary>Ce que l'appareil déjà connecté transmet : son serveur, et un code de connexion à usage unique.</summary>
public sealed record PairingOffer(Uri Server, string Code);

/// <summary>Réponse de l'appareil à connecter.</summary>
/// <param name="Error">Message à afficher, null si tout va bien.</param>
public sealed record PairingReply(string? Error);
