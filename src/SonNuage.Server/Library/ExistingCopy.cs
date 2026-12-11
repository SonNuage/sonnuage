using Microsoft.EntityFrameworkCore;
using SonNuage.Server.Data;

namespace SonNuage.Server.Library;

/// <summary>Morceau déjà dans la bibliothèque, et ce qui l'a reconnu (« recording », « fingerprint » ou « metadata »).</summary>
public sealed record ExistingCopyMatch(Track Track, string Reason);

/// <summary>
/// Avant d'ajouter un morceau importé : est-il déjà dans la bibliothèque ? Mêmes critères que la page Doublons
/// (<see cref="DuplicateFinder"/>) : même enregistrement MusicBrainz, empreinte très proche pour une durée voisine,
/// ou même artiste, album et titre pour une durée voisine. Deux vidéos YouTube du même morceau, importées par deux
/// abonnements ou deux demandes, ne donnent ainsi qu'un morceau.
/// </summary>
public static class ExistingCopy
{
    public static async Task<ExistingCopyMatch?> FindAsync(SonNuageDbContext db, Guid? recordingId, RawFingerprint? print,
        string artist, string? album, string title, double? durationSeconds, CancellationToken ct)
    {
        if (recordingId is { } rec && await db.Tracks.FirstOrDefaultAsync(t => t.MusicBrainzRecordingId == rec, ct) is { } same)
            return new ExistingCopyMatch(same, "recording");

        if (print is { Values.Length: > 0 })
        {
            var low = print.DurationSeconds - DuplicateFinder.MaxDurationGap;
            var high = print.DurationSeconds + DuplicateFinder.MaxDurationGap;
            var near = await db.Fingerprints.AsNoTracking()
                .Where(f => f.Data != null && f.DurationSeconds >= low && f.DurationSeconds <= high)
                .Select(f => new { f.TrackId, f.Data }).ToListAsync(ct);
            var values = print.Values.Take(Fingerprints.MaxValues).ToArray();
            var best = near.Select(f => (f.TrackId, Score: Fingerprints.Similarity(values, Fingerprints.FromBytes(f.Data!))))
                .Where(m => m.Score >= DuplicateFinder.MinSimilarity).OrderByDescending(m => m.Score).FirstOrDefault();
            if (best.Score > 0 && await db.Tracks.FindAsync([best.TrackId], ct) is { } printed)
                return new ExistingCopyMatch(printed, "fingerprint");
        }

        var duration = durationSeconds ?? print?.DurationSeconds;
        if (string.IsNullOrWhiteSpace(album) || duration is not { } d) return null;
        var albumKey = NameNormalizer.Key(album);
        var identity = DuplicateFinder.IdentityOf(artist, album, title);
        var candidates = await db.Tracks
            .Where(t => t.Album.NormalizedTitle == albumKey
                && t.DurationSeconds >= d - DuplicateFinder.MaxDurationGap && t.DurationSeconds <= d + DuplicateFinder.MaxDurationGap)
            .ToListAsync(ct);
        var named = candidates.Where(t => DuplicateFinder.IdentityOf(t.ArtistName, t.AlbumTitle, t.Title) == identity)
            .OrderBy(t => Math.Abs(t.DurationSeconds - d)).FirstOrDefault();
        return named is null ? null : new ExistingCopyMatch(named, "metadata");
    }
}
