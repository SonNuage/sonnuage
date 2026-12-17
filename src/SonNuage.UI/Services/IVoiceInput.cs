namespace SonNuage.UI.Services;

/// <summary>Dictée du système, pour chercher sans clavier (télécommande d'une télé). L'hôte capable la fournit.</summary>
public interface IVoiceInput
{
    /// <summary>Cet appareil a une dictée.</summary>
    bool Available { get; }

    /// <summary>Écoute une phrase et la renvoie. Null si rien n'a été dit ou si l'utilisateur a annulé.</summary>
    /// <param name="prompt">Consigne affichée pendant l'écoute.</param>
    /// <param name="language">Langue de l'interface (code BCP 47).</param>
    Task<string?> ListenAsync(string prompt, string language);
}

/// <summary>Par défaut : pas de dictée, le clavier suffit.</summary>
public sealed class NoVoiceInput : IVoiceInput
{
    public bool Available => false;
    public Task<string?> ListenAsync(string prompt, string language) => Task.FromResult<string?>(null);
}
