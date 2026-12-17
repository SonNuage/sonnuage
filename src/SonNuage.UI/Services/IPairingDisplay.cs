namespace SonNuage.UI.Services;

/// <summary>Appareil qui se connecte en affichant un QR code (télé) : l'hôte le fournit, avec le dessin du QR code.</summary>
public interface IPairingDisplay
{
    /// <summary>Cet appareil propose le QR code sur ses écrans de connexion.</summary>
    bool Available { get; }

    /// <summary>Dessine le texte en QR code.</summary>
    QrImage Draw(string text);
}

/// <param name="Size">Côté de l'image, en modules, marge comprise.</param>
/// <param name="Path">Tracé SVG des modules noirs.</param>
public sealed record QrImage(int Size, string Path);

/// <summary>Par défaut : l'appareil a un clavier, on saisit l'adresse et le mot de passe.</summary>
public sealed class NoPairingDisplay : IPairingDisplay
{
    public bool Available => false;
    public QrImage Draw(string text) => throw new NotSupportedException();
}
