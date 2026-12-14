using System;
using System.Collections.Generic;
using System.IO;
using TaskEdit.Diagnostics;

namespace TaskEdit.Shell
{
    internal sealed class PinnedApp
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public override string ToString() { return Name + " (" + Path + ")"; }
    }

    /// <summary>
    /// Pinned apps come from two places: the shortcuts Windows itself keeps in the TaskBar pinned folder
    /// (so the apps he already pinned are simply there), and the app's own pinned list, which he can add to.
    /// </summary>
    internal static class PinnedApps
    {
        public static string WindowsPinnedFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        }

        public static List<PinnedApp> Load(IEnumerable<string> extra)
        {
            var result = new List<PinnedApp>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var folder = WindowsPinnedFolder();
                if (Directory.Exists(folder))
                {
                    var files = Directory.GetFiles(folder, "*.lnk");
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (var f in files)
                    {
                        var name = Path.GetFileNameWithoutExtension(f);
                        if (seen.Add(f)) result.Add(new PinnedApp { Path = f, Name = name });
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("could not read the Windows pinned folder: " + ex.Message);
            }

            if (extra != null)
            {
                foreach (var p in extra)
                {
                    if (string.IsNullOrWhiteSpace(p)) continue;
                    if (!seen.Add(p)) continue;
                    result.Add(new PinnedApp { Path = p, Name = Path.GetFileNameWithoutExtension(p) });
                }
            }
            return result;
        }
    }
}
