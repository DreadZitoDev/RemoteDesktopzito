using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace RemoteClanker.Host;

/// <summary>
/// Listens for clients and serves this machine's screen to one authenticated client at a time.
/// Runs entirely on the thread pool: events are raised from background threads.
/// </summary>
public sealed class HostServer(int port, string password, bool forceGdi = false) : IDisposable
{
    public const int MIN_PASSWORD_LENGTH = 4;

    private const string PASSWORD_ALPHABET = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int PASSWORD_LENGTH = 8;

    private readonly Lock gate = new();
    private TcpListener? listener;
    private CancellationTokenSource? serverCts;
    private CancellationTokenSource? sessionCts;
    private string password = password;

    /// <summary>Raised when <see cref="IsRunning"/> or <see cref="ActiveClient"/> changes.</summary>
    public event Action? StateChanged;

    /// <summary>Human-readable notices: failed logins, rejected connections, session ends.</summary>
    public event Action<string>? Notice;

    public int Port => port;

    public bool IsRunning
    {
        get
        {
            lock (gate)
            {
                return listener != null;
            }
        }
    }

    /// <summary>Address of the authenticated client currently controlling this machine, if any.</summary>
    public IPAddress? ActiveClient { get; private set; }

    /// <summary>The password new connections must prove; a session already running keeps the one it started with.</summary>
    public string Password
    {
        get => Volatile.Read(ref password);
        set
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            if (value.Length < MIN_PASSWORD_LENGTH)
            {
                throw new ArgumentException($"La contraseña debe tener al menos {MIN_PASSWORD_LENGTH} caracteres.", nameof(value));
            }

            Volatile.Write(ref password, value);
        }
    }

    public static string GeneratePassword() => RandomNumberGenerator.GetString(PASSWORD_ALPHABET, PASSWORD_LENGTH);

    /// <summary>Starts listening. Throws <see cref="SocketException"/> if the port is taken.</summary>
    public void Start()
    {
        lock (gate)
        {
            if (listener != null)
            {
                return;
            }

            var newListener = new TcpListener(IPAddress.Any, port);
            newListener.Start();
            listener = newListener;
            serverCts = new CancellationTokenSource();
            var token = serverCts.Token;
            _ = Task.Run(() => AcceptLoopAsync(newListener, token));
        }

        StateChanged?.Invoke();
    }

    /// <summary>Stops listening and ends the current session, if any.</summary>
    public void Stop()
    {
        lock (gate)
        {
            if (listener == null)
            {
                return;
            }

            serverCts!.Cancel();
            serverCts.Dispose();
            serverCts = null;
            listener.Stop();
            listener = null;
        }

        StateChanged?.Invoke();
    }

    /// <summary>Ends the current session; the server keeps listening.</summary>
    public void DisconnectClient()
    {
        lock (gate)
        {
            sessionCts?.Cancel();
        }
    }

    public void Dispose() => Stop();

    private async Task AcceptLoopAsync(TcpListener source, CancellationToken ct)
    {
        Task? session = null;
        while (!ct.IsCancellationRequested)
        {
            TcpClient tcp;
            try
            {
                tcp = await source.AcceptTcpClientAsync(ct);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException ||
                                       (ex is SocketException && ct.IsCancellationRequested))
            {
                break;
            }
            catch (SocketException)
            {
                continue;
            }

            // One client at a time, authentication included: this also serializes password guessing.
            if (session is { IsCompleted: false })
            {
                Notice?.Invoke($"Conexión rechazada desde {AddressOf(tcp)}: ya hay una sesión en curso");
                tcp.Dispose();
                continue;
            }

            session = RunSessionAsync(tcp, ct);
        }

        if (session != null)
        {
            await session.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task RunSessionAsync(TcpClient tcp, CancellationToken serverToken)
    {
        var peer = AddressOf(tcp);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
        lock (gate)
        {
            sessionCts = cts;
        }

        try
        {
            var session = new HostSession(tcp, Password, forceGdi, message => Notice?.Invoke(message));
            await session.RunAsync(() =>
            {
                ActiveClient = peer;
                StateChanged?.Invoke();
            }, cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Notice?.Invoke($"Error en la sesión con {peer?.ToString() ?? "el cliente"}: {ex.GetBaseException().Message}");
        }
        finally
        {
            lock (gate)
            {
                sessionCts = null;
            }

            tcp.Dispose();
            if (ActiveClient != null)
            {
                ActiveClient = null;
                StateChanged?.Invoke();
            }
        }
    }

    private static IPAddress? AddressOf(TcpClient tcp)
    {
        try
        {
            return (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address is { } address && address.IsIPv4MappedToIPv6
                ? address.MapToIPv4()
                : (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }
}
