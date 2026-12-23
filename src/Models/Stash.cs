using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SourceGit.Models
{
    public partial class Stash
    {
        public string Name { get; set; } = "";
        public string SHA { get; set; } = "";
        public List<string> Parents { get; set; } = [];
        public ulong Time { get; set; } = 0;
        public string Message { get; set; } = "";
        public string Subject => Message.Split('\n', 2)[0].Trim();
        public string UntrackedParent => EmptyTreeHash.Guess(SHA);

        /// <summary>
        ///     Subject without the commit that is already linked in the history graph:
        ///     `WIP on main: 1570d77 feat: ...` -> `WIP on main` and `On main: my message` -> `my message`.
        /// </summary>
        public string ShortSubject
        {
            get
            {
                var subject = Subject;
                var wip = REG_WIP().Match(subject);
                return wip.Success ? wip.Groups[1].Value : REG_BRANCH().Replace(subject, string.Empty);
            }
        }

        [GeneratedRegex(@"^(WIP on (?:\(no branch\)|\S+)): [0-9a-f]{4,64}(?: |$)")]
        private static partial Regex REG_WIP();

        [GeneratedRegex(@"^On (?:\(no branch\)|\S+): ")]
        private static partial Regex REG_BRANCH();
    }
}
