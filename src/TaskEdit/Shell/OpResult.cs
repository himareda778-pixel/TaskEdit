namespace TaskEdit.Shell
{
    /// <summary>What an API call returned, in a shape the UI and the log can both use.</summary>
    internal sealed class OpResult
    {
        public bool Ok { get; private set; }
        public string Note { get; private set; }

        private OpResult(bool ok, string note) { Ok = ok; Note = note; }

        public static OpResult Good(string note) { return new OpResult(true, note ?? ""); }
        public static OpResult Bad(string note) { return new OpResult(false, note ?? ""); }

        public override string ToString() { return (Ok ? "ok: " : "failed: ") + Note; }
    }
}
