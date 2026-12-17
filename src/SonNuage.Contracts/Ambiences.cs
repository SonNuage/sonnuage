namespace SonNuage.Contracts;

/// <summary>Vidéo d'ambiance du visualiseur.</summary>
/// <param name="File">Nom du fichier, qui l'identifie.</param>
/// <param name="Name">Nom affiché : celui du fichier, sans extension ni numéro de tri.</param>
/// <param name="Version">Change avec le fichier : les clients gardent la vidéo en cache sous cette clé.</param>
public sealed record AmbienceDto(string File, string Name, string Version);
