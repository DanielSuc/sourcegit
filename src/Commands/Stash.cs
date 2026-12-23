using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class Stash : Command
    {
        public Stash(string repo)
        {
            WorkingDirectory = repo;
            Context = repo;
        }

        public async Task<bool> PushAsync(string message, bool includeUntracked = true, bool keepIndex = false)
        {
            var builder = new StringBuilder();
            builder.Append("stash push ");
            if (includeUntracked)
                builder.Append("--include-untracked ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        /// <summary>
        ///     Stash both staged and unstaged changes of the given files, and nothing else.
        /// </summary>
        public async Task<bool> PushFilesAsync(string message, List<Models.Change> changes, bool keepIndex, string gitDir)
        {
            // Names are not patterns. Without `:(literal)`, `x[1].txt` would also take `x1.txt`.
            var names = changes.ConvertAll(x => $":(literal){x.Path}");

            if (Native.OS.GitVersion < Models.GitVersions.STASH_PUSH_WITH_PATHSPECFILE)
            {
                for (var i = 0; i < names.Count; i += 32)
                {
                    if (!await PushAsync(message, names.GetRange(i, Math.Min(32, names.Count - i)), keepIndex).ConfigureAwait(false))
                        return false;
                }

                return true;
            }

            // There is no index in a repository without commits. Git refuses to stash there and says why.
            var index = Path.Combine(gitDir, "index");
            if (keepIndex || !File.Exists(index) || !await HasStagedChangesAsync().ConfigureAwait(false))
                return await WithPathspecFileAsync(names, x => PushAsync(message, x, keepIndex)).ConfigureAwait(false);

            // Git puts all staged files into the stash, not only the given ones, and it cannot stash files that are deleted
            // or renamed in the index. So let it work with a copy of the index, where only the given files are staged.
            var staged = new List<string>();
            var others = new List<string>() { ":/" };
            foreach (var c in changes)
            {
                if (c.Index is Models.ChangeState.None or Models.ChangeState.Untracked)
                    continue;

                staged.Add($":(literal){c.Path}");
                if (c.Index != Models.ChangeState.Deleted)
                    others.Add($":(exclude,literal){c.Path}");

                if (c.Index == Models.ChangeState.Renamed)
                {
                    names.Add($":(literal){c.OriginalPath}");
                    staged.Add($":(literal){c.OriginalPath}");
                }
            }

            var copy = Path.GetTempFileName();
            File.Copy(index, copy, true);

            var last = await QueryLastAsync().ConfigureAwait(false);
            IndexFile = copy;
            var succ = await WithPathspecFileAsync(others, x => ResetAsync(x, copy)).ConfigureAwait(false) &&
                await WithPathspecFileAsync(names, x => PushAsync(message, x, false)).ConfigureAwait(false);
            IndexFile = string.Empty;
            File.Delete(copy);

            // The files are in the stash now. The index of the repository does not know about it yet.
            if (succ && staged.Count > 0 && await QueryLastAsync().ConfigureAwait(false) != last)
                succ = await WithPathspecFileAsync(staged, x => ResetAsync(x, string.Empty)).ConfigureAwait(false);

            return succ;
        }

        private async Task<bool> PushAsync(string message, List<string> pathspecs, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("stash push --include-untracked ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted()).Append(' ');

            builder.Append("-- ");
            foreach (var pathspec in pathspecs)
                builder.Append(pathspec.Quoted()).Append(' ');

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        private async Task<bool> PushAsync(string message, string pathspecFromFile, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("stash push --include-untracked --pathspec-from-file=").Append(pathspecFromFile.Quoted()).Append(" ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PushOnlyStagedAsync(string message, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("stash push --staged ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());
            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> ApplyAsync(string name, bool restoreIndex)
        {
            var opts = restoreIndex ? "--index" : string.Empty;
            Args = $"stash apply -q {opts} {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> CheckoutBranchAsync(string name, string branch)
        {
            Args = $"stash branch {branch.Quoted()} {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PopAsync(string name)
        {
            Args = $"stash pop -q --index {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        /// <summary>
        ///     Pop or apply a stash with its staged changes, or without them if they do not fit. Conflicts are left in the files.
        /// </summary>
        public async Task<Result> RestoreAsync(string name, bool drop)
        {
            var command = drop ? "stash pop -q" : "stash apply -q";

            // With `--index`, git unstages other files even if it gives up later. So use it only when nothing is staged.
            if (!await HasStagedChangesAsync().ConfigureAwait(false))
            {
                Args = $"{command} --index {name.Quoted()}";
                var rs = await ReadToEndWithLogAsync().ConfigureAwait(false);

                // "Conflicts in index. Try without --index." Nothing has been changed in this case.
                if (rs.IsSuccess || !rs.StdErr.Contains("--index", StringComparison.Ordinal))
                    return rs;
            }

            Args = $"{command} {name.Quoted()}";
            return await ReadToEndWithLogAsync().ConfigureAwait(false);
        }

        /// <summary>
        ///     Get SHA of the newest stash, or null if there is not any.
        /// </summary>
        public async Task<string> QueryLastAsync()
        {
            return await new QueryRevisionByRefName(WorkingDirectory, "refs/stash").GetResultAsync().ConfigureAwait(false);
        }

        public async Task<bool> DropAsync(string name)
        {
            Args = $"stash drop -q {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> ClearAsync()
        {
            Args = "stash clear";
            return await ExecAsync().ConfigureAwait(false);
        }

        private async Task<bool> HasStagedChangesAsync()
        {
            Args = "diff-index --cached --quiet HEAD";
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            return !rs.IsSuccess;
        }

        private async Task<bool> ResetAsync(string pathspecFile, string indexFile)
        {
            return await new Reset(WorkingDirectory, pathspecFile) { IndexFile = indexFile, Log = Log }
                .ExecAsync()
                .ConfigureAwait(false);
        }

        private async Task<Result> ReadToEndWithLogAsync()
        {
            Log?.AppendLine($"$ git {Args}\n");
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            Log?.AppendLine($"{rs.StdOut}{rs.StdErr}");
            return rs;
        }

        private static async Task<bool> WithPathspecFileAsync(List<string> pathspecs, Func<string, Task<bool>> action)
        {
            var file = Path.GetTempFileName();
            await File.WriteAllLinesAsync(file, pathspecs).ConfigureAwait(false);
            var succ = await action(file).ConfigureAwait(false);
            File.Delete(file);
            return succ;
        }
    }
}
