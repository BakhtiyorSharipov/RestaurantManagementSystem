using System.Windows;
using System.Windows.Controls;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Manager;

// Asks for the new owner password twice. The password goes only to the local API container through stdin.
internal sealed class OwnerPasswordWindow : Window
{
    private readonly PasswordBox _password = new() { Margin = new Thickness(0, 4, 0, 12), Padding = new Thickness(6) };
    private readonly PasswordBox _confirm = new() { Margin = new Thickness(0, 4, 0, 12), Padding = new Thickness(6) };
    private readonly TextBlock _error = new() { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };

    private OwnerPasswordWindow()
    {
        Title = "Reset owner password";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _password.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, "New owner password");
        _confirm.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, "Repeat password");
        var ok = new Button { Content = "Set password", IsDefault = true, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 6, 14, 6) };
        ok.Click += (_, _) => Submit();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
            Text = "Sets a new password for the owner account (admin), reactivates it and signs out every device. Use 14-64 letters, digits or . _ ! @ % + -"
        });
        panel.Children.Add(new TextBlock { Text = "New password" });
        panel.Children.Add(_password);
        panel.Children.Add(new TextBlock { Text = "Repeat password" });
        panel.Children.Add(_confirm);
        panel.Children.Add(_error);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => _password.Focus();
    }

    private void Submit()
    {
        if (!Lifecycle.OwnerPassword(_password.Password)) _error.Text = "Use 14-64 letters, digits or . _ ! @ % + -";
        else if (_password.Password != _confirm.Password) _error.Text = "The passwords do not match.";
        else DialogResult = true;
    }

    internal static string? Ask(Window owner)
    {
        var dialog = new OwnerPasswordWindow { Owner = owner };
        return dialog.ShowDialog() == true ? dialog._password.Password : null;
    }
}
