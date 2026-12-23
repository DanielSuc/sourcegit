using System.Collections.Generic;

namespace SourceGit.Models
{
    public class DealWithChangesAfterStashing(string label, string desc)
    {
        public string Label { get; set; } = label;
        public string Desc { get; set; } = desc;

        public static readonly List<DealWithChangesAfterStashing> Supported = [
            new ("Move to Stash", "Changes will be only in the stash"),
            new ("Keep Staged", "Staged changes also stay in your files"),
            new ("Keep All", "Changes also stay in your files"),
        ];
    }
}
