using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace RemoteClanker.Client;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(24, 25, 30);
    public static readonly Color Surface = Color.FromArgb(36, 38, 45);
    public static readonly Color SurfaceHover = Color.FromArgb(48, 51, 60);
    public static readonly Color Input = Color.FromArgb(44, 46, 54);
    public static readonly Color Border = Color.FromArgb(62, 65, 76);
    public static readonly Color Accent = Color.FromArgb(59, 130, 246);
    public static readonly Color AccentHover = Color.FromArgb(96, 153, 250);
    public static readonly Color Text = Color.FromArgb(232, 234, 240);
    public static readonly Color TextMuted = Color.FromArgb(150, 156, 170);
    public static readonly Color Error = Color.FromArgb(248, 113, 113);
    public static readonly Color Success = Color.FromArgb(74, 222, 128);
    public static readonly Color Warning = Color.FromArgb(251, 191, 36);

    public static readonly Font Body = new("Segoe UI", 10f);
    public static readonly Font BodyStrong = new("Segoe UI Semibold", 10.5f);
    public static readonly Font HeroSmall = new("Segoe UI Light", 24f);
    public static readonly Font Code = new("Consolas", 14f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Caption = new("Segoe UI Semibold", 9f);
    public static readonly Font Heading = new("Segoe UI Semibold", 13f);
    public static readonly Font InputFont = new("Segoe UI", 12f);
    public static readonly Font Hero = new("Segoe UI Light", 34f);

    public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
    {
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (diameter <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Button CreateButton(string text, bool primary)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            ForeColor = Text,
            Font = Caption,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        StyleButton(button, primary);
        return button;
    }

    public static void StyleButton(Button button, bool primary)
    {
        button.BackColor = primary ? Accent : Surface;
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.MouseOverBackColor = primary ? AccentHover : SurfaceHover;
        button.FlatAppearance.MouseDownBackColor = primary ? Accent : SurfaceHover;
    }

    /// <summary>Shows <paramref name="text"/> on the button for a moment, then restores its label.</summary>
    public static void FlashText(Button button, string text)
    {
        var original = button.Tag as string ?? button.Text;
        button.Tag = original;
        button.Text = text;
        var timer = new System.Windows.Forms.Timer { Interval = 1500 };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            if (!button.IsDisposed)
            {
                button.Text = original;
                button.Tag = null;
            }
        };
        timer.Start();
    }
}

/// <summary>A rounded text field: a borderless TextBox centered inside a bordered panel.</summary>
internal sealed class InputShell : RoundedPanel
{
    public InputShell(string placeholder, bool password = false)
    {
        FillColor = Theme.Input;
        BorderColor = Theme.Border;
        Cursor = Cursors.IBeam;
        TextBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Input,
            ForeColor = Theme.Text,
            Font = Theme.InputFont,
            PlaceholderText = placeholder,
            UseSystemPasswordChar = password,
        };
        Controls.Add(TextBox);

        TextBox.GotFocus += (_, _) => SetBorder(Theme.Accent);
        TextBox.LostFocus += (_, _) => SetBorder(Theme.Border);
        Click += (_, _) => TextBox.Focus();
    }

    public TextBox TextBox { get; }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var inset = LogicalToDeviceUnits(14);
        TextBox.Bounds = new Rectangle(
            inset,
            (ClientSize.Height - TextBox.PreferredHeight) / 2,
            Math.Max(0, ClientSize.Width - inset * 2),
            TextBox.PreferredHeight);
    }

    private void SetBorder(Color color)
    {
        BorderColor = color;
        Invalidate();
    }
}

/// <summary>A panel that paints a rounded, optionally bordered background behind its children.</summary>
internal class RoundedPanel : Panel
{
    public RoundedPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; } = 10;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = Theme.Surface;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BorderColor { get; set; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Corners outside the rounded shape show whatever is behind: a parent card's fill, else its BackColor.
        e.Graphics.Clear(Parent is RoundedPanel card ? card.FillColor : Parent?.BackColor ?? Theme.Background);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.RoundedRectangle(bounds, LogicalToDeviceUnits(Radius));
        using var brush = new SolidBrush(FillColor);
        e.Graphics.FillPath(brush, path);
        if (BorderColor is { } border)
        {
            using var pen = new Pen(border);
            e.Graphics.DrawPath(pen, path);
        }
    }
}
