using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Statusinator.Models;
using Statusinator.Services;
using CheckBox = System.Windows.Controls.CheckBox;

namespace Statusinator;

public partial class MainWindow : Window
{
    private const string InformationalEntry = "Visit www.githubstatus.com for more information";
    private readonly GitHubStatusClient _statusClient;
    private readonly CancellationTokenSource _closeCancellation = new();

    public StatusSettings? UpdatedSettings { get; private set; }

    public MainWindow(StatusSettings settings, GitHubStatusClient statusClient)
    {
        InitializeComponent();
        _statusClient = statusClient;
        foreach (var component in settings.Components.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            AddComponent(component, isSelected: true);
        }

        NotificationsCheckBox.IsChecked = settings.NotificationsEnabled;
        LaunchAtLoginCheckBox.IsChecked = settings.LaunchAtLogin;
        Loaded += async (_, _) => await LoadComponentsAsync();
        Closed += (_, _) => _closeCancellation.Cancel();
    }

    private async Task LoadComponentsAsync()
    {
        RetryButton.Visibility = Visibility.Collapsed;
        ComponentStatusText.Text = "Loading GitHub components...";

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closeCancellation.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var available = await _statusClient.GetComponentsAsync(timeout.Token);
            if (_closeCancellation.IsCancellationRequested)
            {
                return;
            }

            var existing = ComponentsPanel.Children.OfType<CheckBox>()
                .ToDictionary(checkBox => (string)checkBox.Tag, StringComparer.OrdinalIgnoreCase);
            foreach (var name in available.Keys.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
            {
                if (!existing.ContainsKey(name) &&
                    !string.Equals(name, InformationalEntry, StringComparison.OrdinalIgnoreCase))
                {
                    AddComponent(name, isSelected: false);
                }
            }

            foreach (var checkBox in ComponentsPanel.Children.OfType<CheckBox>())
            {
                var name = (string)checkBox.Tag;
                checkBox.Content = string.Equals(name, InformationalEntry, StringComparison.OrdinalIgnoreCase)
                    ? $"{name} (informational entry; uncheck to remove)"
                    : available.ContainsKey(name)
                        ? name
                        : $"{name} (not currently reported by GitHub)";
            }

            ComponentStatusText.Text = "";
        }
        catch (OperationCanceledException) when (_closeCancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            ComponentStatusText.Text = ex is OperationCanceledException
                ? "Loading components timed out. Your current selections are shown."
                : $"Could not load GitHub components: {ex.Message} Your current selections are shown.";
            RetryButton.Visibility = Visibility.Visible;
        }
    }

    private void AddComponent(string name, bool isSelected)
    {
        ComponentsPanel.Children.Add(new CheckBox
        {
            Tag = name,
            Content = name,
            IsChecked = isSelected,
            Margin = new Thickness(0, 3, 0, 3),
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(226, 232, 240)),
            FontSize = 14
        });
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        await LoadComponentsAsync();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var components = ComponentsPanel.Children.OfType<CheckBox>()
            .Where(checkBox => checkBox.IsChecked == true)
            .Select(checkBox => (string)checkBox.Tag)
            .ToList();

        if (components.Count == 0)
        {
            ValidationText.Text = "Select at least one GitHub component to monitor.";
            return;
        }

        UpdatedSettings = new StatusSettings(
            components,
            NotificationsCheckBox.IsChecked == true,
            LaunchAtLoginCheckBox.IsChecked == true);
        DialogResult = true;
    }
}
