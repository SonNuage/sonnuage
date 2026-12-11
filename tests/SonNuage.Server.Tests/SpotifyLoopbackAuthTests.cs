using System.Diagnostics;
using System.Web;
using SonNuage.Contracts;
using SonNuage.UI.Services;

namespace SonNuage.Server.Tests;

/// <summary>Connexion Spotify des applis (bureau, Android), sans réseau : le « navigateur » est simulé.</summary>
public sealed class SpotifyLoopbackAuthTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_refused_sign_in_comes_back_on_the_loopback_and_gives_nothing()
    {
        Uri? opened = null;
        var auth = new SpotifyLoopbackAuth(async url =>
        {
            opened = url;
            // Le navigateur revient sur la boucle locale avec le refus de l'utilisateur.
            var query = HttpUtility.ParseQueryString(url.Query);
            using var http = new HttpClient();
            _ = http.GetStringAsync($"{query["redirect_uri"]}?error=access_denied&state={query["state"]}", Ct);
            await Task.CompletedTask;
        });

        Assert.True(auth.CanConnect(SonNuage.Contracts.Jam.Spotify));
        Assert.Null(await auth.ConnectAsync(SonNuage.Contracts.Jam.Spotify, Ct));
        var sent = HttpUtility.ParseQueryString(opened!.Query);
        Assert.Equal("accounts.spotify.com", opened.Host);
        Assert.StartsWith("http://127.0.0.1:", sent["redirect_uri"]);
        Assert.Equal("S256", sent["code_challenge_method"]);
    }

    [Fact]
    public async Task Coming_back_to_the_app_without_signing_in_stops_the_wait_quickly()
    {
        var auth = new SpotifyLoopbackAuth(_ => Task.CompletedTask);
        var watch = Stopwatch.StartNew();
        var connect = auth.ConnectAsync(SonNuage.Contracts.Jam.Spotify, Ct);

        auth.LeftApp();
        auth.ReturnedToApp();

        Assert.Null(await connect);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task No_browser_is_an_error_the_page_can_show()
    {
        var auth = new SpotifyLoopbackAuth(_ => throw new InvalidOperationException("no browser"));
        await Assert.ThrowsAsync<HttpRequestException>(() => auth.ConnectAsync(SonNuage.Contracts.Jam.Spotify, Ct));
    }
}
