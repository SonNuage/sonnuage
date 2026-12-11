using System.Data.Common;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SonNuage.Server.Data;
using SonNuage.Server.Jobs;

namespace SonNuage.Server.Library;

/// <summary>
/// Demande le calcul des empreintes acoustiques manquantes : au démarrage et après chaque changement de la bibliothèque
/// (fin de scan, envoi, import). Sans elles, la page Doublons et l'import ne reconnaissent une copie que par son
/// identifiant MusicBrainz ou ses tags. Une seule suite à la fois (file « acoustid », priorité basse) : elle enchaîne
/// ses lots jusqu'au bout. Réglage SonNuage:AutoFingerprint (activé par défaut).
/// </summary>
public sealed class FingerprintScheduler(
    IServiceScopeFactory scopes,
    ScanCoordinator scans,
    IFingerprinter fingerprinter,
    IOptions<SonNuageOptions> options,
    ILogger<FingerprintScheduler> logger) : BackgroundService
{
    private readonly Channel<bool> _requests = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Request() => _requests.Writer.TryWrite(true);

    /// <summary>Crée la suite s'il reste des empreintes à calculer et qu'aucune ne tourne ni n'attend. Renvoie la suite créée, ou null.</summary>
    public async Task<JobSuite?> RunNowAsync(CancellationToken ct)
    {
        if (!fingerprinter.Available) return null;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SonNuageDbContext>();
        var kind = JobKinds.Fingerprint.Name;
        if (await db.Jobs.AnyAsync(j => j.Kind == kind && (j.Status == JobStatus.Pending || j.Status == JobStatus.Queued || j.Status == JobStatus.Running), ct)
            || !await FingerprintJob.Pending(db).AnyAsync(ct))
            return null;
        return await scope.ServiceProvider.GetRequiredService<JobEngine>().EnqueueAsync(db, FingerprintJob.Plan(), ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.AutoFingerprint || !options.Value.Jobs.Worker) return;
        scans.LibraryChanged += Request;
        try
        {
            Request();
            await foreach (var _ in _requests.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await RunNowAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is DbException or InvalidOperationException)
                {
                    logger.LogWarning(ex, "Empreintes : demande impossible");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            scans.LibraryChanged -= Request;
        }
    }
}
