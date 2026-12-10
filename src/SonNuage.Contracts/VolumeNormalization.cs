namespace SonNuage.Contracts;

/// <summary>
/// Normalisation du volume moyen : chaque morceau est ramené à <see cref="TargetLufs"/> par un simple gain, sans toucher
/// au flux. Le serveur mesure le volume moyen (sonie intégrée EBU R128, analyse audio Essentia) et envoie le gain
/// (<see cref="TrackDto.GainDb"/>) ; le lecteur l'applique à son volume.
/// <para>
/// Le gain ne fait que baisser : un volume logiciel ne monte pas au-delà de 100 %, et monter un morceau calme ferait
/// écrêter ses crêtes. La cible est donc assez basse (celle d'Apple Music) pour que presque tout morceau récent soit
/// baissé ; un morceau plus calme qu'elle reste tel quel.
/// </para>
/// </summary>
public static class VolumeNormalization
{
    /// <summary>Volume moyen visé, en LUFS.</summary>
    public const double TargetLufs = -16;

    /// <summary>Baisse maximale : au-delà, une mesure aberrante rendrait le morceau inaudible.</summary>
    public const double MinGainDb = -20;

    /// <summary>Gain (dB) qui ramène un morceau de volume moyen <paramref name="loudnessLufs"/> à la cible.</summary>
    public static double GainFor(double loudnessLufs) => Math.Round(TargetLufs - loudnessLufs, 2);

    /// <summary>
    /// Facteur à appliquer au volume (0 à 1) : 1 sans normalisation ou sans gain connu, sinon la baisse du gain (jamais
    /// une hausse).
    /// </summary>
    public static double Factor(double? gainDb, bool enabled) =>
        enabled && gainDb is { } g && double.IsFinite(g) ? Math.Pow(10, Math.Clamp(g, MinGainDb, 0) / 20) : 1;

}
