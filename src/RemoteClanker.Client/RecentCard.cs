using System.Drawing.Drawing2D;
using RemoteClanker.Shared;

namespace RemoteClanker.Client;

/// <summary>A clickable tile for one saved connection: click connects, the × (or right-click menu) forgets it.</summary>
internal sealed class RecentCard : Control
{
    private readonly ToolTip toolTip = new();
    private bool hovered;
    private bool closeHovered;

    public RecentCard(RecentConnection connection)
    {
        Connection = connection;
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor,
            true);
        Size = new Size(LogicalToDeviceUnits(176), LogicalToDeviceUnits(128));
        Margin = new Padding(0, 0, LogicalToDeviceUnits(14), LogicalToDeviceUnits(14));
        Cursor = Cursors.Hand;
        BackColor = Theme.Background;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Conectar", null, (_, _) => ConnectRequested?.Invoke(this));
        menu.Items.Add("Copiar dirección", null, (_, _) => Clipboard.SetText(Connection.Address));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Eliminar de recientes", null, (_, _) => RemoveRequested?.Invoke(this));
        ContextMenuStrip = menu;

        toolTip.SetToolTip(this, $"Conectar a {connection.Address}\nÚltima vez: {connection.LastUsedUtc.ToLocalTime():g}");
    }

    public RecentConnection Connection { get; }

    public event Action<RecentCard>? ConnectRequested;

    public event Action<RecentCard>? RemoveRequested;

    private Rectangle CloseBounds
    {
        get
        {
            var size = LogicalToDeviceUnits(22);
            var inset = LogicalToDeviceUnits(6);
            return new Rectangle(Width - size - inset, inset, size, size);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        closeHovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var overClose = CloseBounds.Contains(e.Location);
        if (overClose != closeHovered)
        {
            closeHovered = overClose;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (CloseBounds.Contains(e.Location))
        {
            RemoveRequested?.Invoke(this);
        }
        else
        {
            ConnectRequested?.Invoke(this);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Theme.RoundedRectangle(bounds, LogicalToDeviceUnits(10)))
        using (var fill = new SolidBrush(hovered ? Theme.SurfaceHover : Theme.Surface))
        using (var border = new Pen(hovered ? Theme.Accent : Theme.Border))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        DrawMonitorIcon(g);

        var padding = LogicalToDeviceUnits(14);
        var textWidth = Width - padding * 2;
        var hostBounds = new Rectangle(padding, Height - LogicalToDeviceUnits(56), textWidth, LogicalToDeviceUnits(24));
        TextRenderer.DrawText(g, Connection.Host, Theme.Heading, hostBounds, Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        var detail = Connection.Port == Protocol.DEFAULT_PORT
            ? FormatAge(Connection.LastUsedUtc)
            : $"Puerto {Connection.Port} · {FormatAge(Connection.LastUsedUtc)}";
        var detailBounds = new Rectangle(padding, Height - LogicalToDeviceUnits(30), textWidth, LogicalToDeviceUnits(18));
        TextRenderer.DrawText(g, detail, Theme.Small, detailBounds, Theme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (hovered)
        {
            DrawCloseGlyph(g);
        }
    }

    private void DrawMonitorIcon(Graphics g)
    {
        var left = LogicalToDeviceUnits(14);
        var top = LogicalToDeviceUnits(16);
        var width = LogicalToDeviceUnits(40);
        var height = LogicalToDeviceUnits(26);

        using var pen = new Pen(hovered ? Theme.AccentHover : Theme.Accent, LogicalToDeviceUnits(2));
        using (var screen = Theme.RoundedRectangle(new RectangleF(left, top, width, height), LogicalToDeviceUnits(3)))
        {
            g.DrawPath(pen, screen);
        }

        var centerX = left + width / 2f;
        var standTop = top + height;
        var standBottom = standTop + LogicalToDeviceUnits(7);
        g.DrawLine(pen, centerX, standTop, centerX, standBottom);
        g.DrawLine(pen, centerX - LogicalToDeviceUnits(9), standBottom, centerX + LogicalToDeviceUnits(9), standBottom);
    }

    private void DrawCloseGlyph(Graphics g)
    {
        var bounds = CloseBounds;
        if (closeHovered)
        {
            using var background = new SolidBrush(Theme.Border);
            g.FillEllipse(background, bounds);
        }

        var inset = LogicalToDeviceUnits(7);
        using var pen = new Pen(closeHovered ? Theme.Text : Theme.TextMuted, ScaleF(1.5f));
        g.DrawLine(pen, bounds.Left + inset, bounds.Top + inset, bounds.Right - inset, bounds.Bottom - inset);
        g.DrawLine(pen, bounds.Right - inset, bounds.Top + inset, bounds.Left + inset, bounds.Bottom - inset);
    }

    private float ScaleF(float value) => value * DeviceDpi / 96f;

    private static string FormatAge(DateTime utc)
    {
        var age = DateTime.UtcNow - utc;
        if (age < TimeSpan.FromMinutes(1))
        {
            return "Hace un momento";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return $"Hace {(int)age.TotalMinutes} min";
        }

        if (age < TimeSpan.FromDays(1))
        {
            return $"Hace {(int)age.TotalHours} h";
        }

        if (age < TimeSpan.FromDays(7))
        {
            var days = (int)age.TotalDays;
            return days == 1 ? "Ayer" : $"Hace {days} días";
        }

        return utc.ToLocalTime().ToString("d");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            toolTip.Dispose();
            ContextMenuStrip?.Dispose();
        }

        base.Dispose(disposing);
    }
}
