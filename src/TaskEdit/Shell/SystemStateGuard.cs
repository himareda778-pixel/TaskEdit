using System;
using System.IO;
using Newtonsoft.Json;
using TaskEdit.Diagnostics;

namespace TaskEdit.Shell
{
    internal sealed class SessionJournal
    {
        public bool TaskbarHidden { get; set; }
        public bool AutoHideChanged { get; set; }
        public bool AutoHideWasOn { get; set; }
        public bool Clean { get; set; }
        public string StartedAt { get; set; }
        public string EndedAt { get; set; }
        public string Note { get; set; }
    }

    /// <summary>
    /// One record of everything this app changed outside its own folder, on disk, so it can be put back
    /// after a crash, a kill from Task Manager, an uninstall, or a `--restore` run. Restoring reads the
    /// real system state rather than trusting the file, and every restore is safe to run twice.
    /// </summary>
    internal static class SystemStateGuard
    {
        public static string JournalPath
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "session.json");
            }
        }

        private static SessionJournal _current;

        public static SessionJournal Current
        {
            get
            {
                if (_current == null) _current = new SessionJournal { StartedAt = DateTime.Now.ToString("s") };
                return _current;
            }
        }

        private static void Write(SessionJournal journal)
        {
            try
            {
                var tmp = JournalPath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(journal, Formatting.Indented));
                if (File.Exists(JournalPath)) File.Replace(tmp, JournalPath, null, true);
                else File.Move(tmp, JournalPath);
            }
            catch (Exception ex)
            {
                Log.Error("could not write the session journal", ex);
            }
        }

        private static SessionJournal Read()
        {
            try
            {
                if (!File.Exists(JournalPath)) return null;
                return JsonConvert.DeserializeObject<SessionJournal>(File.ReadAllText(JournalPath));
            }
            catch (Exception ex)
            {
                Log.Error("could not read the session journal", ex);
                return null;
            }
        }

        public static void NoteTaskbarHidden(bool hidden)
        {
            Current.TaskbarHidden = hidden;
            Current.Clean = false;
            Write(Current);
        }

        public static void NoteAutoHideChanged(bool changed, bool wasOn)
        {
            Current.AutoHideChanged = changed;
            Current.AutoHideWasOn = wasOn;
            Current.Clean = false;
            Write(Current);
        }

        /// <summary>Called at startup: if a previous run left the taskbar hidden, put it back before doing anything else.</summary>
        public static void BeginSession()
        {
            var previous = Read();
            if (previous != null && !previous.Clean)
            {
                Log.Warn("previous session did not finish cleanly (" + previous.Note + "), restoring first");
                RestoreNow("previous session did not finish");
            }
            _current = new SessionJournal { StartedAt = DateTime.Now.ToString("s"), Clean = false, Note = "running" };
            Write(_current);
        }

        public static void EndSessionClean()
        {
            Current.Clean = true;
            Current.EndedAt = DateTime.Now.ToString("s");
            Current.Note = "clean exit";
            Write(Current);
            try { File.Delete(JournalPath); } catch (Exception) { }
        }

        /// <summary>Puts the Windows taskbar back and forgets the journal. Safe to call at any time, twice.</summary>
        public static OpResult RestoreNow(string reason)
        {
            Log.Warn("restoring system state: " + reason);
            var journal = Read();
            var result = RealTaskbar.SetVisible(true);
            if (journal != null && journal.AutoHideChanged)
                RealTaskbar.SetAutoHide(journal.AutoHideWasOn);
            try { File.Delete(JournalPath); } catch (Exception) { }
            _current = null;
            return result;
        }

        /// <summary>True when the journal says a previous run still has something to put back.</summary>
        public static bool HasPendingRestore()
        {
            var j = Read();
            return j != null && !j.Clean;
        }
    }
}
