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

using Avalonia.Controls;
using Avalonia.Input;
using ShareX.ImageEditor.Localization;
using ShareX.ImageEditor.Presentation.ViewModels;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Input;

namespace ShareX.ImageEditor.Presentation.Views
{
    /// <summary>
    /// The File menu the image editor has in the macOS menu bar, beside the ShareX menu. macOS shows it while the editor
    /// is the window in front. Its shortcuts reach the menu before they reach the window, so none of them runs twice.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    internal sealed class MacOSFileMenu
    {
        private sealed record Entry(NativeMenuItem Item, ICommand Command, KeyGesture? Gesture, bool OnStartScreen);

        private readonly EditorWindow _window;
        private readonly MainViewModel _viewModel;
        private readonly List<Entry> _entries = [];
        private readonly NativeMenuItem _recentItem = new(Strings.AnnotationToolbar_Openrecent) { Menu = new NativeMenu() };
        private readonly NativeMenuItem _captureRegionItem;
        private readonly NativeMenuItem _captureFullscreenItem;

        public static void Attach(EditorWindow window, MainViewModel viewModel)
        {
            NativeMenu.SetMenu(window, new MacOSFileMenu(window, viewModel).CreateMenuBar());
        }

        private MacOSFileMenu(EditorWindow window, MainViewModel viewModel)
        {
            _window = window;
            _viewModel = viewModel;

            _captureRegionItem = AddEntry(Strings.EditorView_NewFromScreenshotRegionEllipsis, viewModel.NewFromScreenshotRegionCommand, onStartScreen: true);
            _captureFullscreenItem = AddEntry(Strings.EditorView_NewFromScreenshotFullScreen, viewModel.NewFromScreenshotFullscreenCommand, onStartScreen: true);
        }

        private NativeMenu CreateMenuBar()
        {
            NativeMenuItem close = new(Strings.EditorWindow_Close) { Gesture = new KeyGesture(Key.W, KeyModifiers.Meta) };
            close.Click += (_, _) =>
            {
                if (!HasSheet()) _window.Close();
            };

            NativeMenu file = new();
            file.Items.Add(AddEntry(Strings.AnnotationToolbar_NewEllipsis, _viewModel.NewImageCommand, Key.N, onStartScreen: true));
            file.Items.Add(AddEntry(Strings.AnnotationToolbar_OpenEllipsis, _viewModel.OpenImageCommand, Key.O, onStartScreen: true));
            file.Items.Add(_recentItem);
            file.Items.Add(_captureRegionItem);
            file.Items.Add(_captureFullscreenItem);
            file.Items.Add(new NativeMenuItemSeparator());
            file.Items.Add(close);
            file.Items.Add(AddEntry(Strings.AnnotationToolbar_Save, _viewModel.SaveCommand, Key.S));
            file.Items.Add(AddEntry(Strings.AnnotationToolbar_SaveasEllipsis, _viewModel.SaveAsCommand, Key.S, KeyModifiers.Shift));
            file.Items.Add(new NativeMenuItemSeparator());
            file.Items.Add(AddEntry(RemoveShortcut(Strings.EditorView_UploadimageCtrlU), _viewModel.UploadCommand, Key.U));
            file.Items.Add(AddEntry(RemoveShortcut(Strings.EditorView_PinimagetoscreenCtrlP), _viewModel.PinToScreenCommand, Key.P));
            file.Items.Add(new NativeMenuItemSeparator());
            file.Items.Add(AddEntry(RemoveShortcut(Strings.EditorView_PrintimageEllipsisCtrlShiftP), _viewModel.PrintCommand, Key.P, KeyModifiers.Shift));

            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            ((INotifyCollectionChanged)_viewModel.RecentImageFiles).CollectionChanged += (_, _) => UpdateRecentFiles();
            UpdateRecentFiles();
            Update();

            return new NativeMenu { new NativeMenuItem(Strings.ToolbarCustomizationItemViewModel_File) { Menu = file } };
        }

        private NativeMenuItem AddEntry(string header, ICommand command, Key key = Key.None, KeyModifiers modifiers = KeyModifiers.None,
            bool onStartScreen = false)
        {
            NativeMenuItem item = new(header);
            Entry entry = new(item, command, key == Key.None ? null : new KeyGesture(key, modifiers | KeyModifiers.Meta), onStartScreen);
            item.Click += (_, _) => Run(entry);
            command.CanExecuteChanged += (_, _) => Update();
            _entries.Add(entry);
            return item;
        }

        private void Run(Entry entry)
        {
            if (HasSheet() || !CanRun(entry)) return;

            CommitText();

            // As the start screen's own New and Open buttons do
            if (entry.Command == _viewModel.NewImageCommand || entry.Command == _viewModel.OpenImageCommand)
            {
                CloseStartScreen();
            }

            entry.Command.Execute(null);
        }

        // Behind an open dialog the editor takes no commands, except that the start screen offers New and Open itself
        private bool CanRun(Entry entry)
        {
            return entry.Command.CanExecute(null) &&
                (!_viewModel.IsModalOpen || (entry.OnStartScreen && _viewModel.ModalContent is StartScreenDialogViewModel));
        }

        // The Mac's open and save panels hang on the window as a sheet. The editor waits for the panel's answer, so it is
        // not to be closed or to open another one under it
        private bool HasSheet()
        {
            IntPtr window = _window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            return window != IntPtr.Zero && SendForPointer(window, Selector("attachedSheet")) != IntPtr.Zero;
        }

        // Text still being typed on the picture joins it when the text box loses the focus. A click on a toolbar button
        // takes the focus, and the menu bar does not
        private void CommitText()
        {
            if (_window.FocusManager?.GetFocusedElement() is TextBox)
            {
                _window.FindControl<EditorView>("EditorViewControl")?.Focus();
            }
        }

        private void CloseStartScreen()
        {
            if (_viewModel.IsModalOpen && _viewModel.ModalContent is StartScreenDialogViewModel)
            {
                _viewModel.CloseModalCommand.Execute(null);
            }
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MainViewModel.IsModalOpen) or nameof(MainViewModel.ModalContent))
            {
                Update();
            }
        }

        private void Update()
        {
            foreach (Entry entry in _entries)
            {
                entry.Item.IsEnabled = CanRun(entry);

                // A toolbar item's own hotkey goes before the editor's shortcuts, and the menu would take the keys first
                entry.Item.Gesture = entry.Gesture != null && !IsToolbarHotkey(entry.Gesture) ? entry.Gesture : null;
            }

            _captureRegionItem.IsVisible = _viewModel.CanCaptureRegion;
            _captureFullscreenItem.IsVisible = _viewModel.CanCaptureFullscreen;
        }

        private bool IsToolbarHotkey(KeyGesture gesture)
        {
            KeyModifiers withControl = (gesture.KeyModifiers & ~KeyModifiers.Meta) | KeyModifiers.Control;
            return _viewModel.HasToolbarHotkey(gesture.Key, gesture.KeyModifiers) || _viewModel.HasToolbarHotkey(gesture.Key, withControl);
        }

        private void UpdateRecentFiles()
        {
            NativeMenu menu = _recentItem.Menu!;
            menu.Items.Clear();

            foreach (string filePath in _viewModel.RecentImageFiles)
            {
                // One underscore would be taken for the mark of an access key and left out
                NativeMenuItem item = new(Path.GetFileName(filePath).Replace("_", "__")) { ToolTip = filePath };
                item.Click += (_, _) =>
                {
                    if (HasSheet() || (_viewModel.IsModalOpen && _viewModel.ModalContent is not StartScreenDialogViewModel)) return;
                    CommitText();
                    _viewModel.OpenRecentImageCommand.Execute(filePath);
                };
                menu.Items.Add(item);
            }

            _recentItem.IsVisible = _viewModel.HasRecentImageFiles;
        }

        // The toolbar's tooltips end in their Ctrl shortcut. The menu shows the Command one beside the name
        private static string RemoveShortcut(string tooltip) => Regex.Replace(tooltip, @"\s*\([^()]*\)\s*$", "");

        [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "sel_registerName")]
        private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPStr)] string name);

        [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendForPointer(IntPtr receiver, IntPtr selector);
    }
}