namespace SonNuage.Server.Library;

/// <summary>
/// Morceau vu par la recherche de doublons : identifiant d'enregistrement MusicBrainz, durée, empreinte, et
/// <paramref name="Identity"/> (artiste, album et titre normalisés, voir <see cref="DuplicateFinder.IdentityOf"/>).
/// </summary>
public sealed record DuplicateCandidate(Guid Id, Guid? RecordingId, double DurationSeconds, uint[]? Fingerprint, string? Identity = null);

/// <summary>
/// Copies d'un même enregistrement. Reason : « recording » si toutes ont le même identifiant MusicBrainz (alors
/// <see cref="RecordingId"/>), « fingerprint » si des empreintes en relient, sinon « metadata » (même artiste, album et
/// titre, durées voisines).
/// </summary>
public sealed record DuplicateGroup(string Reason, Guid? RecordingId, IReadOnlyList<Guid> Ids);

/// <summary>
/// Regroupe les morceaux du même enregistrement : même identifiant d'enregistrement MusicBrainz, empreintes très
/// proches pour des durées voisines, ou même artiste, album et titre pour des durées voisines (deux vidéos YouTube du
/// même morceau, un album en WAV et en MP3). Les liens se cumulent (A comme B, B comme C : un seul groupe).
/// </summary>
public static class DuplicateFinder
{
    /// <summary>Bits identiques au minimum entre deux empreintes du même enregistrement (autre format, autre débit).</summary>
    public const double MinSimilarity = 0.85;
    /// <summary>Écart de durée toléré entre deux copies reconnues par l'empreinte (silences, coupe différente).</summary>
    public const double MaxDurationGap = 4;

    /// <summary>Artiste, album et titre normalisés : le titre garde ses parenthèses (« (Live) », « (Remix) » restent à part).</summary>
    public static string IdentityOf(string artist, string album, string title) =>
        $"{NameNormalizer.Key(artist)}|{NameNormalizer.Key(album)}|{NameNormalizer.ExactKey(title)}";

    public static IReadOnlyList<DuplicateGroup> Find(IReadOnlyList<DuplicateCandidate> tracks)
    {
        var parent = Enumerable.Range(0, tracks.Count).ToArray();
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        void Join(int a, int b) => parent[Root(a)] = Root(b);

        foreach (var same in Enumerable.Range(0, tracks.Count).Where(i => tracks[i].RecordingId is not null).GroupBy(i => tracks[i].RecordingId))
            foreach (var i in same.Skip(1)) Join(i, same.First());

        // Même artiste, album et titre, durées voisines.
        foreach (var same in Enumerable.Range(0, tracks.Count).Where(i => tracks[i].Identity is not null).GroupBy(i => tracks[i].Identity))
        {
            var byLength = same.OrderBy(i => tracks[i].DurationSeconds).ToList();
            for (var x = 1; x < byLength.Count; x++)
                if (tracks[byLength[x]].DurationSeconds - tracks[byLength[x - 1]].DurationSeconds <= MaxDurationGap) Join(byLength[x], byLength[x - 1]);
        }

        // Empreintes : seulement entre durées voisines (fenêtre glissante sur les morceaux triés par durée).
        var printJoins = new List<int>();
        var printed = Enumerable.Range(0, tracks.Count).Where(i => tracks[i].Fingerprint is { Length: > 0 })
            .OrderBy(i => tracks[i].DurationSeconds).ToList();
        for (var x = 0; x < printed.Count; x++)
        {
            var a = tracks[printed[x]];
            for (var y = x + 1; y < printed.Count && tracks[printed[y]].DurationSeconds - a.DurationSeconds <= MaxDurationGap; y++)
            {
                if (Root(printed[x]) == Root(printed[y])) continue;
                if (Fingerprints.Similarity(a.Fingerprint!, tracks[printed[y]].Fingerprint!) < MinSimilarity) continue;
                Join(printed[x], printed[y]);
                printJoins.Add(printed[x]);
            }
        }

        var linkedByPrint = printJoins.Select(Root).ToHashSet();
        return Enumerable.Range(0, tracks.Count).GroupBy(Root).Where(g => g.Count() > 1).Select(g =>
        {
            var recordings = g.Select(i => tracks[i].RecordingId).Distinct().ToList();
            var recording = recordings is [{ } only] ? only : (Guid?)null;
            var reason = recording is not null ? "recording" : linkedByPrint.Contains(g.Key) ? "fingerprint" : "metadata";
            return new DuplicateGroup(reason, recording, g.Select(i => tracks[i].Id).ToList());
        }).ToList();
    }
}
