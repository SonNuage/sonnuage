namespace SonNuage.UI.Services;

/// <summary>
/// Ce que le visualiseur plein écran demande à l'appareil : le son en cours et une vidéo derrière l'interface. Les
/// dessins eux-mêmes sont dans visualizer.js.
/// </summary>
public interface IVisualizerHost
{
    bool Available { get; }

    /// <summary>
    /// Envoie le son joué à <c>sonnuageVisualizer.sound(base64)</c>, une trentaine de fois par seconde : 64 niveaux du
    /// grave à l'aigu, puis 128 points de l'onde (0 à 255, repos à 128). Sans lui, le dessin bouge tout seul.
    /// </summary>
    Task StartSoundAsync();

    /// <summary>Joue une vidéo muette en boucle derrière l'interface, gardée en cache sous <paramref name="key"/>.</summary>
    Task PlayVideoAsync(string url, string key);

    Task StopVideoAsync();

    /// <summary>Arrête tout (le visualiseur se ferme).</summary>
    Task StopAsync();
}

/// <summary>Par défaut : pas de visualiseur.</summary>
public sealed class NoVisualizerHost : IVisualizerHost
{
    public bool Available => false;
    public Task StartSoundAsync() => Task.CompletedTask;
    public Task PlayVideoAsync(string url, string key) => Task.CompletedTask;
    public Task StopVideoAsync() => Task.CompletedTask;
    public Task StopAsync() => Task.CompletedTask;
}
