using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class StashChanges : Popup
    {
        public string Message
        {
            get;
            set;
        }

        public bool HasSelectedFiles
        {
            get => _changes != null;
        }

        public bool IncludeUntracked
        {
            get => _repo.UIStates.IncludeUntrackedWhenStash;
            set => _repo.UIStates.IncludeUntrackedWhenStash = value;
        }

        public bool OnlyStaged
        {
            get => _repo.UIStates.OnlyStagedWhenStash;
            set
            {
                if (_repo.UIStates.OnlyStagedWhenStash != value)
                {
                    _repo.UIStates.OnlyStagedWhenStash = value;
                    OnPropertyChanged();
                }
            }
        }

        public int ChangesAfterStashing
        {
            get => _repo.UIStates.ChangesAfterStashing;
            set => _repo.UIStates.ChangesAfterStashing = value;
        }

        public StashChanges(Repository repo, List<Models.Change> selectedChanges)
        {
            _repo = repo;
            _changes = selectedChanges;
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = "Stash changes ...";

            var log = _repo.CreateLog("Stash Local Changes");
            Use(log);

            var mode = (DealWithChangesAfterStashing)ChangesAfterStashing;
            var keepIndex = mode == DealWithChangesAfterStashing.KeepIndex;
            var isEverything = _changes == null ? !OnlyStaged : _changes.Count == _repo.LocalChangesCount;
            var last = await new Commands.Stash(_repo.FullPath).QueryLastAsync();
            bool succ;

            if (_changes == null)
            {
                if (OnlyStaged)
                {
                    if (Native.OS.GitVersion >= Models.GitVersions.STASH_PUSH_ONLY_STAGED)
                    {
                        succ = await new Commands.Stash(_repo.FullPath)
                            .Use(log)
                            .PushOnlyStagedAsync(Message, keepIndex);
                    }
                    else
                    {
                        var all = await new Commands.QueryLocalChanges(_repo.FullPath, false)
                            .Use(log)
                            .GetResultAsync();

                        var staged = new List<Models.Change>();
                        foreach (var c in all)
                        {
                            if (c.Index != Models.ChangeState.None && c.Index != Models.ChangeState.Untracked)
                                staged.Add(c);
                        }

                        succ = await StashWithChangesAsync(staged, keepIndex, log);
                    }
                }
                else
                {
                    succ = await new Commands.Stash(_repo.FullPath)
                        .Use(log)
                        .PushAsync(Message, IncludeUntracked, keepIndex);
                }
            }
            else
            {
                succ = await StashWithChangesAsync(_changes, keepIndex, log);
            }

            if (mode == DealWithChangesAfterStashing.KeepAll && succ)
            {
                var rs = await new Commands.Stash(_repo.FullPath)
                    .Use(log)
                    .RestoreAsync("stash@{0}", false);

                succ = rs.IsSuccess;
                if (!succ)
                    _repo.SendNotification(rs.StdErr, true);
            }

            if (mode == DealWithChangesAfterStashing.Discard && isEverything)
            {
                var created = await new Commands.Stash(_repo.FullPath).QueryLastAsync();
                if (created != last)
                    _repo.Histories.MoveSelection(Models.Commit.LocalChangesSHA, created);
            }

            log.Complete();
            _repo.MarkWorkingCopyDirtyManually();
            _repo.MarkStashesDirtyManually();
            return succ;
        }

        private async Task<bool> StashWithChangesAsync(List<Models.Change> changes, bool keepIndex, CommandLog log)
        {
            if (changes.Count == 0)
                return true;

            return await new Commands.Stash(_repo.FullPath)
                .Use(log)
                .PushFilesAsync(Message, changes, keepIndex, _repo.GitDir);
        }

        private enum DealWithChangesAfterStashing
        {
            Discard = 0,
            KeepIndex,
            KeepAll,
        }

        private readonly Repository _repo = null;
        private readonly List<Models.Change> _changes = null;
    }
}
