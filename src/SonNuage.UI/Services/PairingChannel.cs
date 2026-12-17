using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SonNuage.UI.Services;

/// <summary>
/// Échange chiffré, sur le réseau local, entre l'appareil qui affiche le QR code (<see cref="Open"/>) et celui qui
/// l'a scanné (<see cref="SendAsync"/>). Une trame par sens : longueur, puis AES-GCM avec la clé du QR code.
/// </summary>
[UnsupportedOSPlatform("browser")]
public sealed class PairingChannel : IDisposable
{
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int MaxFrame = 8 * 1024;

    /// <summary>Le sens de la trame est authentifié : une offre ne peut pas être renvoyée comme réponse.</summary>
    private static readonly byte[] OfferLabel = Encoding.ASCII.GetBytes("sonnuage-pair-1 offer");
    private static readonly byte[] ReplyLabel = Encoding.ASCII.GetBytes("sonnuage-pair-1 reply");

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(4);
    /// <summary>Une connexion muette ne bloque pas les suivantes plus longtemps.</summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);
    /// <summary>Le temps laissé à l'autre appareil pour se connecter au serveur avant de répondre.</summary>
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(30);

    private readonly TcpListener _listener;

    public PairingLink Link { get; }

    private PairingChannel(TcpListener listener, PairingLink link)
    {
        _listener = listener;
        Link = link;
    }

    /// <summary>Se met à l'écoute sur le réseau local. Null sans réseau local.</summary>
    public static PairingChannel? Open(string deviceName, IReadOnlyList<IPAddress>? addresses = null)
    {
        addresses ??= LocalAddresses();
        if (addresses.Count == 0) return null;
        var listener = new TcpListener(IPAddress.Any, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return new PairingChannel(listener, new PairingLink(addresses, port, PairingLink.NewKey(), deviceName));
    }

    /// <summary>
    /// Attend les offres jusqu'à ce que l'une aboutisse (<paramref name="accept"/> rend null) et y répond. Une connexion
    /// qui n'a pas la bonne clé est ignorée. <paramref name="ct"/> n'interrompt que l'attente, pas une réponse en cours :
    /// l'écran du QR code disparaît dès que la connexion réussit.
    /// </summary>
    public async Task ServeAsync(Func<PairingOffer, Task<string?>> accept, CancellationToken ct)
    {
        while (true)
        {
            using var client = await _listener.AcceptTcpClientAsync(ct);
            try
            {
                var stream = client.GetStream();
                using var reading = new CancellationTokenSource(ReadTimeout);
                if (await ReadAsync<PairingOffer>(stream, Link.Key, OfferLabel, reading.Token) is not { Server: not null, Code: not null } offer) continue;
                var error = await accept(offer);
                using var writing = new CancellationTokenSource(ReadTimeout);
                await WriteAsync(stream, Link.Key, ReplyLabel, new PairingReply(error), writing.Token);
                if (error is null) return;
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
            {
                // Connexion coupée ou muette : la suivante peut être la bonne.
            }
        }
    }

    /// <summary>
    /// Transmet l'offre à l'appareil dont le QR code a été scanné. Null : il n'est pas joignable (autre réseau,
    /// QR code périmé) ou n'a pas répondu.
    /// </summary>
    public static async Task<PairingReply?> SendAsync(PairingLink link, PairingOffer offer, CancellationToken ct)
    {
        foreach (var address in link.Addresses)
        {
            using var client = new TcpClient(AddressFamily.InterNetwork);
            try
            {
                using var connecting = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connecting.CancelAfter(ConnectTimeout);
                await client.ConnectAsync(address, link.Port, connecting.Token);
            }
            catch (Exception ex) when (Failed(ex, ct))
            {
                continue;
            }

            try
            {
                using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
                waiting.CancelAfter(ReplyTimeout);
                var stream = client.GetStream();
                await WriteAsync(stream, link.Key, OfferLabel, offer, waiting.Token);
                return await ReadAsync<PairingReply>(stream, link.Key, ReplyLabel, waiting.Token);
            }
            catch (Exception ex) when (Failed(ex, ct))
            {
                return null;
            }
        }
        return null;
    }

    public void Dispose() => _listener.Dispose();

    /// <summary>Réseau coupé ou délai dépassé, mais pas une annulation demandée par l'appelant.</summary>
    private static bool Failed(Exception ex, CancellationToken ct) =>
        ex is IOException or SocketException || (ex is OperationCanceledException && !ct.IsCancellationRequested);

    private static async Task WriteAsync<T>(Stream stream, byte[] key, byte[] label, T message, CancellationToken ct) =>
        await stream.WriteAsync(Seal(key, label, JsonSerializer.SerializeToUtf8Bytes(message, JsonDefaults.Options)), ct);

    private static byte[] Seal(byte[] key, byte[] label, byte[] plain)
    {
        var frame = new byte[4 + NonceLength + TagLength + plain.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, frame.Length - 4);
        var nonce = frame.AsSpan(4, NonceLength);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagLength);
        aes.Encrypt(nonce, plain, frame.AsSpan(4 + NonceLength + TagLength), frame.AsSpan(4 + NonceLength, TagLength), label);
        return frame;
    }

    /// <summary>Null si la trame n'est pas valide (mauvaise clé, autre protocole).</summary>
    private static async Task<T?> ReadAsync<T>(Stream stream, byte[] key, byte[] label, CancellationToken ct) where T : class
    {
        var head = new byte[4];
        await stream.ReadExactlyAsync(head, ct);
        var length = BinaryPrimitives.ReadInt32BigEndian(head);
        if (length is <= NonceLength + TagLength or > MaxFrame) return null;
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, ct);
        try
        {
            var plain = new byte[length - NonceLength - TagLength];
            using var aes = new AesGcm(key, TagLength);
            aes.Decrypt(body.AsSpan(0, NonceLength), body.AsSpan(NonceLength + TagLength), body.AsSpan(NonceLength, TagLength), plain, label);
            return JsonSerializer.Deserialize<T>(plain, JsonDefaults.Options);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return null;
        }
    }

    private static List<IPAddress> LocalAddresses()
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => PairingLink.IsLocal(a) && !IPAddress.IsLoopback(a))
                .Distinct()
                .Take(4)];
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
