using System.Drawing.Drawing2D;
using System.Net;
using System.Net.Sockets;
using RemoteClanker.Host;

namespace RemoteClanker.Client;

/// <summary>
/// "This machine" card: shows the IP and password others need, and turns accepting connections on or off.
/// </summary>
internal sealed class HostCard : RoundedPanel
{
    private const int CARD_HEIGHT = 210;
    private const int TOP_HEIGHT = 140;
    private const int SIDE = 26;
    private const int PASSWORD_WIDTH = 250;

    private readonly HostServer server;
    private readonly AppSettings settings;
    private readonly InputShell passwordInput = new("Contraseña");
    private readonly Button copyPasswordButton = Theme.CreateButton("Copiar", primary: false);
    private readonly Button newPasswordButton = Theme.CreateButton("Nueva", primary: false);
    private readonly Button toggleButton = Theme.CreateButton("Activar acceso", primary: true);
    private readonly Button kickButton = Theme.CreateButton("Expulsar", primary: false);
    private readonly ToolTip toolTip = new();
    private IReadOnlyList<IPAddress> addresses = [];
    private string machineName = "";
    private string? notice;
    private bool noticeIsError;
    private bool ipCopied;

    public HostCard(HostServer server, AppSettings settings)
    {
        this.server = server;
        this.settings = settings;
        FillColor = Theme.Surface;
        BorderColor = Theme.Border;
        Radius = 12;
        Height = LogicalToDeviceUnits(CARD_HEIGHT);

        passwordInput.TextBox.Font = Theme.Code;
        passwordInput.TextBox.Text = server.Password;
        passwordInput.TextBox.TextChanged += (_, _) => ApplyPassword();
        copyPasswordButton.Click += (_, _) =>
        {
            Clipboard.SetText(passwordInput.TextBox.Text);
            Theme.FlashText(copyPasswordButton, "¡Copiada!");
        };
        newPasswordButton.Click += (_, _) => passwordInput.TextBox.Text = HostServer.GeneratePassword();
        toggleButton.Click += (_, _) => ToggleHosting();
        kickButton.Click += (_, _) => server.DisconnectClient();

        toolTip.SetToolTip(passwordInput.TextBox, "Quien se conecte a este equipo necesita esta contraseña. Puedes escribir la tuya.");
        toolTip.SetToolTip(newPasswordButton, "Generar una contraseña aleatoria nueva");
        toolTip.SetToolTip(kickButton, "Cortar la sesión del equipo que te está controlando");

        Controls.AddRange([passwordInput, copyPasswordButton, newPasswordButton, toggleButton, kickButton]);

        server.StateChanged += OnServerStateChanged;
        server.Notice += OnServerNotice;
        UpdateState();
    }

    public void SetAddresses(IReadOnlyList<IPAddress> value, string hostName)
    {
        addresses = value;
        machineName = hostName;
        Invalidate();
    }

    /// <summary>Resumes hosting at launch if it was on when the app was last closed.</summary>
    public void StartIfEnabled()
    {
        if (settings.HostingEnabled)
        {
            TryStart();
        }
    }

    private int S(int logical) => LogicalToDeviceUnits(logical);

    private Rectangle IpArea => new(0, 0, passwordInput.Left - S(12), S(TOP_HEIGHT));

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var right = ClientSize.Width - S(24);
        var passwordLeft = right - S(PASSWORD_WIDTH);
        passwordInput.Bounds = new Rectangle(passwordLeft, S(40), S(PASSWORD_WIDTH), S(42));
        var halfButton = (S(PASSWORD_WIDTH) - S(10)) / 2;
        copyPasswordButton.Bounds = new Rectangle(passwordLeft, S(92), halfButton, S(30));
        newPasswordButton.Bounds = new Rectangle(right - halfButton, S(92), halfButton, S(30));

        var bottomMiddle = S(TOP_HEIGHT) + (S(CARD_HEIGHT) - S(TOP_HEIGHT)) / 2;
        toggleButton.Bounds = new Rectangle(right - S(170), bottomMiddle - S(18), S(170), S(36));
        kickButton.Bounds = new Rectangle(toggleButton.Left - S(10) - S(110), bottomMiddle - S(18), S(110), S(36));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        const TextFormatFlags FLAGS = TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        var left = S(SIDE);
        var ipWidth = Math.Max(0, IpArea.Width - left);

        // Top left: this machine's IP.
        TextRenderer.DrawText(g, ipCopied ? "¡IP COPIADA!" : "TU DIRECCIÓN IP", Theme.Caption,
            new Rectangle(left, S(18), ipWidth, S(18)), ipCopied ? Theme.Success : Theme.Accent, FLAGS);

        var ip = addresses.Count > 0 ? addresses[0].ToString() : "Sin red";
        var heroFont = TextRenderer.MeasureText(g, ip, Theme.Hero).Width <= ipWidth ? Theme.Hero : Theme.HeroSmall;
        TextRenderer.DrawText(g, ip, heroFont, new Rectangle(left, S(36), ipWidth, S(64)),
            addresses.Count > 0 ? Theme.Text : Theme.TextMuted, FLAGS | TextFormatFlags.VerticalCenter);

        var details = $"Equipo: {machineName}   ·   Puerto {server.Port}";
        if (addresses.Count > 1)
        {
            details += "   ·   Otras: " + string.Join(", ", addresses.Skip(1));
        }

        TextRenderer.DrawText(g, details, Theme.Small, new Rectangle(left, S(106), ipWidth, S(20)), Theme.TextMuted, FLAGS);

        // Top right: the password.
        TextRenderer.DrawText(g, "CONTRASEÑA", Theme.Caption,
            new Rectangle(passwordInput.Left, S(18), passwordInput.Width, S(18)), Theme.Accent, FLAGS);

        using (var divider = new Pen(Theme.Border))
        {
            g.DrawLine(divider, 1, S(TOP_HEIGHT), Width - 2, S(TOP_HEIGHT));
        }

        // Bottom: hosting status.
        var (status, hint, dot) = DescribeState();
        var bottomMiddle = S(TOP_HEIGHT) + (S(CARD_HEIGHT) - S(TOP_HEIGHT)) / 2;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var dotBrush = new SolidBrush(dot))
        {
            g.FillEllipse(dotBrush, left, bottomMiddle - S(5), S(10), S(10));
        }

        var textLeft = left + S(22);
        var textRight = (kickButton.Visible ? kickButton.Left : toggleButton.Left) - S(12);
        var textWidth = Math.Max(0, textRight - textLeft);
        TextRenderer.DrawText(g, status, Theme.BodyStrong, new Rectangle(textLeft, bottomMiddle - S(22), textWidth, S(22)), Theme.Text, FLAGS);
        TextRenderer.DrawText(g, notice ?? hint, Theme.Small, new Rectangle(textLeft, bottomMiddle + S(2), textWidth, S(20)),
            notice != null && noticeIsError ? Theme.Error : Theme.TextMuted, FLAGS);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = IpArea.Contains(e.Location) && addresses.Count > 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left || !IpArea.Contains(e.Location) || addresses.Count == 0)
        {
            return;
        }

        Clipboard.SetText(addresses[0].ToString());
        ipCopied = true;
        Invalidate();
        var timer = new System.Windows.Forms.Timer { Interval = 1500 };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            ipCopied = false;
            Invalidate();
        };
        timer.Start();
    }

    private (string Status, string Hint, Color Dot) DescribeState()
    {
        if (server.ActiveClient is { } client)
        {
            return ($"{client} está controlando este equipo", "Pulsa Expulsar para cortar la sesión.", Theme.Warning);
        }

        return server.IsRunning
            ? ("Esperando conexiones", "Comparte tu IP y la contraseña con quien se vaya a conectar.", Theme.Success)
            : ("Acceso remoto desactivado", "Nadie puede conectarse a este equipo hasta que lo actives.", Theme.TextMuted);
    }

    private void ToggleHosting()
    {
        SetNotice(null);
        if (server.IsRunning)
        {
            server.Stop();
            settings.HostingEnabled = false;
            settings.Save();
        }
        else if (TryStart())
        {
            settings.HostingEnabled = true;
            settings.Save();
        }
    }

    private bool TryStart()
    {
        if (!ApplyPassword())
        {
            return false;
        }

        try
        {
            server.Start();
            return true;
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            SetNotice($"El puerto {server.Port} ya está en uso. ¿Hay otro RemoteClanker abierto?", isError: true);
        }
        catch (SocketException ex)
        {
            SetNotice($"No se pudo activar: {ex.Message}", isError: true);
        }

        return false;
    }

    /// <summary>Hands the typed password to the server if it is acceptable; otherwise explains why not.</summary>
    private bool ApplyPassword()
    {
        var text = passwordInput.TextBox.Text.Trim();
        if (text.Length < HostServer.MIN_PASSWORD_LENGTH)
        {
            SetNotice(server.IsRunning
                ? $"Contraseña demasiado corta (mínimo {HostServer.MIN_PASSWORD_LENGTH}): se sigue usando la anterior."
                : $"La contraseña debe tener al menos {HostServer.MIN_PASSWORD_LENGTH} caracteres.", isError: true);
            return false;
        }

        server.Password = text;
        if (noticeIsError)
        {
            SetNotice(null);
        }

        return true;
    }

    private void SetNotice(string? text, bool isError = false)
    {
        notice = text;
        noticeIsError = isError && text != null;
        Invalidate();
    }

    private void UpdateState()
    {
        var running = server.IsRunning;
        toggleButton.Text = running ? "Desactivar acceso" : "Activar acceso";
        Theme.StyleButton(toggleButton, primary: !running);
        kickButton.Visible = server.ActiveClient != null;
        Invalidate();
    }

    private void OnServerStateChanged() => RunOnUi(() =>
    {
        // A new session supersedes the previous notice ("x se desconectó", etc.).
        if (server.ActiveClient != null)
        {
            SetNotice(null);
        }

        UpdateState();
    });

    private void OnServerNotice(string message) => RunOnUi(() => SetNotice(message));

    private void RunOnUi(Action action)
    {
        if (IsHandleCreated && !IsDisposed)
        {
            BeginInvoke(() =>
            {
                if (!IsDisposed)
                {
                    action();
                }
            });
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            server.StateChanged -= OnServerStateChanged;
            server.Notice -= OnServerNotice;
            toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
