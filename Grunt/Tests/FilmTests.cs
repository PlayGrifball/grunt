using System.Net;
using System.Text;
using Surprenant.Grunt.Attributes;
using Surprenant.Grunt.Core;

namespace Tests;

/// <summary>
/// A match's theater film manifest: the chunk list a film decoder downloads from Halo's film CDN. The gateway serves it so
/// apps can read player positions without signing in to Halo themselves.
/// </summary>
public class FilmTests
{
    private sealed class CountingHandler(string body) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static (HaloInfiniteClient Client, CountingHandler Handler) Create(string body = "{}")
    {
        var handler = new CountingHandler(body);
        return (new HaloInfiniteClient(new HttpClient(handler), "spartan", "", "clearance"), handler);
    }

    [Test]
    public async Task AMatchId_AsksHaloForItsFilm()
    {
        var (client, handler) = Create();

        var result = await client.HIUGCDiscoverySpectateByMatchId("0a2d1d38-7a1e-4d55-8a7f-1f7f0f0a4b33");

        Assert.That(result.Error.Code, Is.EqualTo(200));
        var request = handler.Requests.Single();
        Assert.That(request.Host, Is.EqualTo("discovery-infiniteugc.svc.halowaypoint.com"));
        Assert.That(request.AbsolutePath, Is.EqualTo("/hi/films/matches/0a2d1d38-7a1e-4d55-8a7f-1f7f0f0a4b33/spectate"));
    }

    [TestCase("")]
    [TestCase("nope")]
    [TestCase("0a2d1d38-7a1e-4d55-8a7f-1f7f0f0a4b33/../x")]
    [TestCase("0a2d1d38-7a1e-4d55-8a7f-1f7f0f0a4b33?x=1")]
    [TestCase("{0a2d1d38-7a1e-4d55-8a7f-1f7f0f0a4b33}")]
    public async Task AMatchIdThatIsNotAGuid_Gets400_WithoutAskingHalo(string matchId)
    {
        var (client, handler) = Create();

        var result = await client.HIUGCDiscoverySpectateByMatchId(matchId);

        Assert.That(result.Error.Code, Is.EqualTo(400));
        Assert.That(handler.Requests, Is.Empty);
    }

    [Test]
    public async Task TheManifest_CarriesTheChunksAndFilmVersion()
    {
        const string body = """
            {
              "FilmStatusBond": 1,
              "BlobStoragePathPrefix": "https://blobs-infiniteugc.svc.halowaypoint.com/ugcstorage/film/a/b/",
              "AssetId": "a",
              "CustomData": {
                "FilmLength": 510475,
                "HasGameEnded": true,
                "ManifestRefreshSeconds": 0,
                "MatchId": "0a2d1d38-7a1e-4d55-8a7f-1f7f0f0a4b33",
                "FilmMajorVersion": 41,
                "FilmMinorVersion": 7,
                "Chunks": [
                  { "Index": 0, "ChunkStartTimeOffsetMilliseconds": 0, "DurationMilliseconds": 5180, "ChunkSize": 424876, "FileRelativePath": "/filmChunk0", "ChunkType": 1 },
                  { "Index": 1, "ChunkStartTimeOffsetMilliseconds": 0, "DurationMilliseconds": 19995, "ChunkSize": 123607, "FileRelativePath": "/filmChunk1", "ChunkType": 2 }
                ]
              }
            }
            """;
        var (client, _) = Create(body);

        var film = (await client.HIUGCDiscoverySpectateByMatchId("0a2d1d38-7a1e-4d55-8a7f-1f7f0f0a4b33")).Result;

        Assert.That(film.BlobStoragePathPrefix, Is.EqualTo("https://blobs-infiniteugc.svc.halowaypoint.com/ugcstorage/film/a/b/"));
        Assert.That(film.CustomData.HasGameEnded, Is.True);
        Assert.That(film.CustomData.FilmMajorVersion, Is.EqualTo(41));
        Assert.That(film.CustomData.FilmMinorVersion, Is.EqualTo(7));
        Assert.That(film.CustomData.Chunks.Select(c => (c.Index, c.ChunkType, c.ChunkSize, c.FileRelativePath)),
            Is.EqualTo(new[] { (0, 1, 424876, "/filmChunk0"), (1, 2, 123607, "/filmChunk1") }));
    }

    [Test]
    public void TheFilmManifest_IsOnTheGateway_CachedNoLongerThanHaloAsksALiveFilmToBeRefreshed()
    {
        var method = typeof(HaloInfiniteClient).GetMethod(nameof(HaloInfiniteClient.HIUGCDiscoverySpectateByMatchId))!;
        var exposed = (GatewayExposedAttribute?)method.GetCustomAttributes(typeof(GatewayExposedAttribute), false).SingleOrDefault();

        Assert.That(exposed?.Route, Is.EqualTo("films/matches/{matchId}"));
        // While Halo still writes a film, its manifest says ManifestRefreshSeconds: 30.
        Assert.That(exposed!.Cache, Is.EqualTo(GatewayCachePolicy.ShortTtl));
        Assert.That(exposed.CacheSeconds, Is.EqualTo(30));
    }
}
