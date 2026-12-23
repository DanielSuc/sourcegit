using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace SourceGit.Views
{
    public record CommitMessageTextBoxSuggestion(TextBox Target, string Text, int ReplaceStart, int ReplaceLen)
    {
        public void Use()
        {
            var text = Target.Text ?? string.Empty;
            if (ReplaceStart + ReplaceLen > text.Length)
                return;

            var builder = new StringBuilder();
            builder
                .Append(text.Substring(0, ReplaceStart))
                .Append(Text)
                .Append(text.Substring(ReplaceStart + ReplaceLen));

            Target.Text = builder.ToString();
            Target.CaretIndex = ReplaceStart + Text.Length;
        }
    }

    public class CommitSubjectTextBox : TextBox
    {
        public static readonly DirectProperty<CommitSubjectTextBox, int> SubjectLengthProperty =
            AvaloniaProperty.RegisterDirect<CommitSubjectTextBox, int>(
                nameof(SubjectLength),
                static o => o.SubjectLength);

        public int SubjectLength
        {
            get => _subjectLen;
            set => SetAndRaise(SubjectLengthProperty, ref _subjectLen, value);
        }

        public static readonly DirectProperty<CommitSubjectTextBox, int> SubjectGuideLengthProperty =
            AvaloniaProperty.RegisterDirect<CommitSubjectTextBox, int>(
                nameof(SubjectGuideLength),
                static o => o.SubjectGuideLength,
                static (o, v) => o.SubjectGuideLength = v);

        public int SubjectGuideLength
        {
            get => _subjectGuideLen;
            set => SetAndRaise(SubjectGuideLengthProperty, ref _subjectGuideLen, value);
        }

        public static readonly DirectProperty<CommitSubjectTextBox, bool> WarnSubjectLengthProperty =
            AvaloniaProperty.RegisterDirect<CommitSubjectTextBox, bool>(
                nameof(WarnSubjectLength),
                static o => o.WarnSubjectLength);

        public bool WarnSubjectLength
        {
            get => _warnSubjectLen;
            set => SetAndRaise(WarnSubjectLengthProperty, ref _warnSubjectLen, value);
        }

        protected override Type StyleKeyOverride => typeof(TextBox);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == TextProperty)
                SubjectLength = (Text ?? string.Empty).TrimEnd().Length;
            else if (change.Property == SubjectLengthProperty || change.Property == SubjectGuideLengthProperty)
                WarnSubjectLength = _subjectLen > _subjectGuideLen;
        }

        private int _subjectLen = 0;
        private int _subjectGuideLen = 0;
        private bool _warnSubjectLen = false;
    }

    public class CommitMessageTextBox : TextBox
    {
        public static readonly DirectProperty<CommitMessageTextBox, List<CommitMessageTextBoxSuggestion>> SuggestionsProperty =
            AvaloniaProperty.RegisterDirect<CommitMessageTextBox, List<CommitMessageTextBoxSuggestion>>(
                nameof(Suggestions),
                static o => o.Suggestions);

        public List<CommitMessageTextBoxSuggestion> Suggestions
        {
            get => _suggestions;
            set => SetAndRaise(SuggestionsProperty, ref _suggestions, value);
        }

        public static readonly DirectProperty<CommitMessageTextBox, int> SelectedSuggestionIndexProperty =
            AvaloniaProperty.RegisterDirect<CommitMessageTextBox, int>(
                nameof(SelectedSuggestionIndex),
                static o => o.SelectedSuggestionIndex,
                static (o, v) => o.SelectedSuggestionIndex = v);

        public int SelectedSuggestionIndex
        {
            get => _selectedSuggestionIdx;
            set => SetAndRaise(SelectedSuggestionIndexProperty, ref _selectedSuggestionIdx, value);
        }

        public static readonly DirectProperty<CommitMessageTextBox, double> SuggestionPopupYProperty =
            AvaloniaProperty.RegisterDirect<CommitMessageTextBox, double>(
                nameof(SuggestionPopupY),
                static o => o.SuggestionPopupY);

        public double SuggestionPopupY
        {
            get => _suggestionPopupY;
            set => SetAndRaise(SuggestionPopupYProperty, ref _suggestionPopupY, value);
        }

        public static readonly StyledProperty<IBrush> GuideLineBrushProperty =
            AvaloniaProperty.Register<CommitMessageTextBox, IBrush>(nameof(GuideLineBrush), Brushes.Gray);

        public IBrush GuideLineBrush
        {
            get => GetValue(GuideLineBrushProperty);
            set => SetValue(GuideLineBrushProperty, value);
        }

        protected override Type StyleKeyOverride => typeof(TextBox);

        public CommitMessageTextBox()
        {
            AcceptsReturn = true;
            AcceptsTab = true;
            TextWrapping = TextWrapping.Wrap;
            HorizontalContentAlignment = HorizontalAlignment.Left;
            VerticalContentAlignment = VerticalAlignment.Top;
            Padding = new Thickness(4);

            SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);

            if (string.IsNullOrEmpty(Text))
                return;

            var pen = new Pen(GuideLineBrush) { DashStyle = DashStyle.Dash };
            var columnTest = new FormattedText(
                "W",
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily ?? FontFamily.Default),
                ViewModels.Preferences.Instance.DefaultFontSize,
                Brushes.White);
            var columnGuideX = columnTest.WidthIncludingTrailingWhitespace * 80 + 5.5;
            context.DrawLine(pen, new Point(columnGuideX, 0), new Point(columnGuideX, Bounds.Height));
        }

        protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
        {
            base.OnApplyTemplate(e);

            _textPresenter = e.NameScope.Get<TextPresenter>("PART_TextPresenter");
            _scrollViewer = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
        }

        protected override void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            LayoutUpdated += OnLayoutUpdated;
            OnLayoutUpdated(null, null);
        }

        protected override void OnUnloaded(RoutedEventArgs e)
        {
            LayoutUpdated -= OnLayoutUpdated;
            base.OnUnloaded(e);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == TextProperty)
            {
                InvalidateVisual();
            }
            else if (change.Property == CaretIndexProperty)
            {
                var text = Text ?? string.Empty;
                if (string.IsNullOrEmpty(text))
                {
                    _suggestionMatchStartIdx = -1;
                    Suggestions = null;
                    return;
                }

                var caretIdx = CaretIndex;
                var startIdx = Math.Max(Math.Min(text.Length - 1, caretIdx - 1), 0);
                var hasWhitespace = false;
                var column = 0;
                for (var i = startIdx; i >= 0; i--)
                {
                    if (i == 0)
                    {
                        column = startIdx + 2;
                        break;
                    }

                    var ch = text[i];
                    if (ch == '\n')
                    {
                        column = startIdx - i + 1;
                        break;
                    }

                    if (!hasWhitespace)
                        hasWhitespace = char.IsWhiteSpace(ch);
                }

                var suggestionMatchStartIdx = Math.Max(caretIdx - column + 1, 0);
                if (hasWhitespace || column == 1)
                {
                    _suggestionMatchStartIdx = -1;
                    Suggestions = null;
                    return;
                }

                var editLine = text.Substring(suggestionMatchStartIdx);
                var prefixEndIdx = editLine.IndexOfAny([' ', '\t', '\r', '\n']);
                var prefix = prefixEndIdx > 0 ? editLine.Substring(0, prefixEndIdx) : editLine;
                var matches = new List<CommitMessageTextBoxSuggestion>();
                if (prefix.Length >= 2)
                {
                    foreach (var t in _trailers)
                    {
                        if (t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            !editLine.StartsWith(t, StringComparison.Ordinal))
                            matches.Add(new(this, t, suggestionMatchStartIdx, prefix.Length));
                    }
                }

                if (matches.Count > 0)
                {
                    _suggestionMatchStartIdx = suggestionMatchStartIdx;
                    Suggestions = matches;
                    SelectedSuggestionIndex = 0;
                }
                else
                {
                    _suggestionMatchStartIdx = -1;
                    Suggestions = null;
                }
            }
        }

        protected override void OnLostFocus(RoutedEventArgs e)
        {
            base.OnLostFocus(e);
            Suggestions = null;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_suggestions != null)
            {
                if (e.Key == Key.Up)
                {
                    if (_selectedSuggestionIdx > 0)
                        SelectedSuggestionIndex = _selectedSuggestionIdx - 1;
                    else
                        SelectedSuggestionIndex = _suggestions.Count - 1;

                    e.Handled = true;
                }
                else if (e.Key == Key.Down)
                {
                    if (_selectedSuggestionIdx < _suggestions.Count - 1)
                        SelectedSuggestionIndex = _selectedSuggestionIdx + 1;
                    else
                        SelectedSuggestionIndex = 0;

                    e.Handled = true;
                }
                else if (e.Key == Key.Enter || e.Key == Key.Tab)
                {
                    var selected = _suggestions[_selectedSuggestionIdx];
                    selected.Use();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    Suggestions = null;
                    e.Handled = true;
                }
            }

            // `AcceptsTab` would insert a tab for `Shift+Tab` too, but that has to lead back to the subject.
            if (!e.Handled && e is not { Key: Key.Tab, KeyModifiers: KeyModifiers.Shift })
                base.OnKeyDown(e);
        }

        private void OnLayoutUpdated(object sender, EventArgs e)
        {
            if (_textPresenter == null || !IsEffectivelyVisible)
            {
                SuggestionPopupY = 0;
                Suggestions = null;
                return;
            }

            var requiredWidth = _scrollViewer?.Viewport.Width ?? (Bounds.Width - 10);
            if (Math.Abs(_textPresenter.Bounds.Width - requiredWidth) >= 0.01)
            {
                _textPresenter.Width = requiredWidth;
                return;
            }

            if (_suggestionMatchStartIdx >= 0)
            {
                var y = _textPresenter.TextLayout.HitTestTextPosition(_suggestionMatchStartIdx).Bottom - (_scrollViewer?.Offset.Y ?? 0);
                if (y < 0.05 || y > Bounds.Height - 0.05)
                {
                    _suggestionMatchStartIdx = -1;
                    SuggestionPopupY = 0;
                    Suggestions = null;
                }
                else
                {
                    SuggestionPopupY = y;
                }
            }
        }

        private readonly List<string> _trailers =
        [
            "Acked-by: ",
            "Assisted-by: ",
            "BREAKING CHANGE: ",
            "Co-authored-by: ",
            "Fixes: ",
            "Helped-by: ",
            "Issue: ",
            "Milestone: ",
            "on-behalf-of: @",
            "Reference-to: ",
            "Refs: ",
            "Reviewed-by: ",
            "See-also: ",
            "Signed-off-by: ",
        ];

        private TextPresenter _textPresenter = null;
        private ScrollViewer _scrollViewer = null;
        private int _suggestionMatchStartIdx = -1;
        private List<CommitMessageTextBoxSuggestion> _suggestions = null;
        private int _selectedSuggestionIdx = 0;
        private double _suggestionPopupY = 0;
    }

    public partial class CommitMessageToolBox : UserControl
    {
        public static readonly DirectProperty<CommitMessageToolBox, bool> ShowAdvancedOptionsProperty =
            AvaloniaProperty.RegisterDirect<CommitMessageToolBox, bool>(
                nameof(ShowAdvancedOptions),
                static o => o.ShowAdvancedOptions,
                static (o, v) => o.ShowAdvancedOptions = v);

        public bool ShowAdvancedOptions
        {
            get => _showAdvancedOptions;
            set => SetAndRaise(ShowAdvancedOptionsProperty, ref _showAdvancedOptions, value);
        }

        public static readonly DirectProperty<CommitMessageToolBox, string> CommitMessageProperty =
            AvaloniaProperty.RegisterDirect<CommitMessageToolBox, string>(
                nameof(CommitMessage),
                static o => o.CommitMessage,
                static (o, v) => o.CommitMessage = v);

        public string CommitMessage
        {
            get => _commitMessage;
            set
            {
                if (SetAndRaise(CommitMessageProperty, ref _commitMessage, value) && !_isSyncing)
                {
                    _isSyncing = true;
                    (Subject, Description) = Split(value ?? string.Empty);
                    _isSyncing = false;
                }
            }
        }

        public static readonly DirectProperty<CommitMessageToolBox, string> SubjectProperty =
            AvaloniaProperty.RegisterDirect<CommitMessageToolBox, string>(
                nameof(Subject),
                static o => o.Subject,
                static (o, v) => o.Subject = v);

        public string Subject
        {
            get => _subject;
            set
            {
                if (SetAndRaise(SubjectProperty, ref _subject, value))
                    UpdateCommitMessage();
            }
        }

        public static readonly DirectProperty<CommitMessageToolBox, string> DescriptionProperty =
            AvaloniaProperty.RegisterDirect<CommitMessageToolBox, string>(
                nameof(Description),
                static o => o.Description,
                static (o, v) => o.Description = v);

        public string Description
        {
            get => _description;
            set
            {
                if (SetAndRaise(DescriptionProperty, ref _description, value))
                    UpdateCommitMessage();
            }
        }

        public CommitMessageToolBox()
        {
            InitializeComponent();
        }

        /// <summary>
        ///     The first line is the subject. The blank line that follows it belongs to neither part.
        /// </summary>
        private static (string Subject, string Description) Split(string message)
        {
            var lines = message.ReplaceLineEndings("\n").Split('\n', 2);
            var description = lines.Length > 1 ? lines[1] : string.Empty;
            return (lines[0], description.StartsWith('\n') ? description.Substring(1) : description);
        }

        private void UpdateCommitMessage()
        {
            // Loading a message must not change it, only an edit does.
            if (_isSyncing)
                return;

            _isSyncing = true;
            CommitMessage = string.IsNullOrEmpty(_description) ? _subject : $"{_subject}\n\n{_description}";
            _isSyncing = false;
        }

        private void OnSubjectKeyDown(object sender, KeyEventArgs e)
        {
            if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
            {
                Editor.Focus();
                e.Handled = true;
            }
        }

        private async void OnPastingSubject(object sender, RoutedEventArgs e)
        {
            // A single-line `TextBox` drops everything after the first line.
            e.Handled = true;

            try
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard == null)
                    return;

                var text = (await clipboard.TryGetTextAsync())?.TrimStart('\r', '\n');
                if (string.IsNullOrEmpty(text))
                    return;

                var (subject, description) = Split(text);
                SubjectEditor.SelectedText = subject;

                description = description.TrimEnd();
                if (description.Length > 0)
                    Description = string.IsNullOrEmpty(_description) ? description : $"{description}\n{_description}";
            }
            catch
            {
                // Ignore exceptions
            }
        }

        private void OnSuggestionTapped(object sender, TappedEventArgs e)
        {
            if (sender is Control { DataContext: CommitMessageTextBoxSuggestion suggestion })
                suggestion.Use();

            e.Handled = true;
        }

        private async void OnOpenCommitMessagePicker(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && DataContext is ViewModels.WorkingCopy vm && _showAdvancedOptions)
            {
                var repo = vm.Repository;
                var foreground = this.FindResource("Brush.FG1") as IBrush;
                var menu = new ContextMenu() { MaxWidth = 480 };

                var gitTemplate = await new Commands.Config(repo.FullPath).GetAsync("commit.template");
                var templateCount = repo.Settings.CommitTemplates.Count;
                if (templateCount == 0 && string.IsNullOrEmpty(gitTemplate))
                {
                    menu.Items.Add(new MenuItem()
                    {
                        Header = App.Text("WorkingCopy.NoCommitTemplates"),
                        Icon = this.CreateMenuIcon("Icons.Code"),
                        IsEnabled = false
                    });
                }
                else
                {
                    for (int i = 0; i < templateCount; i++)
                    {
                        var icon = this.CreateMenuIcon("Icons.Code");
                        icon.Fill = foreground;

                        var template = repo.Settings.CommitTemplates[i];
                        var item = new MenuItem();
                        item.Header = App.Text("WorkingCopy.UseCommitTemplate", template.Name);
                        item.Icon = icon;
                        item.Click += (_, ev) =>
                        {
                            vm.ApplyCommitMessageTemplate(template);
                            ev.Handled = true;
                        };
                        menu.Items.Add(item);
                    }

                    if (!string.IsNullOrEmpty(gitTemplate))
                    {
                        if (!Path.IsPathRooted(gitTemplate))
                            gitTemplate = Native.OS.GetAbsPath(repo.FullPath, gitTemplate);

                        var friendlyName = gitTemplate;
                        if (!OperatingSystem.IsWindows())
                        {
                            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                            var prefixLen = home.EndsWith('/') ? home.Length - 1 : home.Length;
                            if (gitTemplate.StartsWith(home, StringComparison.Ordinal))
                                friendlyName = $"~{gitTemplate.AsSpan(prefixLen)}";
                        }

                        var icon = this.CreateMenuIcon("Icons.Code");
                        icon.Fill = foreground;

                        var gitTemplateItem = new MenuItem();
                        gitTemplateItem.Header = App.Text("WorkingCopy.UseCommitTemplate", friendlyName);
                        gitTemplateItem.Icon = icon;
                        gitTemplateItem.Click += (_, ev) =>
                        {
                            if (File.Exists(gitTemplate))
                                vm.CommitMessage = File.ReadAllText(gitTemplate);
                            ev.Handled = true;
                        };
                        menu.Items.Add(gitTemplateItem);
                    }
                }

                menu.Items.Add(new MenuItem() { Header = "-" });

                var historiesCount = repo.UIStates.RecentCommitMessages.Count;
                if (historiesCount == 0)
                {
                    menu.Items.Add(new MenuItem()
                    {
                        Header = App.Text("WorkingCopy.NoCommitHistories"),
                        Icon = this.CreateMenuIcon("Icons.Histories"),
                        IsEnabled = false
                    });
                }
                else
                {
                    for (int i = 0; i < historiesCount; i++)
                    {
                        var dup = repo.UIStates.RecentCommitMessages[i].Trim();
                        var header = new TextBlock()
                        {
                            Text = dup.ReplaceLineEndings(" "),
                            VerticalAlignment = VerticalAlignment.Center,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        };

                        var icon = this.CreateMenuIcon("Icons.Histories");
                        icon.Fill = foreground;

                        var item = new MenuItem();
                        item.Header = header;
                        item.Icon = icon;
                        item.Click += (_, ev) =>
                        {
                            vm.CommitMessage = dup;
                            ev.Handled = true;
                        };

                        menu.Items.Add(item);
                    }

                    menu.Items.Add(new MenuItem() { Header = "-" });

                    var clearIcon = this.CreateMenuIcon("Icons.Clear");
                    clearIcon.Fill = foreground;

                    var clearHistoryItem = new MenuItem();
                    clearHistoryItem.Header = App.Text("WorkingCopy.ClearCommitHistories");
                    clearHistoryItem.Icon = clearIcon;
                    clearHistoryItem.Click += async (_, ev) =>
                    {
                        await vm.ClearCommitMessageHistoryAsync();
                        ev.Handled = true;
                    };

                    menu.Items.Add(clearHistoryItem);
                }

                button.IsEnabled = false;
                menu.Placement = PlacementMode.TopEdgeAlignedLeft;
                menu.HorizontalOffset = -2;
                menu.VerticalOffset = 1;
                menu.Closed += (_, _) => button.IsEnabled = true;
                menu.Open(button);
            }

            e.Handled = true;
        }

        private void OnOpenOpenAIHelper(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.WorkingCopy vm && sender is Button button && _showAdvancedOptions)
            {
                var repo = vm.Repository;

                if (vm.Staged == null || vm.Staged.Count == 0)
                {
                    repo.SendNotification("No files added to commit!", true);
                    e.Handled = true;
                    return;
                }

                var services = repo.GetPreferredOpenAIServices();
                if (services.Count == 0)
                {
                    repo.SendNotification("Bad configuration for OpenAI", true);
                    e.Handled = true;
                    return;
                }

                if (services.Count == 1)
                {
                    DoOpenAIAssistant(repo, services[0], vm.Staged);
                    e.Handled = true;
                    return;
                }

                var menu = new ContextMenu();
                foreach (var service in services)
                {
                    var dup = service;
                    var item = new MenuItem();
                    item.Header = service.Name;
                    item.Click += (_, ev) =>
                    {
                        DoOpenAIAssistant(repo, dup, vm.Staged);
                        ev.Handled = true;
                    };

                    menu.Items.Add(item);
                }

                button.IsEnabled = false;
                menu.Placement = PlacementMode.TopEdgeAlignedLeft;
                menu.Closed += (_, _) => button.IsEnabled = true;
                menu.Open(button);
            }

            e.Handled = true;
        }

        private void OnOpenConventionalCommitHelper(object _, RoutedEventArgs e)
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            if (owner == null)
                return;

            var conventionalTypesOverride = owner switch
            {
                Launcher { DataContext: ViewModels.Launcher { ActivePage: { Data: ViewModels.Repository repo } } } => repo.Settings.ConventionalTypesOverride,
                RepositoryConfigure { DataContext: ViewModels.RepositoryConfigure config } => config.ConventionalTypesOverride,
                CommitMessageEditor editor => editor.ConventionalTypesOverride,
                _ => string.Empty
            };

            var vm = new ViewModels.ConventionalCommitMessageBuilder(conventionalTypesOverride, text => CommitMessage = text);
            var builder = new ConventionalCommitMessageBuilder() { DataContext = vm };
            builder.Show(owner);

            e.Handled = true;
        }

        private void OnOpenIssueLinks(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && DataContext is ViewModels.WorkingCopy vm && _showAdvancedOptions)
            {
                var message = vm.CommitMessage ?? string.Empty;
                var elems = new List<Models.InlineElement>();
                foreach (var tracker in vm.Repository.IssueTrackers)
                {
                    var collector = new Models.InlineElementCollector();
                    tracker.Matches(collector, message);
                    for (var i = 0; i < collector.Count; i++)
                        elems.Add(collector[i]);
                }
                elems.Sort((l, r) => l.Start.CompareTo(r.Start));

                var foreground = this.FindResource("Brush.FG1") as IBrush;
                var menu = new ContextMenu() { MaxWidth = 480, MaxHeight = 400 };
                var seen = new HashSet<string>();

                foreach (var elem in elems)
                {
                    if (elem.Type != Models.InlineElementType.Link)
                        continue;

                    var link = elem.Link;
                    if (!seen.Add(link))
                        continue;

                    var matched = message.Substring(elem.Start, elem.Length);

                    var open = new MenuItem();
                    open.Header = App.Text("IssueLinkCM.OpenInBrowser");
                    open.Icon = this.CreateMenuIcon("Icons.OpenWith");
                    open.Click += (_, ev) =>
                    {
                        Native.OS.OpenBrowser(link);
                        ev.Handled = true;
                    };

                    var copy = new MenuItem();
                    copy.Header = App.Text("IssueLinkCM.CopyLink");
                    copy.Icon = this.CreateMenuIcon("Icons.Copy");
                    copy.Click += async (_, ev) =>
                    {
                        await this.CopyTextAsync(link);
                        ev.Handled = true;
                    };

                    var icon = this.CreateMenuIcon("Icons.Issue");
                    icon.Fill = foreground;

                    var item = new MenuItem();
                    item.Header = new TextBlock()
                    {
                        Text = $"{matched}  →  {link}",
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    item.Icon = icon;
                    item.Items.Add(open);
                    item.Items.Add(copy);

                    menu.Items.Add(item);
                }

                if (menu.Items.Count == 0)
                {
                    menu.Items.Add(new MenuItem()
                    {
                        Header = App.Text("WorkingCopy.NoIssueLinksFound"),
                        Icon = this.CreateMenuIcon("Icons.Issue"),
                        IsEnabled = false
                    });
                }

                button.IsEnabled = false;
                menu.Placement = PlacementMode.TopEdgeAlignedLeft;
                menu.HorizontalOffset = -2;
                menu.VerticalOffset = 1;
                menu.Closed += (_, _) => button.IsEnabled = true;
                menu.Open(button);
            }

            e.Handled = true;
        }

        private void DoOpenAIAssistant(ViewModels.Repository repo, AI.Service service, List<Models.Change> changes)
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            if (owner == null)
                return;

            var assistant = new ViewModels.AIAssistant(repo, service, changes);
            var view = new AIAssistant() { DataContext = assistant };
            view.Show(owner);
        }

        private string _commitMessage = string.Empty;
        private string _subject = string.Empty;
        private string _description = string.Empty;
        private bool _isSyncing = false;
        private bool _showAdvancedOptions = false;
    }
}
