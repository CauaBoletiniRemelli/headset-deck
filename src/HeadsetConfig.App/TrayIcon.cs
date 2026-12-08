using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace HeadsetConfig.App;

/// <summary>
/// Ícone na área de notificação. O desenho é o símbolo de fone das fontes de ícones do Windows,
/// na cor que contrasta com a barra de tarefas (clara ou escura), então não há arquivo de imagem.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new();
    private IntPtr _iconHandle;

    /// <summary>Clique no ícone ou em "Abrir".</summary>
    public event EventHandler? OpenRequested;
    /// <summary>"Sair" no menu.</summary>
    public event EventHandler? ExitRequested;

    public TrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        var open = menu.Items.Add("Abrir o Headset Deck", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        open.Font = new Font(open.Font, System.Drawing.FontStyle.Bold); // ação do clique, como no padrão do Windows
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) OpenRequested?.Invoke(this, EventArgs.Empty);
        };
        _icon.Text = "Headset Deck";
        UpdateImage();
        _icon.Visible = true;

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    /// <summary>Texto ao passar o mouse. O Windows limita a 127 caracteres.</summary>
    public void SetStatus(string status)
    {
        var text = string.IsNullOrEmpty(status) ? "Headset Deck" : $"Headset Deck\n{status}";
        _icon.Text = text.Length > 127 ? text[..127] : text;
    }

    public void ShowNotification(string title, string text) =>
        _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.None);

    // Trocar o tema do Windows muda a cor da barra de tarefas.
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) UpdateImage();
    }

    private void UpdateImage()
    {
        var size = Forms.SystemInformation.SmallIconSize.Width;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; // fundo transparente: sem ClearType
            using var font = new Font(IconFontFamily(), size * 0.78f, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(TaskbarIsLight() ? Color.Black : Color.White);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("", font, brush, new RectangleF(0, 0, size, size), format); // "Headphone"
        }

        var handle = bitmap.GetHicon();
        _icon.Icon = Icon.FromHandle(handle);
        if (_iconHandle != IntPtr.Zero) DestroyIcon(_iconHandle);
        _iconHandle = handle;
    }

    private static string IconFontFamily()
    {
        using var fonts = new InstalledFontCollection();
        // Windows 11 tem a Fluent; o Windows 10, a MDL2. As duas têm o mesmo código para o fone.
        return fonts.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    }

    private static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int light && light == 1;
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        if (_iconHandle != IntPtr.Zero) DestroyIcon(_iconHandle);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
