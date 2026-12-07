using System.Collections.Concurrent;
using System.Net.Sockets;
using RemoteClanker.Host;
using RemoteClanker.Shared;

namespace RemoteClanker.Client;

internal sealed class MainForm : Form
{
    private readonly RecentConnectionStore recents = new();
    private readonly AppSettings settings = AppSettings.Load();
    private readonly HostServer hostServer = new(Protocol.DEFAULT_PORT, HostServer.GeneratePassword());
    private readonly HomeView homeView;
    private readonly Panel sessionView = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Label sessionLabel = new()
    {
        AutoSize = true,
        Font = Theme.Caption,
        ForeColor = Theme.Text,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(12, 0, 0, 0),
    };
    private readonly Button disconnectButton = Theme.CreateButton("Desconectar", primary: false);
    private readonly RemoteView remoteView = new() { Dock = DockStyle.Fill };
    private readonly ConcurrentQueue<Action> uiUpdates = new();
    private RemoteClient? client;
    private bool connecting;
    private int drainScheduled;

    public MainForm()
    {
        Text = "RemoteClanker";
        ClientSize = new Size(1100, 720);
        MinimumSize = new Size(640, 480);
        BackColor = Theme.Background;
        StartPosition = FormStartPosition.CenterScreen;

        homeView = new HomeView(recents, hostServer, settings) { Dock = DockStyle.Fill };
        homeView.ConnectRequested += async (address, password) => await ConnectAsync(address, password);

        sessionView.Controls.Add(remoteView);
        sessionView.Controls.Add(CreateSessionBar());

        Controls.Add(sessionView);
        Controls.Add(homeView);

        remoteView.InputGenerated += (type, payload) => client?.Post(type, payload);
        disconnectButton.Click += (_, _) => Disconnect("Desconectado.");
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Dark title bar to match the theme (Windows 10 20H1+ / 11; ignored on older builds).
        var enabled = 1;
        _ = DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref enabled, sizeof(int));
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        homeView.FocusAddress();
        homeView.StartHostingIfEnabled();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Disconnect(null);
        hostServer.Dispose();
        base.OnFormClosed(e);
    }

    private Control CreateSessionBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = LogicalToDeviceUnits(44),
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Padding = new Padding(0, 0, 8, 0),
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        disconnectButton.Size = new Size(LogicalToDeviceUnits(120), LogicalToDeviceUnits(30));
        disconnectButton.Anchor = AnchorStyles.Right;
        disconnectButton.TabStop = false;

        bar.Controls.Add(sessionLabel, 0, 0);
        bar.Controls.Add(disconnectButton, 1, 0);
        return bar;
    }

    private async Task ConnectAsync(string address, string password)
    {
        if (client != null || connecting)
        {
            return;
        }

        if (!TryParseAddress(address, out var host, out var port))
        {
            homeView.ShowStatus("Dirección inválida. Usa una IP, o IP:puerto.", isError: true);
            return;
        }

        connecting = true;
        homeView.SetBusy(true);
        homeView.ShowStatus($"Conectando a {host}:{port}...");
        try
        {
            var connected = await RemoteClient.ConnectAsync(host, port, password);
            connected.ScreenReset += size => EnqueueUi(() =>
            {
                if (client == connected)
                {
                    remoteView.ResetScreen(size);
                }
            });
            connected.TilesReceived += tiles => EnqueueUi(() =>
            {
                if (client == connected)
                {
                    remoteView.ApplyTiles(tiles);
                }

                foreach (var tile in tiles)
                {
                    tile.Image.Dispose();
                }
            });
            connected.Disconnected += error => EnqueueUi(() => OnDisconnected(connected, error));
            client = connected;
            connected.Start();

            recents.Record(host, port);
            homeView.ReloadRecents();
            homeView.ShowStatus("");
            ShowSession($"{host}:{port}");
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
        {
            homeView.ShowStatus($"Nada escucha en {host}:{port}. ¿Es la IP del host y está corriendo?", isError: true);
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException)
        {
            homeView.ShowStatus($"{host}:{port} cerró la conexión. Puede que ya haya otra persona conectada.", isError: true);
        }
        catch (Exception ex)
        {
            homeView.ShowStatus($"Error: {ex.Message}", isError: true);
        }
        finally
        {
            connecting = false;
            homeView.SetBusy(false);
            if (client == null)
            {
                // Disabling the form while connecting moved focus away; put it back where a retry starts.
                homeView.FocusPassword();
            }
        }
    }

    private void ShowSession(string address)
    {
        sessionLabel.Text = $"●  Conectado a {address}";
        Text = $"{address} — RemoteClanker";
        sessionView.Visible = true;
        homeView.Visible = false;
        remoteView.Focus();
    }

    private void ShowHome()
    {
        Text = "RemoteClanker";
        homeView.RefreshLocalAddress();
        homeView.Visible = true;
        sessionView.Visible = false;
        homeView.FocusAddress();
    }

    // Frame updates are deltas, so none can be dropped: they are queued and applied in order,
    // with a single pending BeginInvoke draining everything that arrived in the meantime.
    private void EnqueueUi(Action update)
    {
        uiUpdates.Enqueue(update);
        if (Interlocked.Exchange(ref drainScheduled, 1) == 0)
        {
            RunOnUi(DrainUiUpdates);
        }
    }

    private void DrainUiUpdates()
    {
        Volatile.Write(ref drainScheduled, 0);
        while (uiUpdates.TryDequeue(out var update))
        {
            update();
        }
    }

    private void OnDisconnected(RemoteClient source, Exception? error)
    {
        if (client == source)
        {
            Disconnect(error switch
            {
                null or EndOfStreamException => ("El otro equipo cerró la sesión.", false),
                _ => ($"Conexión perdida: {error.Message}", true),
            });
        }
    }

    private void Disconnect((string Text, bool IsError) status) => Disconnect(status.Text, status.IsError);

    private void Disconnect(string? status, bool isError = false)
    {
        var current = client;
        client = null;
        current?.Dispose();

        if (IsDisposed)
        {
            return;
        }

        remoteView.ResetScreen(null);
        if (status != null)
        {
            homeView.ShowStatus(status, isError);
        }

        if (sessionView.Visible)
        {
            ShowHome();
        }
    }

    private void RunOnUi(Action action)
    {
        if (IsHandleCreated && !IsDisposed)
        {
            BeginInvoke(action);
        }
    }

    private static bool TryParseAddress(string text, out string host, out int port)
    {
        var separator = text.LastIndexOf(':');
        host = (separator >= 0 ? text[..separator] : text).Trim();
        port = Protocol.DEFAULT_PORT;
        return host.Length > 0 &&
               (separator < 0 || (int.TryParse(text[(separator + 1)..], out port) && port is > 0 and <= 65535));
    }
}
