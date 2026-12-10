using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace CodegaVpn;

public partial class RunningAppsDialog : Window
{
    internal string? SelectedPath => AppList.SelectedItem is RunningApp app ? app.Path : null;

    internal RunningAppsDialog(IReadOnlyList<RunningApp> apps)
    {
        InitializeComponent();
        AppList.ItemsSource = apps;
        if (apps.Count > 0)
            AppList.SelectedIndex = 0;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedPath is not null)
            DialogResult = true;
    }
}

internal sealed record RunningApp(string Name, string Path)
{
    public static RunningApp[] Read()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var current = Process.GetCurrentProcess();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id != current.Id && process.SessionId == current.SessionId &&
                        process.MainWindowHandle != IntPtr.Zero && process.MainModule?.FileName is { } path &&
                        ConnectionOptions.IsExecutablePath(path))
                        paths.Add(path);
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException)
                {
                    // A process can exit during enumeration or restrict access to its executable path.
                }
            }
        }

        return paths.Select(path => new RunningApp(System.IO.Path.GetFileName(path), path))
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(app => app.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
