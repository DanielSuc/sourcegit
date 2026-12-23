using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class Histories : ObservableObject
    {
        public bool IsLoading
        {
            get => _isLoading;
            set => SetProperty(ref _isLoading, value);
        }

        public bool IsSearchingCommits
        {
            get => _isSearchingCommits;
            set
            {
                if (value)
                    _repo.SelectedViewIndex = 0;
                else
                    _searchCommitContext.EndSearch();

                SetProperty(ref _isSearchingCommits, value);
            }
        }

        public SearchCommitContext SearchCommitContext
        {
            get => _searchCommitContext;
        }

        public bool EnableTopoOrder
        {
            get => _repo.UIStates.EnableTopoOrderInHistory;
            set
            {
                if (value != _repo.UIStates.EnableTopoOrderInHistory)
                {
                    _repo.UIStates.EnableTopoOrderInHistory = value;
                    _repo.RefreshCommits();
                }
            }
        }

        public bool CanToggleReflog
        {
            get => !_repo.UIStates.FocusOnCurrentBranch;
        }

        public bool IsAuthorColumnVisible
        {
            get => _repo.UIStates.IsAuthorColumnVisibleInHistory;
            set
            {
                if (_repo.UIStates.IsAuthorColumnVisibleInHistory != value)
                {
                    _repo.UIStates.IsAuthorColumnVisibleInHistory = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsSHAColumnVisible
        {
            get => _repo.UIStates.IsSHAColumnVisibleInHistory;
            set
            {
                if (_repo.UIStates.IsSHAColumnVisibleInHistory != value)
                {
                    _repo.UIStates.IsSHAColumnVisibleInHistory = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsAuthorTimeColumnVisible
        {
            get => _repo.UIStates.IsAuthorTimeColumnVisibleInHistory;
            set
            {
                if (_repo.UIStates.IsAuthorTimeColumnVisibleInHistory != value)
                {
                    _repo.UIStates.IsAuthorTimeColumnVisibleInHistory = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsCommitTimeColumnVisible
        {
            get => _repo.UIStates.IsCommitTimeColumnVisibleInHistory;
            set
            {
                if (_repo.UIStates.IsCommitTimeColumnVisibleInHistory != value)
                {
                    _repo.UIStates.IsCommitTimeColumnVisibleInHistory = value;
                    OnPropertyChanged();
                }
            }
        }

        public List<Models.Commit> Commits
        {
            get => _commits;
            set
            {
                _history = value;
                UpdateRows();
            }
        }

        public Models.CommitGraph Graph
        {
            get => _graph;
            set => SetProperty(ref _graph, value);
        }

        public Models.CommitGraphHighlighting GraphHighlighting
        {
            get => _repo.UIStates.GraphHighlighting;
            set
            {
                if (_repo.UIStates.GraphHighlighting != value)
                {
                    _repo.UIStates.GraphHighlighting = value;
                    GenerateGraph(_commits);
                }
            }
        }

        public List<Models.Commit> SelectedCommits
        {
            get => _selectedCommits;
            set
            {
                var oldCount = _selectedCommits.Count;
                if (value.Count > 0)
                    _nextSelectedSHA = null;
                if (SetProperty(ref _selectedCommits, value) && oldCount + value.Count > 0)
                    PostSelectedCommitsChanged();
            }
        }

        public object DetailContext
        {
            get => _detailContext;
            set
            {
                if (SetProperty(ref _detailContext, value))
                    OnPropertyChanged(nameof(IsOpenAsStandaloneVisible));
            }
        }

        public Models.Bisect Bisect
        {
            get => _bisect;
            private set => SetProperty(ref _bisect, value);
        }

        public Models.Branch CurrentBranch
        {
            get => _currentBranch;
            set => SetProperty(ref _currentBranch, value);
        }

        public bool HasSingleRemote
        {
            get => _hasSingleRemote;
            set => SetProperty(ref _hasSingleRemote, value);
        }

        public AvaloniaList<Models.IssueTracker> IssueTrackers
        {
            get => _repo.IssueTrackers;
        }

        public GridLength LeftArea
        {
            get => _leftArea;
            set => SetProperty(ref _leftArea, value);
        }

        public GridLength RightArea
        {
            get => _rightArea;
            set => SetProperty(ref _rightArea, value);
        }

        public GridLength TopArea
        {
            get => _topArea;
            set => SetProperty(ref _topArea, value);
        }

        public GridLength BottomArea
        {
            get => _isCollapseDetails ? new GridLength(28, GridUnitType.Pixel) : _bottomArea;
            set
            {
                if (!Preferences.Instance.UseTwoColumnsLayoutInHistories && !_isCollapseDetails)
                    SetProperty(ref _bottomArea, value);
            }
        }

        public double AuthorColumnWidth
        {
            get => _repo.UIStates.AuthorColumnWidth;
            set => _repo.UIStates.AuthorColumnWidth = value;
        }

        public bool IsOpenAsStandaloneVisible
        {
            get => DetailContext is CommitDetail or RevisionCompare;
        }

        public bool IsLocalChangesVisible
        {
            get => DetailContext is WorkingCopy && (Preferences.Instance.UseTwoColumnsLayoutInHistories || !_isCollapseDetails);
        }

        public bool IsCollapseDetails
        {
            get => _isCollapseDetails;
            set
            {
                if (!Preferences.Instance.UseTwoColumnsLayoutInHistories && SetProperty(ref _isCollapseDetails, value))
                {
                    OnPropertyChanged(nameof(TopArea));
                    OnPropertyChanged(nameof(BottomArea));
                }
            }
        }

        public Histories(Repository repo)
        {
            _repo = repo;
            _commitDetailSharedData = new CommitDetailSharedData();
            _searchCommitContext = new SearchCommitContext(repo.FullPath, this);
        }

        public void UpdateLocalChanges(int count)
        {
            if (_localChangesCount != count)
            {
                _localChangesCount = count;

                // Only the number has changed. Update the existing row in place to keep selection and scroll position.
                if (count > 0 && _commits.Count > 0 && _commits[0].IsLocalChanges)
                    _commits[0].Subject = App.Text("Histories.LocalChanges", count);
                else
                    UpdateRows();
            }

            // The row should be there by now. Do not jump to it when it appears some time later.
            if (_nextSelectedSHA == Models.Commit.LocalChangesSHA)
                _nextSelectedSHA = null;
        }

        public void UpdateStashes(List<Models.Stash> stashes)
        {
            var isChanged = _stashes.Count != stashes.Count;
            for (var i = 0; i < _stashes.Count && !isChanged; i++)
                isChanged = !_stashes[i].SHA.Equals(stashes[i].SHA, StringComparison.Ordinal);

            if (isChanged)
            {
                _stashes = stashes;
                UpdateRows();
            }

            if (_nextSelectedSHA != Models.Commit.LocalChangesSHA)
                _nextSelectedSHA = null;
        }

        /// <summary>
        ///     Changes have moved from one row to another one, which may not be there yet. If the old row is selected,
        ///     the selection moves with them.
        /// </summary>
        public void MoveSelection(string from, string to)
        {
            if (_selectedCommits.Count != 1 || !_selectedCommits[0].SHA.Equals(from, StringComparison.Ordinal))
                return;

            _nextSelectedSHA = to;
            SelectNextRow();
        }

        public void OpenLocalChanges()
        {
            _repo.SelectedViewIndex = 1;
        }

        public void OpenStash(Models.Stash stash)
        {
            var page = _repo.StashesPage;
            page.ClearSearchFilter();
            page.SelectedStash = page.Stashes.Find(x => x.SHA.Equals(stash.SHA, StringComparison.Ordinal));
            _repo.SelectedViewIndex = 2;
        }

        public bool HasShowFlag(Models.HistoryShowFlags flag)
        {
            return _repo.UIStates.HistoryShowFlags.HasFlag(flag);
        }

        public void ToggleShowFlag(Models.HistoryShowFlags flag)
        {
            if (HasShowFlag(flag))
                _repo.UIStates.HistoryShowFlags -= flag;
            else
                _repo.UIStates.HistoryShowFlags |= flag;
            _repo.RefreshCommits();
        }

        public Models.BisectState UpdateBisectInfo()
        {
            var test = Path.Combine(_repo.GitDir, "BISECT_START");
            if (!File.Exists(test))
            {
                Bisect = null;
                return Models.BisectState.None;
            }

            var head = new Commands.QueryRevisionByRefName(_repo.FullPath, "HEAD").GetResult();
            var info = new Models.Bisect();
            var markedHead = false;
            var dir = Path.Combine(_repo.GitDir, "refs", "bisect");
            if (Directory.Exists(dir))
            {
                var files = new DirectoryInfo(dir).GetFiles();
                foreach (var file in files)
                {
                    var sha = File.ReadAllText(file.FullName).Trim();
                    if (!markedHead)
                        markedHead = head.Equals(sha, StringComparison.Ordinal);

                    if (file.Name.StartsWith("bad"))
                        info.Bads.Add(sha);
                    else if (file.Name.StartsWith("good"))
                        info.Goods.Add(sha);
                    else if (file.Name.StartsWith("skip"))
                        info.Skipped.Add(sha);
                }
            }

            Bisect = info;

            if (info.Bads.Count == 0)
                return Models.BisectState.WaitingForFirstBad;

            if (markedHead)
                return Models.BisectState.WaitingForCheckoutAnother;

            if (info.Goods.Count == 0)
                return Models.BisectState.WaitingForFirstGood;

            return Models.BisectState.WaitingForMark;
        }

        public void NavigateTo(string commitSHA)
        {
            var commit = _commits.Find(x => x.SHA.StartsWith(commitSHA, StringComparison.Ordinal));
            if (commit != null)
            {
                SelectedCommits = [commit];
                return;
            }

            Task.Run(async () =>
            {
                var c = await new Commands.QuerySingleCommit(_repo.FullPath, commitSHA)
                    .GetResultAsync()
                    .ConfigureAwait(false);

                Dispatcher.UIThread.Post(() =>
                {
                    _ignoreSelectionChange = true;
                    SelectedCommits = [];

                    if (_detailContext is CommitDetail detail)
                    {
                        detail.Commit = c;
                    }
                    else
                    {
                        var commitDetail = new CommitDetail(_repo, _commitDetailSharedData);
                        commitDetail.Commit = c;
                        DetailContext = commitDetail;
                    }

                    _ignoreSelectionChange = false;
                });
            });
        }

        public async Task<Models.Commit> GetCommitAsync(string sha)
        {
            return await new Commands.QuerySingleCommit(_repo.FullPath, sha)
                .GetResultAsync()
                .ConfigureAwait(false);
        }

        public void CheckoutCommitDetached(Models.Commit c)
        {
            if (!c.IsCurrentHead && _repo.CanCreatePopup())
                _repo.ShowPopup(new CheckoutDetached(_repo, c));
        }

        public async Task<bool> CheckoutBranchByDecoratorAsync(Models.Decorator decorator)
        {
            if (decorator == null)
                return false;

            if (decorator.Type == Models.DecoratorType.CurrentBranchHead ||
                decorator.Type == Models.DecoratorType.CurrentCommitHead)
                return true;

            if (decorator.Type == Models.DecoratorType.LocalBranchHead)
            {
                var b = _repo.Branches.Find(x => x.Name == decorator.Name);
                if (b == null)
                    return false;

                await _repo.CheckoutBranchAsync(b);
                return true;
            }

            if (decorator.Type == Models.DecoratorType.RemoteBranchHead)
            {
                var rb = _repo.Branches.Find(x => x.FriendlyName == decorator.Name);
                if (rb == null)
                    return false;

                var lb = _repo.Branches.Find(x => x.IsLocal && x.Upstream == rb.FullName);
                if (lb == null || lb.Ahead.Count > 0)
                {
                    if (_repo.CanCreatePopup())
                        _repo.ShowPopup(new CreateBranch(_repo, rb));
                }
                else if (lb.Behind.Count > 0)
                {
                    if (_repo.CanCreatePopup())
                        _repo.ShowPopup(new CheckoutAndFastForward(_repo, lb, rb));
                }
                else if (!lb.IsCurrent)
                {
                    await _repo.CheckoutBranchAsync(lb);
                }

                return true;
            }

            return false;
        }

        public async Task CheckoutBranchByCommitAsync(Models.Commit commit)
        {
            if (commit.IsCurrentHead)
                return;

            Models.Branch firstRemoteBranch = null;
            foreach (var d in commit.Decorators)
            {
                if (d.Type == Models.DecoratorType.LocalBranchHead)
                {
                    var b = _repo.Branches.Find(x => x.Name == d.Name);
                    if (b == null)
                        continue;

                    await _repo.CheckoutBranchAsync(b);
                    return;
                }

                if (d.Type == Models.DecoratorType.RemoteBranchHead)
                {
                    var rb = _repo.Branches.Find(x => x.FriendlyName == d.Name);
                    if (rb == null)
                        continue;

                    var lb = _repo.Branches.Find(x => x.IsLocal && x.Upstream == rb.FullName);
                    if (lb != null && lb.Behind.Count > 0 && lb.Ahead.Count == 0)
                    {
                        if (_repo.CanCreatePopup())
                            _repo.ShowPopup(new CheckoutAndFastForward(_repo, lb, rb));
                        return;
                    }

                    firstRemoteBranch ??= rb;
                }
            }

            if (_repo.CanCreatePopup())
            {
                if (firstRemoteBranch != null)
                    _repo.ShowPopup(new CreateBranch(_repo, firstRemoteBranch));
                else if (!_repo.IsBare)
                    _repo.ShowPopup(new CheckoutDetached(_repo, commit));
            }
        }

        public async Task CherryPickAsync(Models.Commit commit)
        {
            if (_repo.CanCreatePopup())
            {
                if (commit.Parents.Count <= 1)
                {
                    _repo.ShowPopup(new CherryPick(_repo, [commit]));
                }
                else
                {
                    var parents = new List<Models.Commit>();
                    foreach (var sha in commit.Parents)
                    {
                        var parent = _commits.Find(x => x.SHA.Equals(sha, StringComparison.Ordinal));
                        if (parent == null)
                            parent = await new Commands.QuerySingleCommit(_repo.FullPath, sha).GetResultAsync();

                        if (parent != null)
                            parents.Add(parent);
                    }

                    _repo.ShowPopup(new CherryPick(_repo, commit, parents));
                }
            }
        }

        public async Task<string> GetCommitFullMessageAsync(Models.Commit commit)
        {
            return await new Commands.QueryCommitFullMessage(_repo.FullPath, commit.SHA)
                .GetResultAsync()
                .ConfigureAwait(false);
        }

        public async Task<Models.Commit> CompareWithHeadAsync(Models.Commit commit)
        {
            var head = _commits.Find(x => x.IsCurrentHead);
            if (head == null)
            {
                _searchCommitContext.Selected = null;
                head = await new Commands.QuerySingleCommit(_repo.FullPath, "HEAD").GetResultAsync();
                if (head != null)
                    DetailContext = new RevisionCompare(_repo, commit, head);

                return null;
            }

            return head;
        }

        public void CompareWithWorktree(Models.Commit commit)
        {
            DetailContext = new RevisionCompare(_repo, commit, null);
        }

        private void UpdateRows()
        {
            var rows = WithLocalChanges(WithStashes(_history));
            GenerateGraph(rows);
            if (SetProperty(ref _commits, rows, nameof(Commits)))
                PostCommitsChanged();
        }

        /// <summary>
        ///     Returns the given commits with a virtual row for uncommitted changes (if there are any) on the top.
        /// </summary>
        private List<Models.Commit> WithLocalChanges(List<Models.Commit> commits)
        {
            if (commits.Count == 0 || _localChangesCount == 0)
                return commits;

            var row = new Models.Commit()
            {
                SHA = Models.Commit.LocalChangesSHA,
                Subject = App.Text("Histories.LocalChanges", _localChangesCount),
                IsMerged = true,
                IsVirtual = true,
            };

            // HEAD may be missing when the history is filtered.
            var head = commits.Find(x => x.IsCurrentHead);
            if (head != null)
                row.Parents.Add(head.SHA);

            var result = new List<Models.Commit>(commits.Count + 1) { row };
            result.AddRange(commits);
            return result;
        }

        /// <summary>
        ///     Returns the given commits with a virtual row for every stash, placed by time but always above the commit it was made on.
        ///     That commit is missing when it was amended or rebased, or when the history is filtered. The stash has no line then.
        /// </summary>
        private List<Models.Commit> WithStashes(List<Models.Commit> commits)
        {
            if (commits.Count == 0 || _stashes.Count == 0)
                return commits;

            var indices = new Dictionary<string, int>();
            for (var i = 0; i < commits.Count; i++)
                indices[commits[i].SHA] = i;

            var listed = new Dictionary<int, Models.Commit>();
            var added = new Dictionary<int, List<Models.Commit>>();
            foreach (var stash in _stashes)
            {
                // With `--reflog`, or when a branch points to it, the stash is already there.
                if (indices.TryGetValue(stash.SHA, out var index))
                {
                    listed[index] = CreateStashRow(stash, commits[index]);
                    continue;
                }

                var row = CreateStashRow(stash, null);
                var hasParent = stash.Parents.Count > 0 && indices.TryGetValue(stash.Parents[0], out index);
                if (hasParent)
                    row.Parents.Add(stash.Parents[0]);
                else
                    index = commits.Count;

                row.IsMerged = !hasParent || commits[index].IsMerged;

                if (!hasParent || !_repo.UIStates.EnableTopoOrderInHistory)
                    index = commits.FindIndex(0, index, x => x.CommitterTime <= stash.Time) is var older and >= 0 ? older : index;

                if (added.TryGetValue(index, out var rows))
                    rows.Add(row);
                else
                    added.Add(index, [row]);
            }

            var result = new List<Models.Commit>(commits.Count + _stashes.Count);
            for (var i = 0; i < commits.Count; i++)
            {
                if (added.TryGetValue(i, out var rows))
                    result.AddRange(rows);

                result.Add(listed.TryGetValue(i, out var row) ? row : commits[i]);
            }

            if (added.TryGetValue(commits.Count, out var oldest))
                result.AddRange(oldest);

            return result;
        }

        private static Models.Commit CreateStashRow(Models.Stash stash, Models.Commit listed)
        {
            var row = new Models.Commit()
            {
                SHA = stash.SHA,
                Subject = stash.ShortSubject,
                Stash = stash,
                Decorators = [new() { Type = Models.DecoratorType.Stash, Name = "stash" }],
            };

            if (listed == null)
            {
                row.IsVirtual = true;
                row.AuthorTime = stash.Time;
                row.CommitterTime = stash.Time;
            }
            else
            {
                row.IsMerged = listed.IsMerged;
                row.Parents.AddRange(listed.Parents);
                row.Decorators.AddRange(listed.Decorators);
                row.Author = listed.Author;
                row.AuthorTime = listed.AuthorTime;
                row.Committer = listed.Committer;
                row.CommitterTime = listed.CommitterTime;
            }

            return row;
        }

        private bool SelectNextRow()
        {
            if (_nextSelectedSHA == null || _commits.Find(x => x.SHA.Equals(_nextSelectedSHA, StringComparison.Ordinal)) is not { } row)
                return false;

            SelectedCommits = [row];
            return true;
        }

        private void PostCommitsChanged()
        {
            if (SelectNextRow() || _selectedCommits.Count == 0)
                return;

            if (_commits.Count == 0 || _selectedCommits.Count > 20)
            {
                SelectedCommits = [];
                return;
            }

            var set = new HashSet<string>();
            foreach (var c in _selectedCommits)
                set.Add(c.SHA);

            var selected = new List<Models.Commit>();
            foreach (var c in _commits)
            {
                if (set.Contains(c.SHA))
                {
                    selected.Add(c);
                    set.Remove(c.SHA);
                    if (set.Count == 0)
                        break;
                }
            }

            SelectedCommits = selected;
        }

        private void PostSelectedCommitsChanged()
        {
            if (_ignoreSelectionChange)
                return;

            if (_selectedCommits.Count == 0)
            {
                _searchCommitContext.Selected = null;
                DetailContext = Models.Null.Instance;
            }
            else if (_selectedCommits.Count == 1 && _selectedCommits[0].IsLocalChanges)
            {
                _searchCommitContext.Selected = null;
                DetailContext = _repo.WorkingCopy;
            }
            else if (_selectedCommits.Count == 2 && _selectedCommits.Exists(x => x.IsLocalChanges))
            {
                _searchCommitContext.Selected = null;
                CompareWithWorktree(_selectedCommits.Find(x => !x.IsLocalChanges));
            }
            else if (_selectedCommits.Count == 1 && _selectedCommits[0].IsStash)
            {
                _searchCommitContext.Selected = null;

                if (_detailContext is StashesPage page)
                    page.SelectedStash = _selectedCommits[0].Stash;
                else
                    DetailContext = new StashesPage(_repo) { SelectedStash = _selectedCommits[0].Stash };
            }
            else if (_selectedCommits.Count == 1)
            {
                var c = _selectedCommits[0];
                if (_isSearchingCommits)
                {
                    if (_searchCommitContext.Selected == null || !_searchCommitContext.Selected.SHA.Equals(c.SHA, StringComparison.Ordinal))
                        _searchCommitContext.Selected = _searchCommitContext.Results?.Find(x => x.SHA.Equals(c.SHA, StringComparison.Ordinal));
                }

                if (_detailContext is CommitDetail detail)
                    detail.Commit = c;
                else
                    DetailContext = new CommitDetail(_repo, _commitDetailSharedData) { Commit = c };
            }
            else if (_selectedCommits.Count == 2)
            {
                _searchCommitContext.Selected = null;

                if (_detailContext is RevisionCompare compare)
                    compare.SetTargets(_selectedCommits[1], _selectedCommits[0]);
                else
                    DetailContext = new RevisionCompare(_repo, _selectedCommits[1], _selectedCommits[0]);
            }
            else
            {
                _searchCommitContext.Selected = null;
                DetailContext = new Models.Count(_selectedCommits.Count);
            }

            if (_repo.UIStates.GraphHighlighting >= Models.CommitGraphHighlighting.SelectedCommitsOnly)
                GenerateGraph(_commits);
        }

        private void GenerateGraph(List<Models.Commit> commits)
        {
            var firstParentOnly = _repo.UIStates.HistoryShowFlags.HasFlag(Models.HistoryShowFlags.FirstParentOnly);
            var highlighting = _repo.UIStates.GraphHighlighting;
            var extraHeads = new HashSet<string>();

            if (highlighting >= Models.CommitGraphHighlighting.SelectedCommitsOnly)
            {
                foreach (var c in _selectedCommits)
                    extraHeads.Add(c.SHA);
            }

            Graph = Models.CommitGraph.Generate(commits, firstParentOnly, highlighting, extraHeads);
        }

        private Repository _repo = null;
        private Models.Branch _currentBranch = null;
        private bool _hasSingleRemote = false;
        private CommitDetailSharedData _commitDetailSharedData = null;
        private bool _isLoading = true;
        private List<Models.Commit> _history = [];
        private List<Models.Commit> _commits = [];
        private List<Models.Stash> _stashes = [];
        private int _localChangesCount = 0;
        private Models.CommitGraph _graph = null;
        private List<Models.Commit> _selectedCommits = [];
        private string _nextSelectedSHA = null;
        private Models.Bisect _bisect = null;
        private object _detailContext = Models.Null.Instance;
        private bool _ignoreSelectionChange = false;

        private bool _isSearchingCommits = false;
        private SearchCommitContext _searchCommitContext = null;

        private GridLength _leftArea = new(1, GridUnitType.Star);
        private GridLength _rightArea = new(1, GridUnitType.Star);
        private GridLength _topArea = new(1, GridUnitType.Star);
        private GridLength _bottomArea = new(1, GridUnitType.Star);
        private bool _isCollapseDetails = false;
    }
}
