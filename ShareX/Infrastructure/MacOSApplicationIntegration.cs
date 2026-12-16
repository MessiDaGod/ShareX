#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

#nullable enable

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using ShareX.AvaloniaUI.Integration;
using ShareX.HelpersLib;
using System;
using System.Reflection;
using System.Runtime.Versioning;

namespace ShareX;

/// <summary>
/// What macOS asks of an app as a whole: the ShareX menu in the menu bar, a click on the Dock icon, and quitting.
/// </summary>
[SupportedOSPlatform("macos")]
internal static class MacOSApplicationIntegration
{
    private static bool _quitAsked;

    internal static void Attach()
    {
        MacOSWindows.ApplyApplicationIcon();

        AvaloniaBootstrapper.AboutRequested += () => Open(MainFormCommand.About);
        AvaloniaBootstrapper.SettingsRequested += () => Open(MainFormCommand.ApplicationSettings);

        Application? application = Application.Current;

        if (application?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownRequested += OnShutdownRequested;
        }

        if (application?.TryGetFeature<IActivatableLifetime>() is { } activatable)
        {
            activatable.Activated += OnActivated;
        }
    }

    /// <summary>
    /// Puts ShareX in the Dock, or keeps it out as Show ShareX in the Dock says. It stays in the Dock while the menu bar
    /// icon is off, as there would be no other way to reach it.
    /// </summary>
    internal static void ApplyDockIcon(bool activate)
    {
        ApplicationConfig settings = ApplicationState.Settings;
        bool show = settings == null || settings.ShowInDock || !settings.ShowTray;

        if (Dispatcher.UIThread.CheckAccess())
        {
            MacOSWindows.ShowInDock(show, activate);
        }
        else
        {
            Dispatcher.UIThread.Post(() => MacOSWindows.ShowInDock(show, activate));
        }
    }

    private static void Open(MainFormCommand command)
    {
        // The menu is there before the main window is, while the start screen is still up
        if (MainWindowIntegration.IsInitialized && !ApplicationLifecycle.IsClosing)
        {
            MainWindowIntegration.ExecuteCommand(command);
        }
    }

    private static void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        if (ApplicationLifecycle.IsClosing)
        {
            // ShareX is on its way out already
            e.Cancel = true;
            return;
        }

        if (IsSystemShutdown(e) && !MacOSScreenRecordManager.IsRecording)
        {
            // Logging out, restarting or shutting down. macOS is not told no: the windows close as Avalonia asks them
            // to, the main window among them, and ApplicationLifecycle.OnAvaloniaStopped saves the settings.
            return;
        }

        // Quit in the menu bar or on the Dock icon, or Command+Q. Left to Avalonia, every window is asked to close and
        // the quit is given up when one stays, and the main window stays: it hides itself. So the quit takes the way
        // Exit in the menu bar icon's menu takes, which also asks first when a recording is running.
        e.Cancel = true;

        if (!_quitAsked)
        {
            _quitAsked = true;

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    ApplicationLifecycle.ForceClose();
                }
                finally
                {
                    _quitAsked = false;
                }
            });
        }
    }

    // Avalonia knows whether macOS is shutting down and tells the windows (WindowCloseReason.OSShutdown), but keeps it
    // to itself here. Without the answer a shutdown is taken for a quit: ShareX still ends, and macOS has to be told
    // to log out a second time.
    private static bool IsSystemShutdown(ShutdownRequestedEventArgs e)
    {
        try
        {
            PropertyInfo? property = typeof(ShutdownRequestedEventArgs).GetProperty("IsOSShutdown",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            return property?.GetValue(e) is true;
        }
        catch (Exception ex)
        {
            DebugHelper.WriteException(ex);
            return false;
        }
    }

    private static void OnActivated(object? sender, ActivatedEventArgs e)
    {
        // A click on the Dock icon, or ShareX opened again from Finder or Spotlight while it is running
        if (e.Kind == ActivationKind.Reopen && !MainWindowIntegration.IsVisible && !ApplicationLifecycle.IsClosing)
        {
            MainWindowIntegration.Activate();
        }
    }
}
