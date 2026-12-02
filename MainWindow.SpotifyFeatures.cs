using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SpotifyTaskbarWidget;

public partial class MainWindow
{
    private void RefreshSpotifyConnectionUi()
    {
        bool connected = SpotifyWebApi.IsConfigured;
        ConnectSpotifyMenu.Header = connected ? "Spotify features: connected ✓" : L.ConnectSpotify;
        DisconnectSpotifyMenu.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        SaveToLibraryMenu.IsEnabled = connected;
        AddToPlaylistMenu.IsEnabled = connected;
    }

    private async Task<bool> EnsureSpotifyConnectedAsync()
    {
        SpotifyWebApi.Configure(_settings.SpotifyClientId);
        if (SpotifyWebApi.IsConfigured) return true;

        var dialog = new SpotifyConnectDialog(_settings.SpotifyClientId);
        if (dialog.ShowDialog() != true) return false;

        _settings.SpotifyClientId = dialog.ClientId;
        _settings.Save();
        SpotifyWebApi.Configure(dialog.ClientId);
        try
        {
            await SpotifyWebApi.ConnectAsync(dialog.ClientId);
            RefreshSpotifyConnectionUi();
            MessageBox.Show("Spotify features are connected. Queue, devices, library and playlists are ready.",
                L.AppTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show("Spotify connection failed.\n\n" + ex.Message,
                L.AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private async void ConnectSpotify_Click(object sender, RoutedEventArgs e)
    {
        if (SpotifyWebApi.IsConfigured)
        {
            MessageBox.Show("TaskbarTune is already connected to Spotify.", L.AppTitle);
            return;
        }
        await EnsureSpotifyConnectedAsync();
    }

    private void DisconnectSpotify_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Disconnect the Spotify Web API features? The normal taskbar controls will keep working.",
                L.AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        SpotifyWebApi.Disconnect();
        _settings.SpotifyClientId = "";
        _settings.Save();
        RefreshSpotifyConnectionUi();
    }

    private async void Queue_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (QueuePopup.IsOpen)
        {
            QueuePopup.IsOpen = false;
            return;
        }
        if (!await EnsureSpotifyConnectedAsync()) return;
        QueuePopup.IsOpen = true;
        QueueSummaryText.Text = "Loading Spotify queue…";
        QueueItemsPanel.Children.Clear();
        QueueItemsPanel.Children.Add(PopupMessage("Loading queue…"));
        try
        {
            IReadOnlyList<SpotifyQueueItem> queue = await SpotifyWebApi.GetQueueAsync();
            QueueItemsPanel.Children.Clear();
            QueueSummaryText.Text = queue.Count == 1 ? "1 track" : $"{queue.Count} tracks";
            if (queue.Count == 0)
            {
                QueueItemsPanel.Children.Add(PopupMessage("Your Spotify queue is empty."));
                return;
            }
            int number = 1;
            foreach (SpotifyQueueItem item in queue.Take(30))
            {
                int queuePosition = number++;
                var button = new Button
                {
                    Style = (Style)FindResource("QueueRowButton"),
                    ToolTip = queuePosition == 1 ? "Play next" : $"Skip forward to track {queuePosition}",
                };
                AutomationProperties.SetName(button, $"Play {item.Name} by {item.Artist}");
                AutomationProperties.SetHelpText(button, "Advances within the existing Spotify queue");
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                row.Children.Add(new TextBlock
                {
                    Text = queuePosition.ToString(CultureInfo.InvariantCulture),
                    Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0x8B, 0x8B)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                var text = new StackPanel();
                text.Children.Add(new TextBlock
                {
                    Text = item.Name,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF4)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                text.Children.Add(new TextBlock
                {
                    Text = item.Artist,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xB5, 0xB5, 0xB5)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 11.5,
                    Margin = new Thickness(0, 2, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                var play = new TextBlock
                {
                    Text = "▶",
                    Foreground = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF)),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                Grid.SetColumn(play, 2);
                row.Children.Add(play);
                button.Content = row;
                button.Click += async (_, args) =>
                {
                    args.Handled = true;
                    button.IsEnabled = false;
                    try
                    {
                        QueueSummaryText.Text = queuePosition == 1
                            ? "Playing next track…"
                            : $"Skipping forward to track {queuePosition}…";
                        await SpotifyWebApi.AdvanceQueueAsync(queuePosition);
                        QueuePopup.IsOpen = false;
                        ScheduleHoverCollapse();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Could not play that queue item.\n\n" + ex.Message, L.AppTitle);
                        QueueSummaryText.Text = queue.Count == 1 ? "1 track" : $"{queue.Count} tracks";
                        button.IsEnabled = true;
                    }
                };
                QueueItemsPanel.Children.Add(button);
            }
        }
        catch (Exception ex)
        {
            QueueSummaryText.Text = "Queue unavailable";
            QueueItemsPanel.Children.Clear();
            QueueItemsPanel.Children.Add(PopupMessage("Could not load the queue.\n" + ex.Message));
        }
    }

    private void QueueClose_Click(object sender, RoutedEventArgs e)
    {
        QueuePopup.IsOpen = false;
        ScheduleHoverCollapse();
    }

    private async void Devices_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DevicesPopup.IsOpen)
        {
            DevicesPopup.IsOpen = false;
            return;
        }
        if (!await EnsureSpotifyConnectedAsync()) return;
        DevicesPopup.IsOpen = true;
        DeviceItemsPanel.Children.Clear();
        DeviceItemsPanel.Children.Add(PopupMessage("Finding devices…"));
        try
        {
            IReadOnlyList<SpotifyDevice> devices = await SpotifyWebApi.GetDevicesAsync();
            DeviceItemsPanel.Children.Clear();
            if (devices.Count == 0)
            {
                DeviceItemsPanel.Children.Add(PopupMessage("No Spotify Connect devices are currently available."));
                return;
            }
            foreach (SpotifyDevice device in devices)
            {
                var button = new Button
                {
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(8, 7, 8, 7),
                    Cursor = Cursors.Hand,
                    IsEnabled = !device.IsRestricted,
                    Tag = device.Id,
                };
                var row = new DockPanel();
                row.Children.Add(new TextBlock
                {
                    Text = device.IsActive ? "●" : "○",
                    Foreground = device.IsActive ? new SolidColorBrush(_albumAccent) : Subdued,
                    FontSize = 14,
                    Margin = new Thickness(0, 0, 9, 0),
                });
                var details = new StackPanel();
                details.Children.Add(new TextBlock { Text = device.Name, Foreground = Brushes.White, FontSize = 13, FontWeight = device.IsActive ? FontWeights.SemiBold : FontWeights.Normal });
                details.Children.Add(new TextBlock { Text = device.Type, Foreground = new SolidColorBrush(Color.FromRgb(0x8F, 0x8F, 0x8F)), FontSize = 10 });
                row.Children.Add(details);
                button.Content = row;
                button.Click += async (_, _) =>
                {
                    try
                    {
                        await SpotifyWebApi.TransferPlaybackAsync(device.Id);
                        DevicesPopup.IsOpen = false;
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Could not switch Spotify device.\n\n" + ex.Message, L.AppTitle);
                    }
                };
                DeviceItemsPanel.Children.Add(button);
            }
        }
        catch (Exception ex)
        {
            DeviceItemsPanel.Children.Clear();
            DeviceItemsPanel.Children.Add(PopupMessage("Could not load devices.\n" + ex.Message));
        }
    }

    private void DevicesClose_Click(object sender, RoutedEventArgs e)
    {
        DevicesPopup.IsOpen = false;
        ScheduleHoverCollapse();
    }

    private async void SaveToLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (!await EnsureSpotifyConnectedAsync()) return;
        try
        {
            await SpotifyWebApi.SaveCurrentToLibraryAsync();
            SaveToLibraryMenu.Header = "Saved to library ✓";
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not save the current track.\n\n" + ex.Message, L.AppTitle);
        }
    }

    private async void AddToPlaylist_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        AddToPlaylistMenu.Items.Clear();
        var loading = new MenuItem { Header = "Loading playlists…", IsEnabled = false };
        AddToPlaylistMenu.Items.Add(loading);
        if (!SpotifyWebApi.IsConfigured)
        {
            loading.Header = "Connect Spotify features first";
            return;
        }
        try
        {
            IReadOnlyList<SpotifyPlaylist> playlists = await SpotifyWebApi.GetPlaylistsAsync();
            AddToPlaylistMenu.Items.Clear();
            foreach (SpotifyPlaylist playlist in playlists.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var item = new MenuItem { Header = playlist.Name, Tag = playlist.Id };
                item.Click += async (_, _) =>
                {
                    try
                    {
                        await SpotifyWebApi.AddCurrentToPlaylistAsync(playlist.Id);
                        AddToPlaylistMenu.Header = "Added to " + playlist.Name + " ✓";
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Could not add the track to that playlist.\n\n" + ex.Message, L.AppTitle);
                    }
                };
                AddToPlaylistMenu.Items.Add(item);
            }
            if (playlists.Count == 0)
                AddToPlaylistMenu.Items.Add(new MenuItem { Header = "No playlists available", IsEnabled = false });
        }
        catch (Exception ex)
        {
            AddToPlaylistMenu.Items.Clear();
            AddToPlaylistMenu.Items.Add(new MenuItem { Header = "Could not load playlists: " + ex.Message, IsEnabled = false });
        }
    }

    private static TextBlock PopupMessage(string text) => new()
    {
        Text = text,
        Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)),
        FontSize = 13,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(4, 8, 4, 12),
    };

    private void ScheduleHoverCollapse()
    {
        if (!_settings.ExpandOnHover || Root.IsMouseOver || LyricsPopup.IsOpen ||
            QueuePopup.IsOpen || DevicesPopup.IsOpen) return;
        _hoverCollapseTimer.Stop();
        _hoverCollapseTimer.Start();
    }
}
