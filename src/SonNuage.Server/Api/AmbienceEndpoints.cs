using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SonNuage.Contracts;
using SonNuage.Server.Auth;

namespace SonNuage.Server.Api;

/// <summary>
/// Vidéos d'ambiance du visualiseur (feu de bois, bord de mer…) : celles que l'administrateur dépose dans
/// <see cref="SonNuageOptions.AmbiencePath"/>. SonNuage n'en fournit aucune.
/// </summary>
public static partial class AmbienceEndpoints
{
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".webm"] = "video/webm",
        [".mkv"] = "video/x-matroska",
    };

    public static void MapAmbienceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ambiences", (IOptions<SonNuageOptions> options) => Files(options.Value).Select(ToDto).ToList())
            .RequireAuthorization()
            .WithTags("Media");
        app.MapMethods("/api/ambiences/{file}", ["GET", "HEAD"], (string file, HttpContext http, IOptions<SonNuageOptions> options) =>
            {
                // Comparé aux fichiers du dossier, jamais assemblé en chemin : rien d'autre n'est lisible.
                if (Files(options.Value).FirstOrDefault(f => f.Name == file) is not { } found) return Results.NotFound();
                http.Response.Headers.CacheControl = "private, max-age=86400";
                return Results.File(found.FullName, Types[found.Extension], lastModified: found.LastWriteTimeUtc, enableRangeProcessing: true);
            })
            .RequireAuthorization(AuthConstants.MediaPolicy)
            .RequireCors(DesktopCors.Policy)
            .WithTags("Media");
    }

    private static IEnumerable<FileInfo> Files(SonNuageOptions options)
    {
        var folder = new DirectoryInfo(string.IsNullOrWhiteSpace(options.AmbiencePath) ? Path.Combine(options.DataPath, "ambiences") : options.AmbiencePath);
        return folder.Exists
            ? folder.EnumerateFiles().Where(f => !f.Name.StartsWith('.') && Types.ContainsKey(f.Extension)).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
            : [];
    }

    private static AmbienceDto ToDto(FileInfo file) =>
        new(file.Name, SortPrefix().Replace(Path.GetFileNameWithoutExtension(file.Name), ""), $"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}");

    /// <summary>« 01 - Feu de bois » : le numéro ne sert qu'à choisir l'ordre.</summary>
    [GeneratedRegex(@"^\d+\s*[-_.]\s*")]
    private static partial Regex SortPrefix();
}
