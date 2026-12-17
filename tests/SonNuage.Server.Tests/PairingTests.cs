using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using SonNuage.Contracts;
using SonNuage.Server.Auth;
using SonNuage.Server.Data;
using SonNuage.UI.Services;

namespace SonNuage.Server.Tests;

/// <summary>Connexion d'une télé par QR code : code à usage unique du serveur, et échange chiffré entre les deux appareils.</summary>
public sealed class PairingTests(SonNuageFactory factory) : IClassFixture<SonNuageFactory>
{
    private static readonly Uri Server = new("http://localhost/");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scanning_the_code_signs_the_tv_in_to_the_account_of_the_phone()
    {
        var phone = await factory.AdminClientAsync();
        var code = await CodeAsync(phone);
        var accounts = new AccountStore(new MemoryStore(), multiAccount: true);
        var tv = new AuthSession(new MemoryStore(), new FixedEndpoint(null), accounts, new HandlerFactory(factory.Server.CreateHandler()));
        using var channel = PairingChannel.Open("Salon", [IPAddress.Loopback])!;
        var serving = channel.ServeAsync(o => tv.LoginWithCodeAsync(o.Server, o.Code, "Salon"), Ct);

        var reply = await PairingChannel.SendAsync(PairingLink.Parse(channel.Link.ToString())!, new PairingOffer(Server, code), Ct);

        Assert.Equal(new PairingReply(null), reply);
        await serving;
        Assert.Equal("admin", tv.User?.Username);
        Assert.Equal(Server, accounts.Active?.Server);
    }

    [Fact]
    public async Task A_code_works_once_and_gives_a_session_named_after_the_device()
    {
        var code = await CodeAsync(await factory.AdminClientAsync());
        var tv = factory.CreateClient();

        var first = await tv.PostAsJsonAsync("/api/auth/codes/login", new SignInCodeRequest(code, "Salon"), Ct);
        var second = await tv.PostAsJsonAsync("/api/auth/codes/login", new SignInCodeRequest(code, "Salon"), Ct);

        var tokens = await first.Content.ReadFromJsonAsync<TokenResponse>(Ct);
        Assert.Equal(("admin", "Salon"), (tokens!.User.Username, tokens.User.LastSeenDevice));
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
    }

    [Fact]
    public async Task Only_a_signed_in_device_gets_a_code_and_a_new_one_replaces_the_last()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/auth/codes", null, Ct)).StatusCode);

        var phone = await factory.AdminClientAsync();
        var old = await CodeAsync(phone);
        await CodeAsync(phone);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/auth/codes/login", new SignInCodeRequest(old, null), Ct)).StatusCode);
    }

    [Fact]
    public void A_code_expires()
    {
        var clock = new Clock();
        var codes = new SignInCodes(clock);
        var user = new User { Id = Guid.NewGuid(), Username = "phil", NormalizedUsername = "PHIL", Role = Roles.User, SecurityStamp = "s" };

        var late = codes.Create(user).Code;
        clock.Now += SignInCodes.Lifetime;
        Assert.Null(codes.Redeem(late));

        Assert.Equal(user.Id, codes.Redeem(codes.Create(user).Code)?.UserId);
    }

    [Fact]
    public async Task Without_the_key_of_the_qr_code_the_tv_ignores_the_offer_and_keeps_waiting()
    {
        using var channel = PairingChannel.Open("Salon", [IPAddress.Loopback])!;
        var received = new List<string>();
        var serving = channel.ServeAsync(o =>
        {
            received.Add(o.Code);
            return Task.FromResult<string?>(null);
        }, Ct);

        Assert.Null(await PairingChannel.SendAsync(channel.Link with { Key = PairingLink.NewKey() }, new PairingOffer(Server, "intrus"), Ct));
        using (var noise = new TcpClient())
        {
            await noise.ConnectAsync(IPAddress.Loopback, channel.Link.Port, Ct);
            await noise.GetStream().WriteAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray(), Ct);
        }
        Assert.NotNull(await PairingChannel.SendAsync(channel.Link, new PairingOffer(Server, "bon"), Ct));

        await serving;
        Assert.Equal(["bon"], received);
    }

    [Fact]
    public async Task A_refused_code_is_reported_to_the_phone_and_the_qr_code_stays_valid()
    {
        using var channel = PairingChannel.Open("Salon", [IPAddress.Loopback])!;
        var serving = channel.ServeAsync(o => Task.FromResult(o.Code == "bon" ? null : "expiré"), Ct);

        Assert.Equal("expiré", (await PairingChannel.SendAsync(channel.Link, new PairingOffer(Server, "vieux"), Ct))?.Error);
        Assert.Equal(new PairingReply(null), await PairingChannel.SendAsync(channel.Link, new PairingOffer(Server, "bon"), Ct));
        await serving;
    }

    [Fact]
    public async Task A_tv_that_is_gone_does_not_answer()
    {
        var channel = PairingChannel.Open("Salon", [IPAddress.Loopback])!;
        channel.Dispose();
        Assert.Null(await PairingChannel.SendAsync(channel.Link, new PairingOffer(Server, "x"), Ct));
    }

    [Fact]
    public void The_qr_code_survives_the_round_trip()
    {
        var link = new PairingLink([IPAddress.Parse("192.168.1.14"), IPAddress.Parse("10.0.0.2")], 41234, PairingLink.NewKey(), "Télé & salon = 1");
        var read = PairingLink.Parse(link.ToString())!;
        Assert.Equal(link.Addresses, read.Addresses);
        Assert.Equal((link.Port, link.DeviceName), (read.Port, read.DeviceName));
        Assert.Equal(link.Key, read.Key);
    }

    [Theory]
    [InlineData("https://spotify.link/abc")]
    [InlineData("sonnuage://pair?h=8.8.8.8&p=1&k=KEY&n=x")]
    [InlineData("sonnuage://pair?h=192.168.1.2,8.8.8.8&p=1&k=KEY&n=x")]
    [InlineData("sonnuage://pair?h=172.32.0.1&p=1&k=KEY&n=x")]
    [InlineData("sonnuage://pair?h=192.168.1.2&p=0&k=KEY&n=x")]
    [InlineData("sonnuage://pair?h=192.168.1.2&p=1&k=abcd&n=x")]
    [InlineData("sonnuage://pair?h=192.168.1.2&p=1&k=KEY")]
    [InlineData(null)]
    public void Other_qr_codes_and_addresses_outside_the_local_network_are_refused(string? text) =>
        Assert.Null(PairingLink.Parse(text?.Replace("KEY", new string('0', 64))));

    [Fact]
    public void A_link_opened_from_the_camera_waits_for_confirmation()
    {
        var requests = new PairingRequests();
        Assert.False(requests.Open("https://example.org"));
        Assert.Null(requests.Current);

        Assert.True(requests.Open(new PairingLink([IPAddress.Parse("192.168.1.14")], 41234, PairingLink.NewKey(), "Salon").ToString()));
        Assert.Equal("Salon", requests.Current?.DeviceName);
        requests.Close();
        Assert.Null(requests.Current);
    }

    private static async Task<string> CodeAsync(HttpClient signedIn)
    {
        var response = await signedIn.PostAsync("/api/auth/codes", null, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SignInCodeDto>(Ct))!.Code;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
