using System.Net;
using System.Net.Sockets;
using MongoDB.Driver;

namespace GoodFood.Reporting.Tests.Support;

/// <summary>
/// Relais TCP entre l'API et le MongoDB de test, que l'on peut couper puis rétablir : simule
/// une base injoignable sans arrêter le MongoDB partagé par les autres tests.
/// </summary>
/// <remarks>
/// Coupé, le relais accepte les connexions et les ferme aussitôt (le pilote MongoDB voit une
/// base injoignable). Rétabli, il transmet les octets dans les deux sens.
/// </remarks>
internal sealed class TcpRelay : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly string _targetHost;
    private readonly int _targetPort;
    private readonly Task _acceptLoop;
    private volatile bool _enabled;
    private int _refusedConnections;

    private TcpRelay(string targetHost, int targetPort, bool enabled)
    {
        _targetHost = targetHost;
        _targetPort = targetPort;
        _enabled = enabled;
        _listener.Start();
        _acceptLoop = AcceptLoopAsync();
    }

    /// <summary>Chaîne de connexion MongoDB passant par le relais (connexion directe, sans découverte).</summary>
    public string ConnectionString =>
        $"mongodb://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/?directConnection=true";

    /// <summary>Connexions fermées pendant que le relais était coupé.</summary>
    public int RefusedConnections => Volatile.Read(ref _refusedConnections);

    /// <summary>Relais vers le serveur de <paramref name="mongoConnectionString"/>, coupé au départ si <paramref name="enabled"/> est faux.</summary>
    public static TcpRelay ToMongo(string mongoConnectionString, bool enabled)
    {
        var server = new MongoUrl(mongoConnectionString).Server;
        return new TcpRelay(server.Host, server.Port, enabled);
    }

    /// <summary>Rétablit la connexion vers la base.</summary>
    public void Enable() => _enabled = true;

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _acceptLoop;
        _stop.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            if (!_enabled)
            {
                Interlocked.Increment(ref _refusedConnections);
                client.Dispose();
                continue;
            }

            _ = RelayAsync(client);
        }
    }

    private async Task RelayAsync(TcpClient client)
    {
        using (client)
        using (var upstream = new TcpClient())
        {
            try
            {
                await upstream.ConnectAsync(_targetHost, _targetPort, _stop.Token);
                var downstreamStream = client.GetStream();
                var upstreamStream = upstream.GetStream();
                await Task.WhenAny(
                    downstreamStream.CopyToAsync(upstreamStream, _stop.Token),
                    upstreamStream.CopyToAsync(downstreamStream, _stop.Token));
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
                // Connexion fermée par l'un des côtés, ou relais arrêté
            }
        }
    }
}
