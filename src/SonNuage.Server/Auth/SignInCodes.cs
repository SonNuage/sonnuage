using System.Collections.Concurrent;
using System.Security.Cryptography;
using SonNuage.Contracts;
using SonNuage.Server.Data;
using Microsoft.IdentityModel.Tokens;

namespace SonNuage.Server.Auth;

/// <summary>
/// Codes de connexion à usage unique : un appareil déjà connecté en demande un et le transmet à un autre (une télé),
/// qui l'échange contre sa propre session sans mot de passe. Gardés en mémoire : un redémarrage les annule.
/// </summary>
public sealed class SignInCodes(TimeProvider time)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, Entry> _codes = new();

    /// <summary>Nouveau code pour ce compte ; le précédent, s'il n'a pas servi, est annulé.</summary>
    public SignInCodeDto Create(User user)
    {
        var now = time.GetUtcNow();
        foreach (var (key, entry) in _codes)
            if (entry.UserId == user.Id || entry.ExpiresAt <= now) _codes.TryRemove(key, out _);

        var code = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var expires = now + Lifetime;
        _codes[code] = new Entry(user.Id, user.SecurityStamp, expires);
        return new SignInCodeDto(code, expires);
    }

    /// <summary>Consomme le code. Null s'il est inconnu, déjà utilisé ou expiré.</summary>
    public Entry? Redeem(string code) =>
        _codes.TryRemove(code, out var entry) && entry.ExpiresAt > time.GetUtcNow() ? entry : null;

    /// <param name="SecurityStamp">Celui du compte à la création : un mot de passe changé entre-temps annule le code.</param>
    public sealed record Entry(Guid UserId, string SecurityStamp, DateTimeOffset ExpiresAt);
}
