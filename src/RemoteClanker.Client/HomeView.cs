using System.ComponentModel;
using System.Net;
using RemoteClanker.Host;
using RemoteClanker.Shared;

namespace RemoteClanker.Client;

/// <summary>
/// Start screen: an address bar to connect to another machine, a card to let others connect to this one,
/// and the recently used hosts as tiles.
/// </summary>
internal sealed class HomeView : UserControl
{
    private const int MAX_CONTENT_WIDTH = 900;

    private readonly RecentConnectionStore recents;
    private readonly InputShell addressInput = new($"IP o IP:puerto (puerto {Protocol.DEFAULT_PORT} por defecto)");
    private readonly InputShell passwordInput = new("Contraseña remota", password: true);
    private readonly Button connectButton = Theme.CreateButton("Conectar", primary: true);
    private readonly Label statusLabel = new()
    {
        AutoSize = true,
        Font = Theme.Small,
        ForeColor = Theme.TextMuted,
        Margin = new Padding(2, 8, 0, 0),
    };
    private readonly HostCard hostCard;
    private readonly FlowLayoutPanel recentPanel = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        BackColor = Theme.Background,
        Margin = new Padding(0),
        Padding = new Padding(0, 16, 0, 0),
    };
    private readonly Label emptyLabel = new()
    {
        Text = "Todavía no hay conexiones recientes. Las IPs a las que te conectes aparecerán aquí.",
        AutoSize = true,
        Font = Theme.Body,
        ForeColor = Theme.TextMuted,
        Margin = new Padding(0, 4, 0, 0),
    };
    private readonly TableLayoutPanel content;

    public HomeView(RecentConnectionStore recents, HostServer server, AppSettings settings)
    {
        this.recents = recents;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        DoubleBuffered = true;

        content = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Theme.Background,
            Margin = new Padding(0),
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // address bar
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // status
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // own IP
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // "Conexiones recientes"
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // separator
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // tiles

        content.Controls.Add(CreateAddressBar(), 0, 0);
        content.Controls.Add(statusLabel, 0, 1);

        hostCard = new HostCard(server, settings) { Dock = DockStyle.Fill };
        hostCard.Margin = new Padding(0, 20, 0, 0);
        content.Controls.Add(hostCard, 0, 2);

        content.Controls.Add(new Label
        {
            Text = "Conexiones recientes",
            AutoSize = true,
            Font = Theme.Heading,
            ForeColor = Theme.Text,
            Margin = new Padding(0, 32, 0, 10),
        }, 0, 3);
        content.Controls.Add(new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = Theme.Border, Margin = new Padding(0) }, 0, 4);
        content.Controls.Add(recentPanel, 0, 5);

        Controls.Add(content);

        connectButton.Click += (_, _) => RequestConnect();
        addressInput.TextBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (passwordInput.TextBox.TextLength == 0)
                {
                    passwordInput.TextBox.Focus();
                }
                else
                {
                    RequestConnect();
                }
            }
        };
        passwordInput.TextBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RequestConnect();
            }
        };

        ReloadRecents();
        RefreshLocalAddress();
    }

    /// <summary>Raised with the raw address text and password when the user asks to connect.</summary>
    public event Action<string, string>? ConnectRequested;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string AddressText
    {
        get => addressInput.TextBox.Text;
        set => addressInput.TextBox.Text = value;
    }

    public void SetBusy(bool busy)
    {
        connectButton.Enabled = !busy;
        connectButton.Text = busy ? "Conectando..." : "Conectar";
        addressInput.TextBox.ReadOnly = busy;
        passwordInput.TextBox.ReadOnly = busy;
        recentPanel.Enabled = !busy;
    }

    public void ShowStatus(string text, bool isError = false)
    {
        statusLabel.Text = text;
        statusLabel.ForeColor = isError ? Theme.Error : Theme.TextMuted;
    }

    public void FocusAddress() => addressInput.TextBox.Focus();

    public void FocusPassword() => passwordInput.TextBox.Focus();

    public void RefreshLocalAddress() => hostCard.SetAddresses(LocalNetwork.GetAddresses(), Dns.GetHostName());

    public void StartHostingIfEnabled() => hostCard.StartIfEnabled();

    public void ReloadRecents()
    {
        recentPanel.SuspendLayout();
        foreach (var control in recentPanel.Controls.OfType<RecentCard>().ToList())
        {
            recentPanel.Controls.Remove(control);
            control.Dispose();
        }

        recentPanel.Controls.Remove(emptyLabel);
        if (recents.Entries.Count == 0)
        {
            recentPanel.Controls.Add(emptyLabel);
        }

        foreach (var connection in recents.Entries)
        {
            var card = new RecentCard(connection);
            card.ConnectRequested += OnCardConnect;
            card.RemoveRequested += OnCardRemove;
            recentPanel.Controls.Add(card);
        }

        recentPanel.ResumeLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (content == null)
        {
            return;
        }

        var side = LogicalToDeviceUnits(32);
        var top = LogicalToDeviceUnits(36);
        var width = Math.Min(LogicalToDeviceUnits(MAX_CONTENT_WIDTH), Math.Max(0, ClientSize.Width - side * 2));
        content.Bounds = new Rectangle(
            (ClientSize.Width - width) / 2,
            top,
            width,
            Math.Max(0, ClientSize.Height - top - LogicalToDeviceUnits(16)));
    }

    private Control CreateAddressBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.Background,
            Margin = new Padding(0),
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(210)));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(130)));
        bar.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(46)));

        addressInput.Dock = DockStyle.Fill;
        addressInput.Margin = new Padding(0, 0, 10, 0);
        passwordInput.Dock = DockStyle.Fill;
        passwordInput.Margin = new Padding(0, 0, 10, 0);
        connectButton.Dock = DockStyle.Fill;
        connectButton.Margin = new Padding(0);
        connectButton.Font = new Font("Segoe UI Semibold", 10.5f);

        bar.Controls.Add(addressInput, 0, 0);
        bar.Controls.Add(passwordInput, 1, 0);
        bar.Controls.Add(connectButton, 2, 0);
        return bar;
    }

    private void RequestConnect()
    {
        if (!connectButton.Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(addressInput.TextBox.Text))
        {
            ShowStatus("Escribe la IP del equipo al que te quieres conectar.", isError: true);
            addressInput.TextBox.Focus();
            return;
        }

        ConnectRequested?.Invoke(addressInput.TextBox.Text.Trim(), passwordInput.TextBox.Text);
    }

    private void OnCardConnect(RecentCard card)
    {
        if (!connectButton.Enabled)
        {
            return;
        }

        AddressText = card.Connection.Address;
        if (passwordInput.TextBox.TextLength == 0)
        {
            ShowStatus($"Escribe la contraseña de {card.Connection.Host} y pulsa Enter.");
            passwordInput.TextBox.Focus();
            return;
        }

        RequestConnect();
    }

    private void OnCardRemove(RecentCard card)
    {
        recents.Remove(card.Connection);
        // Removing the card while its own click handler runs is unsafe: defer it.
        BeginInvoke(ReloadRecents);
    }
}
