using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SonNuage.Contracts;

namespace SonNuage.Server.Tests;

/// <summary>Vidéos d'ambiance du visualiseur, déposées dans le dossier « ambiences ».</summary>
public sealed class AmbienceTests(SonNuageFactory factory) : IClassFixture<SonNuageFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Videos_of_the_folder_are_listed_in_order_and_read_by_parts()
    {
        var client = await factory.AdminClientAsync();
        Assert.Empty((await client.GetFromJsonAsync<List<AmbienceDto>>("/api/ambiences", Ct))!);

        var folder = Directory.CreateDirectory(Path.Combine(factory.DataPath, "ambiences")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(folder, "02 - Bord de mer.webm"), [1, 2, 3], Ct);
        await File.WriteAllBytesAsync(Path.Combine(folder, "01 - Feu de bois.mp4"), [10, 11, 12, 13, 14], Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "notes.txt"), "pas une vidéo", Ct);

        var ambiences = (await client.GetFromJsonAsync<List<AmbienceDto>>("/api/ambiences", Ct))!;
        Assert.Equal(["Feu de bois", "Bord de mer"], ambiences.Select(a => a.Name));

        var request = new HttpRequestMessage(HttpMethod.Get, await UrlAsync(ambiences[0].File));
        request.Headers.Range = new RangeHeaderValue(1, 2);
        var part = await factory.CreateClient().SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal("video/mp4", part.Content.Headers.ContentType?.MediaType);
        Assert.Equal([11, 12], await part.Content.ReadAsByteArrayAsync(Ct));
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("..%2Fsigning.key")]
    [InlineData("..%5Csigning.key")]
    public async Task Nothing_else_can_be_read(string file) =>
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync(await UrlAsync(file, escaped: true), Ct)).StatusCode);

    [Fact]
    public async Task A_sign_in_is_needed()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/ambiences", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/ambiences/x.mp4", Ct)).StatusCode);
    }

    private async Task<string> UrlAsync(string file, bool escaped = false)
    {
        var tokens = await SonNuageFactory.LoginAsync(factory.CreateClient(), "admin", SonNuageFactory.AdminPassword);
        return $"/api/ambiences/{(escaped ? file : Uri.EscapeDataString(file))}?t={tokens.MediaToken}";
    }
}
