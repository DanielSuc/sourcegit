using System;
using System.IO;
using System.Text;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace SourceGit.Views
{
    public partial class StashesPage : UserControl
    {
        /// <summary>
        ///     Hide the list of all stashes and show only the selected one. Used below the history graph.
        /// </summary>
        public bool ShowOnlySelected
        {
            get => SelectedStashBar.IsVisible;
            set
            {
                if (value && !SelectedStashBar.IsVisible)
                {
                    SelectedStashBar.IsVisible = true;
                    LeftPanel.Children.RemoveRange(0, 3);
                    LeftPanel.RowDefinitions = new RowDefinitions("0,0,0,28,*");
                }
            }
        }

        public StashesPage()
        {
            InitializeComponent();
        }

        public static ContextMenu CreateContextMenu(Control owner, ViewModels.StashesPage vm, Models.Stash stash)
        {
            var pop = new MenuItem();
            pop.Header = App.Text("StashCM.Pop");
            pop.Icon = owner.CreateMenuIcon("Icons.Stashes.Pop");
            pop.Click += async (_, ev) =>
            {
                ev.Handled = true;
                await vm.RestoreAsync(stash, true);
            };

            var apply = new MenuItem();
            apply.Header = App.Text("StashCM.Apply");
            apply.Icon = owner.CreateMenuIcon("Icons.CheckCircled");
            apply.Click += async (_, ev) =>
            {
                ev.Handled = true;
                await vm.RestoreAsync(stash, false);
            };

            var drop = new MenuItem();
            drop.Header = App.Text("StashCM.Drop");
            drop.Icon = owner.CreateMenuIcon("Icons.Clear");
            drop.Click += (_, ev) =>
            {
                vm.Drop(stash);
                ev.Handled = true;
            };

            var branch = new MenuItem();
            branch.Header = App.Text("StashCM.Branch");
            branch.Icon = owner.CreateMenuIcon("Icons.Branch.Add");
            branch.Click += (_, ev) =>
            {
                vm.CheckoutBranch(stash);
                ev.Handled = true;
            };

            var patch = new MenuItem();
            patch.Header = App.Text("StashCM.SaveAsPatch");
            patch.Icon = owner.CreateMenuIcon("Icons.Save");
            patch.Click += async (_, ev) =>
            {
                var storageProvider = TopLevel.GetTopLevel(owner)?.StorageProvider;
                if (storageProvider == null)
                    return;

                var options = new FilePickerSaveOptions();
                options.Title = App.Text("StashCM.SaveAsPatch");
                options.DefaultExtension = ".patch";
                options.FileTypeChoices = [new FilePickerFileType("Patch File") { Patterns = ["*.patch"] }];

                try
                {
                    var storageFile = await storageProvider.SaveFilePickerAsync(options);
                    if (storageFile != null)
                        await vm.SaveStashAsPatchAsync(stash, storageFile.Path.LocalPath);
                }
                catch (Exception exception)
                {
                    Models.Notification.Send(null, $"Failed to save as patch: {exception.Message}", true);
                }

                ev.Handled = true;
            };

            var copy = new MenuItem();
            copy.Header = App.Text("StashCM.CopyMessage");
            copy.Icon = owner.CreateMenuIcon("Icons.Copy");
            copy.Click += async (_, ev) =>
            {
                await owner.CopyTextAsync(stash.Message);
                ev.Handled = true;
            };

            // These keys only work in the list of stashes.
            if (owner is StashesPage)
            {
                drop.Tag = "Back/Delete";
                copy.Tag = OperatingSystem.IsMacOS() ? "⌘+C" : "Ctrl+C";
            }

            var menu = new ContextMenu();
            menu.Items.Add(pop);
            menu.Items.Add(apply);
            menu.Items.Add(drop);
            menu.Items.Add(new MenuItem { Header = "-" });
            menu.Items.Add(branch);
            menu.Items.Add(patch);
            menu.Items.Add(new MenuItem { Header = "-" });
            menu.Items.Add(copy);
            return menu;
        }

        private void OnMainLayoutSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is not Grid grid)
                return;

            var layout = ViewModels.Preferences.Instance.Layout;
            var width = grid.Bounds.Width;
            var leftWidth = Math.Max(width - 304, 300);

            if (layout.StashesLeftWidth.Value - leftWidth > 1.0)
                layout.StashesLeftWidth = new GridLength(leftWidth, GridUnitType.Pixel);
        }

        private async void OnStashListKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is ViewModels.StashesPage { SelectedStash: { } stash } vm)
            {
                if (e.Key is Key.Delete or Key.Back)
                {
                    vm.Drop(stash);
                    e.Handled = true;
                }
                else if (e.Key is Key.C && e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control))
                {
                    await this.CopyTextAsync(stash.Message);
                    e.Handled = true;
                }
            }
        }

        private void OnStashContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (DataContext is ViewModels.StashesPage vm &&
                sender is Border { DataContext: Models.Stash stash } border)
            {
                var menu = CreateContextMenu(this, vm, stash);
                menu.Open(border);
            }

            e.Handled = true;
        }

        private void OnStashDoubleTapped(object sender, TappedEventArgs e)
        {
            if (DataContext is ViewModels.StashesPage vm &&
                sender is Border { DataContext: Models.Stash stash })
                vm.Apply(stash);

            e.Handled = true;
        }

        private async void OnPopSelectedStash(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.StashesPage { SelectedStash: { } stash } vm)
                await vm.RestoreAsync(stash, true);

            e.Handled = true;
        }

        private async void OnApplySelectedStash(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.StashesPage { SelectedStash: { } stash } vm)
                await vm.RestoreAsync(stash, false);

            e.Handled = true;
        }

        private void OnDropSelectedStash(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.StashesPage { SelectedStash: { } stash } vm)
                vm.Drop(stash);

            e.Handled = true;
        }

        private void OnChangeContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (DataContext is ViewModels.StashesPage { ChangeSelection: { Count: > 0 } selection } vm)
            {
                var selectedSingleFolder = selection.IsSingleFolder;
                var fullPathOfFolder = selectedSingleFolder ? vm.GetAbsPath(selection.SingleFolderPath) : null;
                var relativePathOfFolder = selectedSingleFolder ? selection.SingleFolderPath : null;

                var menu = new ContextMenu();
                if (selection.Count == 1)
                {
                    var change = selection.Changes[0];
                    var changeFullPath = vm.GetAbsPath(change.Path);

                    if (!selection.HasFolder)
                    {
                        var openWithMerger = new MenuItem();
                        openWithMerger.Header = App.Text("OpenInExternalMergeTool");
                        openWithMerger.Icon = this.CreateMenuIcon("Icons.OpenWith");
                        openWithMerger.Tag = OperatingSystem.IsMacOS() ? "⌘+⇧+D" : "Ctrl+Shift+D";
                        openWithMerger.Click += (_, ev) =>
                        {
                            vm.OpenChangeWithExternalDiffTool(change);
                            ev.Handled = true;
                        };
                        menu.Items.Add(openWithMerger);
                    }

                    if (!selection.HasFolder || selectedSingleFolder)
                    {
                        var explore = new MenuItem();
                        explore.Header = App.Text("RevealFile");
                        explore.Icon = this.CreateMenuIcon("Icons.Explore");
                        explore.IsEnabled = selectedSingleFolder ? Directory.Exists(fullPathOfFolder) : File.Exists(changeFullPath);
                        explore.Click += (_, ev) =>
                        {
                            Native.OS.OpenInFileManager(selectedSingleFolder ? fullPathOfFolder : changeFullPath);
                            ev.Handled = true;
                        };
                        menu.Items.Add(explore);
                    }

                    if (menu.Items.Count > 0)
                        menu.Items.Add(new MenuItem { Header = "-" });
                }

                var applyChanges = new MenuItem();
                applyChanges.Header = App.Text("StashCM.ApplyFileChanges");
                applyChanges.Icon = this.CreateMenuIcon("Icons.Diff");
                applyChanges.Click += async (_, ev) =>
                {
                    await vm.ApplySelectedChanges(selection.Changes);
                    ev.Handled = true;
                };

                var checkoutFiles = new MenuItem();
                checkoutFiles.Header = App.Text("ChangeCM.CheckoutThisRevision");
                checkoutFiles.Icon = this.CreateMenuIcon("Icons.File.Checkout");
                checkoutFiles.Click += async (_, ev) =>
                {
                    await vm.CheckoutFilesAsync(selection.Changes);
                    ev.Handled = true;
                };

                var copyPath = new MenuItem();
                copyPath.Header = App.Text("CopyPath");
                copyPath.Icon = this.CreateMenuIcon("Icons.Copy");
                copyPath.Tag = OperatingSystem.IsMacOS() ? "⌘+C" : "Ctrl+C";
                copyPath.Click += async (_, ev) =>
                {
                    if (selectedSingleFolder)
                    {
                        await this.CopyTextAsync(relativePathOfFolder);
                    }
                    else if (selection.Changes.Count == 1)
                    {
                        await this.CopyTextAsync(selection.Changes[0].Path);
                    }
                    else
                    {
                        var builder = new StringBuilder();
                        foreach (var c in selection.Changes)
                            builder.AppendLine(c.Path);

                        await this.CopyTextAsync(builder.ToString());
                    }

                    ev.Handled = true;
                };

                var copyFullPath = new MenuItem();
                copyFullPath.Header = App.Text("CopyFullPath");
                copyFullPath.Icon = this.CreateMenuIcon("Icons.Copy");
                copyFullPath.Tag = OperatingSystem.IsMacOS() ? "⌘+⇧+C" : "Ctrl+Shift+C";
                copyFullPath.Click += async (_, ev) =>
                {
                    if (selectedSingleFolder)
                    {
                        await this.CopyTextAsync(fullPathOfFolder);
                    }
                    else if (selection.Changes.Count == 1)
                    {
                        await this.CopyTextAsync(vm.GetAbsPath(selection.Changes[0].Path));
                    }
                    else
                    {
                        var builder = new StringBuilder();
                        foreach (var c in selection.Changes)
                            builder.AppendLine(vm.GetAbsPath(c.Path));

                        await this.CopyTextAsync(builder.ToString());
                    }

                    ev.Handled = true;
                };

                menu.Items.Add(applyChanges);
                menu.Items.Add(checkoutFiles);
                menu.Items.Add(new MenuItem { Header = "-" });
                menu.Items.Add(copyPath);
                menu.Items.Add(copyFullPath);
                menu.Open(sender as Control);
            }

            e.Handled = true;
        }

        private async void OnChangeCollectionViewKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not ViewModels.StashesPage { ChangeSelection: { Count: > 0 } selection } vm)
                return;

            if (e.KeyModifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control) && e.Key == Key.C)
            {
                var builder = new StringBuilder();
                var copyAbsPath = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
                if (selection.IsSingleFolder)
                {
                    builder.Append(copyAbsPath ? vm.GetAbsPath(selection.SingleFolderPath) : selection.SingleFolderPath);
                }
                else if (selection.Changes.Count == 1)
                {
                    builder.Append(copyAbsPath ? vm.GetAbsPath(selection.Changes[0].Path) : selection.Changes[0].Path);
                }
                else
                {
                    foreach (var c in selection.Changes)
                        builder.AppendLine(copyAbsPath ? vm.GetAbsPath(c.Path) : c.Path);
                }

                await this.CopyTextAsync(builder.ToString());
                e.Handled = true;
            }
        }
    }
}
