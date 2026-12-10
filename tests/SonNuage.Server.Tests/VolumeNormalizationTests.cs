using SonNuage.Contracts;

namespace SonNuage.Server.Tests;

public sealed class VolumeNormalizationTests
{
    [Fact]
    public void The_gain_only_ever_lowers_the_volume_and_only_when_enabled()
    {
        Assert.Equal(1, VolumeNormalization.Factor(-6, enabled: false));
        Assert.Equal(1, VolumeNormalization.Factor(null, enabled: true));
        Assert.Equal(0.501, VolumeNormalization.Factor(-6, enabled: true), 3);
        // Un morceau plus calme que la cible n'est pas monté (pas au-delà de 100 %, pas d'écrêtage).
        Assert.Equal(1, VolumeNormalization.Factor(4, enabled: true));
        // Mesure aberrante : la baisse est bornée.
        Assert.Equal(0.1, VolumeNormalization.Factor(-60, enabled: true), 3);
        Assert.Equal(1, VolumeNormalization.Factor(double.NaN, enabled: true));
    }

    [Fact]
    public void The_gain_brings_the_loudness_to_the_target() =>
        Assert.Equal(-6.5, VolumeNormalization.GainFor(VolumeNormalization.TargetLufs + 6.5));
}
