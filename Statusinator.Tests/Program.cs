using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Statusinator;
using Statusinator.Models;
using Statusinator.Services;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var application = new TestApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                TestTrayTooltip(application);
                await TestAvailableComponentsAsync();
                await TestUnavailableAndRetryAsync();
                Console.WriteLine("Tray tooltip and component settings tests passed.");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Environment.ExitCode = 1;
            }
            finally
            {
                application.Shutdown();
            }
        });
        application.Run();
    }

    private static void TestTrayTooltip(TestApp app)
    {
        var icon = new System.Windows.Forms.NotifyIcon();
        SetAppField(app, "_notifyIcon", icon);
        SetAppField(app, "_overallItem", new System.Windows.Forms.ToolStripMenuItem());
        SetAppField(app, "_lastCheckedItem", new System.Windows.Forms.ToolStripMenuItem());
        SetAppField(app, "_errorItem", new System.Windows.Forms.ToolStripMenuItem());
        var statuses = new Dictionary<string, ComponentHealth>(StringComparer.OrdinalIgnoreCase)
        {
            ["Actions"] = ComponentHealth.FromApi("Actions", "major_outage"),
            ["Pull Requests"] = ComponentHealth.FromApi("Pull Requests", "operational"),
            ["Git Operations"] = ComponentHealth.FromApi("Git Operations", "operational")
        };
        SetAppField(app, "_currentStatuses", statuses);
        var updateTray = typeof(App).GetMethod("UpdateTray", BindingFlags.Instance | BindingFlags.NonPublic)!;
        updateTray.Invoke(app, null);
        Require(icon.Text == "Statusinator: GitHub - Major outage",
            $"The tray tooltip must identify GitHub and its status; got '{icon.Text}'.");

        statuses.Remove("Actions");
        updateTray.Invoke(app, null);
        Require(icon.Text == "Statusinator: GitHub - Status unknown",
            $"The unknown-status tooltip must identify GitHub; got '{icon.Text}'.");
    }

    private static void SetAppField(TestApp app, string name, object value) =>
        typeof(App).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, value);

    private static async Task TestAvailableComponentsAsync()
    {
        using var httpClient = new HttpClient(new FakeHandler(() => Response()));
        var settings = new StatusSettings(["Actions", "Old Component"], true, false);
        var window = new MainWindow(settings, new GitHubStatusClient(httpClient));
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = window.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                await WaitUntilAsync(() => Status(window).Text == "");
                var boxes = Components(window);
                Require(boxes.Count == 4, "All real and previously selected components must appear.");
                Require(boxes["Actions"].IsChecked == true, "Existing selection must remain selected.");
                Require(boxes["Old Component"].IsChecked == true &&
                    boxes["Old Component"].Content.ToString()!.Contains("not currently reported"),
                    "Missing selections must remain selected and be marked.");
                Require(boxes["Copilot"].IsChecked == false, "New components must not be selected automatically.");
                Require(boxes.ContainsKey("Unshowcased Feature"), "Real components must not be filtered by showcase metadata.");
                Require(!boxes.ContainsKey("Visit www.githubstatus.com for more information"),
                    "GitHub's informational entry must not be offered as a component.");
                boxes["Actions"].IsChecked = false;
                boxes["Old Component"].IsChecked = false;
                Save(window);
                Require(window.IsVisible && ((TextBlock)window.FindName("ValidationText")).Text.Length > 0,
                    "Saving without selected components must show validation.");
                boxes["Old Component"].IsChecked = true;
                boxes["Copilot"].IsChecked = true;
                Save(window);
                Require(window.UpdatedSettings!.Components.SequenceEqual(["Old Component", "Copilot"]),
                    "Saved selections must reflect changes and retain missing components.");
                finished.SetResult();
            }
            catch (Exception ex)
            {
                window.Close();
                finished.SetException(ex);
            }
        });

        window.ShowDialog();
        await finished.Task;
    }

    private static async Task TestUnavailableAndRetryAsync()
    {
        var calls = 0;
        using var httpClient = new HttpClient(new FakeHandler(() =>
            ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Response()));
        const string informationalEntry = "Visit www.githubstatus.com for more information";
        var settings = new StatusSettings(["Actions", informationalEntry], true, false);
        var window = new MainWindow(settings, new GitHubStatusClient(httpClient));
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = window.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                var retry = (Button)window.FindName("RetryButton");
                await WaitUntilAsync(() => retry.Visibility == Visibility.Visible);
                Require(Components(window)["Actions"].IsChecked == true,
                    "Selections must remain available when the API fails.");
                Require(Status(window).Text.Contains("Could not load"),
                    "The settings window must report API failures.");
                retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitUntilAsync(() => Status(window).Text == "");
                Require(Components(window).ContainsKey("Copilot"), "Retry must load available components.");
                Require(Components(window)["Actions"].IsChecked == true, "Retry must preserve selections.");
                var informational = Components(window)[informationalEntry];
                Require(informational.IsChecked == true &&
                    informational.Content.ToString()!.Contains("uncheck to remove"),
                    "Previously selected informational entries must be preserved and clearly marked.");
                informational.IsChecked = false;
                Save(window);
                Require(window.UpdatedSettings!.Components.SequenceEqual(["Actions"]),
                    "Unselected components must not be saved.");
                finished.SetResult();
            }
            catch (Exception ex)
            {
                window.Close();
                finished.SetException(ex);
            }
        });

        window.ShowDialog();
        await finished.Task;
    }

    private static HttpResponseMessage Response() => new(HttpStatusCode.OK)
    {
        Content = new StringContent("""
            {"components":[{"name":"Actions","status":"operational"},
                           {"name":"Copilot","status":"degraded_performance"},
                           {"name":"Visit www.githubstatus.com for more information","status":"operational","showcase":false},
                           {"name":"Unshowcased Feature","status":"operational","showcase":false}]}
            """)
    };

    private static Dictionary<string, CheckBox> Components(MainWindow window) =>
        ((StackPanel)window.FindName("ComponentsPanel")).Children.OfType<CheckBox>()
            .ToDictionary(item => (string)item.Tag);

    private static TextBlock Status(MainWindow window) =>
        (TextBlock)window.FindName("ComponentStatusText");

    private static void Save(MainWindow window) =>
        ((Button)window.FindName("SaveButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException("Timed out waiting for the settings window.");
            }
            await Task.Delay(20);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class FakeHandler(Func<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response());
    }

    private sealed class TestApp : App
    {
        protected override void OnStartup(StartupEventArgs e)
        {
        }
    }
}
