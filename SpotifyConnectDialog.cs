using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SpotifyTaskbarWidget;

internal sealed class SpotifyConnectDialog : Window
{
    private readonly TextBox _clientId;
    public string ClientId => _clientId.Text.Trim();

    public SpotifyConnectDialog(string currentClientId)
    {
        Title = "Connect TaskbarTune to Spotify";
        Width = 520;
        Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18));
        Foreground = Brushes.White;

        var root = new Grid { Margin = new Thickness(24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var title = new TextBlock
        {
            Text = "Connect the extra Spotify features",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12),
        };
        root.Children.Add(title);

        var instructions = new TextBlock
        {
            Text = "The setup and approval happen in your browser. Create a personal Spotify app, add the redirect address shown below, and paste its Client ID. Never paste the Client Secret.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)),
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 14),
        };
        Grid.SetRow(instructions, 1);
        root.Children.Add(instructions);

        var browserActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 14),
        };
        var dashboard = new Button
        {
            Content = "1  Open Spotify Dashboard",
            MinWidth = 184,
            Padding = new Thickness(12, 7, 12, 7),
            Margin = new Thickness(0, 0, 8, 0),
        };
        dashboard.Click += (_, _) => Process.Start(new ProcessStartInfo(
            "https://developer.spotify.com/dashboard") { UseShellExecute = true });
        var copyRedirect = new Button
        {
            Content = "2  Copy redirect URI",
            MinWidth = 160,
            Padding = new Thickness(12, 7, 12, 7),
        };
        copyRedirect.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(SpotifyWebApi.RedirectUri);
                copyRedirect.Content = "Redirect URI copied ✓";
            }
            catch
            {
                MessageBox.Show(this, "Could not access the clipboard. Select and copy the address below instead.",
                    "TaskbarTune");
            }
        };
        browserActions.Children.Add(dashboard);
        browserActions.Children.Add(copyRedirect);
        Grid.SetRow(browserActions, 2);
        root.Children.Add(browserActions);

        var fields = new StackPanel();
        fields.Children.Add(new TextBlock { Text = "Redirect URI", FontWeight = FontWeights.SemiBold });
        fields.Children.Add(new TextBox
        {
            Text = SpotifyWebApi.RedirectUri,
            IsReadOnly = true,
            Margin = new Thickness(0, 5, 0, 12),
            Padding = new Thickness(8),
        });
        fields.Children.Add(new TextBlock { Text = "Client ID", FontWeight = FontWeights.SemiBold });
        _clientId = new TextBox
        {
            Text = currentClientId,
            Margin = new Thickness(0, 5, 0, 0),
            Padding = new Thickness(8),
        };
        fields.Children.Add(_clientId);
        Grid.SetRow(fields, 3);
        root.Children.Add(fields);

        var note = new TextBlock
        {
            Text = "After you continue, Spotify opens in your browser for sign-in and approval. TaskbarTune never receives your password. The authorization is encrypted to this Windows account.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        Grid.SetRow(note, 4);
        root.Children.Add(note);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", MinWidth = 86, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => DialogResult = false;
        var connect = new Button { Content = "Continue in browser", MinWidth = 150, Padding = new Thickness(12, 6, 12, 6), IsDefault = true };
        connect.Click += (_, _) =>
        {
            if (ClientId.Length < 16)
            {
                MessageBox.Show(this, "Paste the Client ID from your Spotify developer app.", "TaskbarTune");
                return;
            }
            DialogResult = true;
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(connect);
        Grid.SetRow(buttons, 5);
        root.Children.Add(buttons);

        Content = root;
    }
}
