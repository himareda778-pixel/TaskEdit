using System;
using System.IO;
using System.Text;

namespace TaskEdit.Diagnostics
{
    /// <summary>Rolling text log. Every API call that changes something writes a line here.</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static string _path;

        public static string Directory
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit", "logs");
                System.IO.Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string FilePath
        {
            get
            {
                if (_path == null) _path = Path.Combine(Directory, "taskedit.log");
                return _path;
            }
        }

        public static string LastLine { get; private set; }

        public static void Info(string message) => Write("INFO ", message);
        public static void Warn(string message) => Write("WARN ", message);
        public static void Error(string message) => Write("ERROR", message);

        public static void Error(string message, Exception ex)
            => Write("ERROR", message + " :: " + (ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace));

        private static void Write(string level, string message)
        {
            try
            {
                lock (Gate)
                {
                    Roll();
                    var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + level + " " + message + Environment.NewLine;
                    File.AppendAllText(FilePath, line, Encoding.UTF8);
                    LastLine = message;
                }
            }
            catch (Exception)
            {
                // a log that throws is worse than a missing line
            }
        }

        private static void Roll()
        {
            try
            {
                var f = new FileInfo(FilePath);
                if (!f.Exists || f.Length < 1024 * 1024) return;
                var old = Path.Combine(Directory, "taskedit.old.log");
                if (File.Exists(old)) File.Delete(old);
                File.Move(FilePath, old);
            }
            catch (Exception) { }
        }
    }
}
