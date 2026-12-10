using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Surprenant.Grunt.Gateway.Host;
using Surprenant.Grunt.Gateway.Host.Telemetry;
using System.Net;
using System.Net.Sockets;
using File = System.IO.File;

namespace Tests;

/// <summary>
/// The build writes the OpenAPI document by running the app under GetDocument.Insider and starting it
/// (.github/scripts/generate-gateway-openapi.ps1): describing the API must not run, write or send anything.
/// </summary>
public class DocumentBuildTests
{
    private sealed record Run(string Document, string[] HostedServices, bool WroteKeys, int TelemetryConnections);

    // The host as the given program would run it, started, asked for its document, and stopped
    private static async Task<Run> RunHostAsync(string? entryAssembly)
    {
        var directory = Path.Combine(Path.GetTempPath(), "grunt-document-build-tests", Guid.NewGuid().ToString("N"));
        // Stands in for the OTLP collector: counts connections and drops them
        using var collector = new TcpListener(IPAddress.Loopback, 0);
        collector.Start();
        var connections = 0;
        var accepting = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    using var connection = await collector.AcceptTcpClientAsync();
                    Interlocked.Increment(ref connections);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
            }
        });
        try
        {
            Log.Logger = LoggingExtensions.CreateBootstrapLogger();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gateway:Auth:UseInstanceLock"] = "false",
                ["Gateway:Auth:InitialDelay"] = "01:00:00",
                ["Gateway:Auth:TokenPath"] = Path.Combine(directory, "tokens.json"),
                ["OTEL_EXPORTER_OTLP_ENDPOINT"] = $"http://127.0.0.1:{((IPEndPoint)collector.LocalEndpoint).Port}",
                ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf",
            });
            builder.WebHost.UseTestServer();
            GatewayHost.ConfigureServices(builder, entryAssembly);

            string document;
            string[] hostedServices;
            await using (var app = builder.Build())
            {
                GatewayHost.Configure(app);
                await app.StartAsync();
                hostedServices = app.Services.GetServices<IHostedService>().Select(s => s.GetType().Name).ToArray();
                document = await app.GetTestClient().GetStringAsync("swagger/v1/swagger.json");
                await app.StopAsync();
            }

            // Disposing the host flushes whatever it exports
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            var keys = Path.Combine(directory, "data-protection-keys");
            return new Run(document, hostedServices, Directory.Exists(keys), Volatile.Read(ref connections));
        }
        finally
        {
            collector.Stop();
            await accepting;
            Log.CloseAndFlush();
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task ADocumentBuildDescribesTheApiAndDoesNothingElse()
    {
        var run = await RunHostAsync("GetDocument.Insider");

        Assert.Multiple(() =>
        {
            Assert.That(run.Document, Does.Contain("StatsGetMatchStats"));
            Assert.That(run.HostedServices, Is.EqualTo(new[] { "GenericWebHostService" }), "no token refresh or other background work");
            Assert.That(run.WroteKeys, Is.False, "no Data Protection key ring");
            Assert.That(run.TelemetryConnections, Is.Zero, "no OpenTelemetry export");
        });
    }

    [Test]
    public async Task TheGatewayItselfRefreshesTheTokenKeepsItsKeysAndExportsTelemetry()
    {
        var run = await RunHostAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(run.HostedServices, Does.Contain("HaloTokenRefresher"));
            Assert.That(run.WroteKeys, Is.True);
            Assert.That(run.TelemetryConnections, Is.GreaterThan(0));
        });
    }
}
