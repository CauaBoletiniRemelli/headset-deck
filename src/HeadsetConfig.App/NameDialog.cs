using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HeadsetConfig.App;

/// <summary>Caixa simples para digitar um nome (o WPF não tem InputBox).</summary>
public sealed class NameDialog : Window
{
    private readonly TextBox _input;

    private NameDialog(Window owner, string title, string prompt, string initial, int maxLength)
    {
        Owner = owner;
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _input = new TextBox { Text = initial, MaxLength = maxLength, Width = 320, Margin = new Thickness(0, 8, 0, 16) };
        var ok = new Button { Content = "Salvar", IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => { if (Value.Length > 0) DialogResult = true; };
        _input.TextChanged += (_, _) => ok.IsEnabled = Value.Length > 0;
        ok.IsEnabled = Value.Length > 0;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var root = new StackPanel { Margin = new Thickness(20) };
        root.Children.Add(new TextBlock { Text = prompt });
        root.Children.Add(_input);
        root.Children.Add(buttons);
        Content = root;

        Loaded += (_, _) => { _input.SelectAll(); Keyboard.Focus(_input); };
    }

    private string Value => _input.Text.Trim();

    /// <summary>Retorna o nome digitado, ou null se cancelado.</summary>
    public static string? Ask(Window owner, string title, string prompt, string initial = "", int maxLength = 40)
    {
        var dialog = new NameDialog(owner, title, prompt, initial, maxLength);
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }
}
