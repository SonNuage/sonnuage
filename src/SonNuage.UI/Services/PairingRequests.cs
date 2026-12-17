namespace SonNuage.UI.Services;

/// <summary>
/// Télé à connecter en attente de confirmation : QR code scanné dans l'appli, ou lien <c>sonnuage://pair</c> ouvert
/// depuis l'appareil photo (parfois avant que l'interface ne soit prête). Rien n'est transmis sans confirmation.
/// </summary>
public sealed class PairingRequests
{
    public PairingLink? Current { get; private set; }

    public event Action? Changed;

    /// <summary>Propose de connecter l'appareil. Faux si le texte n'est pas un QR code de télé du réseau local.</summary>
    public bool Open(string? text)
    {
        if (PairingLink.Parse(text) is not { } link) return false;
        Current = link;
        Changed?.Invoke();
        return true;
    }

    public void Close()
    {
        Current = null;
        Changed?.Invoke();
    }
}
