using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Statusinator.Models;
using Statusinator.Services;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace Statusinator;

public partial class App : Application
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
    private static readonly Uri GitHubStatusPage = new("https://www.githubstatus.com/");
    private readonly HttpClient _httpClient = new();
    private readonly GitHubStatusClient _statusClient;
    private readonly SettingsStore _settingsStore = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly Dictionary<string, ToolStripMenuItem> _componentItems =
        new(StringComparer.OrdinalIgnoreCase);
    private StatusSettings _settings = StatusSettings.Default;
    private NotifyIcon? _notifyIcon;
    private ContextMenuStrip? _trayMenu;
    private ToolStripMenuItem? _overallItem;
    private ToolStripMenuItem? _lastCheckedItem;
    private ToolStripMenuItem? _errorItem;
    private Dictionary<string, ComponentHealth> _currentStatuses =
        new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ComponentHealth> _previousStatuses =
        new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? _lastChecked;
    private string? _lastError;
    private CancellationTokenSource? _pollCancellation;
    private bool _hasPreviousSnapshot;

    public App()
    {
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Statusinator/1.0");
        _statusClient = new GitHubStatusClient(_httpClient);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            _settings = await _settingsStore.LoadAsync();
            StartupManager.SetEnabled(_settings.LaunchAtLogin);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(
                $"Statusinator could not load its settings or configure Windows startup.\n\n{ex.Message}",
                "Statusinator",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        BuildTrayMenu();
        _notifyIcon = new NotifyIcon
        {
            Icon = TrayIconFactory.Create(HealthLevel.Unknown),
            Text = "Statusinator: checking GitHub",
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _notifyIcon.BalloonTipClicked += (_, _) => OpenGitHubStatus();
        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
            {
                OpenGitHubStatus();
            }
        };

        _pollCancellation = new CancellationTokenSource();
        await RefreshAsync(_pollCancellation.Token);
        _ = PollAsync(_pollCancellation.Token);
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await RefreshAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (!await _refreshLock.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            try
            {
                var response = await _statusClient.GetComponentsAsync(cancellationToken);
                var nextStatuses = _settings.Components.ToDictionary(
                    name => name,
                    name => response.TryGetValue(name, out var status)
                        ? ComponentHealth.FromApi(name, status)
                        : ComponentHealth.Unknown(name, "Not reported by GitHub"),
                    StringComparer.OrdinalIgnoreCase);

                if (_hasPreviousSnapshot)
                {
                    NotifyStatusChanges(_previousStatuses, nextStatuses);
                }

                _previousStatuses = nextStatuses;
                _currentStatuses = nextStatuses;
                _hasPreviousSnapshot = true;
                _lastChecked = DateTimeOffset.Now;
                _lastError = null;
            }
            catch (HttpRequestException ex)
            {
                SetUnavailable(ex.Message);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                SetUnavailable($"The request timed out. {ex.Message}".Trim());
            }
            catch (JsonException ex)
            {
                SetUnavailable($"GitHub returned an invalid status response. {ex.Message}");
            }
        }
        finally
        {
            UpdateTray();
            _refreshLock.Release();
        }
    }

    private void SetUnavailable(string error)
    {
        var unavailable = _settings.Components.ToDictionary(
            name => name,
            name => ComponentHealth.Unknown(name, "Status API unavailable"),
            StringComparer.OrdinalIgnoreCase);

        if (_hasPreviousSnapshot)
        {
            NotifyStatusChanges(_previousStatuses, unavailable);
        }

        _previousStatuses = unavailable;
        _currentStatuses = unavailable;
        _hasPreviousSnapshot = true;
        _lastChecked = DateTimeOffset.Now;
        _lastError = error;
    }

    private void NotifyStatusChanges(
        IReadOnlyDictionary<string, ComponentHealth> previous,
        IReadOnlyDictionary<string, ComponentHealth> current)
    {
        if (!_settings.NotificationsEnabled || _notifyIcon is null)
        {
            return;
        }

        foreach (var (name, status) in current)
        {
            if (!previous.TryGetValue(name, out var oldStatus) || oldStatus.ApiStatus == status.ApiStatus)
            {
                continue;
            }

            var recovered = status.Level == HealthLevel.Operational &&
                oldStatus.Level is not HealthLevel.Operational;
            var title = recovered ? $"{name} has recovered" : $"{name}: {status.Label}";
            var message = recovered
                ? $"{name} is operational again."
                : $"{name} is reporting {status.Label.ToLowerInvariant()}.";
            var icon = status.Level is HealthLevel.MajorOutage or HealthLevel.PartialOutage
                ? ToolTipIcon.Warning
                : ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(5000, title, message, icon);
        }
    }

    private void BuildTrayMenu()
    {
        _componentItems.Clear();
        var menu = new ContextMenuStrip();
        _overallItem = new ToolStripMenuItem { Enabled = false };
        menu.Items.Add(_overallItem);
        menu.Items.Add(new ToolStripSeparator());

        foreach (var component in _settings.Components)
        {
            var item = new ToolStripMenuItem { Enabled = false };
            _componentItems.Add(component, item);
            menu.Items.Add(item);
        }

        menu.Items.Add(new ToolStripSeparator());
        _lastCheckedItem = new ToolStripMenuItem { Enabled = false };
        _errorItem = new ToolStripMenuItem { Enabled = false, Visible = false };
        menu.Items.Add(_lastCheckedItem);
        menu.Items.Add(_errorItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Open GitHub Status", null, (_, _) => OpenGitHubStatus()));
        menu.Items.Add(new ToolStripMenuItem("Refresh now", null, async (_, _) =>
        {
            if (_pollCancellation is not null)
            {
                await RefreshAsync(_pollCancellation.Token);
            }
        }));
        menu.Items.Add(new ToolStripMenuItem("Settings", null, async (_, _) => await ShowSettingsAsync()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => Shutdown()));

        var previousMenu = _trayMenu;
        _trayMenu = menu;
        if (_notifyIcon is not null)
        {
            _notifyIcon.ContextMenuStrip = menu;
        }

        previousMenu?.Dispose();
    }

    private void UpdateTray()
    {
        if (_notifyIcon is null || _overallItem is null || _lastCheckedItem is null || _errorItem is null)
        {
            return;
        }

        var overall = GetOverallHealth();
        _overallItem.Text = $"{overall.Glyph}  GitHub: {overall.Label}";
        _overallItem.ForeColor = overall.Color;

        foreach (var (name, item) in _componentItems)
        {
            var status = _currentStatuses.TryGetValue(name, out var found)
                ? found
                : ComponentHealth.Unknown(name, "Waiting for first check");
            item.Text = $"{status.Glyph}  {name}: {status.Label}";
            item.ForeColor = status.Color;
        }

        _lastCheckedItem.Text = _lastChecked is null
            ? "Last checked: waiting"
            : $"Last checked: {_lastChecked.Value.ToLocalTime():h:mm:ss tt}";
        _errorItem.Visible = !string.IsNullOrWhiteSpace(_lastError);
        _errorItem.Text = $"Check error: {_lastError}";

        var tooltip = $"Statusinator: GitHub - {overall.Label}";
        _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
        var updatedIcon = TrayIconFactory.Create(overall.Level);
        var oldIcon = _notifyIcon.Icon;
        _notifyIcon.Icon = updatedIcon;
        oldIcon?.Dispose();
    }

    private ComponentHealth GetOverallHealth()
    {
        if (_settings.Components.Count == 0)
        {
            return ComponentHealth.Unknown("GitHub", "No components selected");
        }

        var statuses = _settings.Components
            .Select(name => _currentStatuses.TryGetValue(name, out var status)
                ? status
                : ComponentHealth.Unknown(name, "Waiting for first check"))
            .ToArray();

        return statuses.Any(status => status.Level == HealthLevel.Unknown)
            ? ComponentHealth.Unknown("GitHub", "Status unknown")
            : statuses.MaxBy(status => status.Level) ?? ComponentHealth.Unknown("GitHub", "Status unknown");
    }

    private async Task ShowSettingsAsync()
    {
        var window = new MainWindow(_settings, _statusClient);
        if (window.ShowDialog() != true || window.UpdatedSettings is not { } updated)
        {
            return;
        }

        try
        {
            await _settingsStore.SaveAsync(updated);
            StartupManager.SetEnabled(updated.LaunchAtLogin);
            _settings = updated;
            _currentStatuses = new Dictionary<string, ComponentHealth>(StringComparer.OrdinalIgnoreCase);
            _previousStatuses = new Dictionary<string, ComponentHealth>(StringComparer.OrdinalIgnoreCase);
            _hasPreviousSnapshot = false;
            BuildTrayMenu();
            await RefreshAsync(_pollCancellation?.Token ?? CancellationToken.None);
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(
                $"Statusinator could not save the settings or update Windows startup.\n\n{ex.Message}",
                "Statusinator",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static void OpenGitHubStatus()
    {
        Process.Start(new ProcessStartInfo(GitHubStatusPage.AbsoluteUri) { UseShellExecute = true });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _pollCancellation?.Cancel();
        _notifyIcon?.Dispose();
        _trayMenu?.Dispose();
        _httpClient.Dispose();
        base.OnExit(e);
    }
}
