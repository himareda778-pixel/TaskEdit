using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace TaskEdit.Setup
{
    /// <summary>The files the installer carries, extracted from its own resources.</summary>
    internal static class Payload
    {
        public const string Prefix = "payload/";

        public static List<string> Names()
        {
            var list = new List<string>();
            foreach (var name in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                if (name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                    list.Add(name.Substring(Prefix.Length));
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static byte[] Read(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Prefix + name))
            {
                if (stream == null) throw new FileNotFoundException("the installer does not carry " + name);
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        public static string Version
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); }
        }
    }
}
