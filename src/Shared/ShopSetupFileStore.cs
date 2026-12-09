using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The shop setup file (*.dcsetup): a JSON settings file as a store (split out of ShopSetupFile.cs; see the notes at
// the top of that file). Compiled into the add-on and DeepCarveSetup.exe, as ShopSetupFile.cs is.

namespace DeepCarve.Shared
{
    /// <summary>
    /// A JSON settings file as a store: the names of its top level (or of one object inside it, e.g. "Settings" of
    /// time.json), optionally only the names given. Every other part of the file is kept as it is. A file that is there
    /// but can't be read is never written over.
    /// </summary>
    public sealed class ShopSetupFileStore : IShopSetupStore
    {
        private readonly string _path, _inside, _mutex;
        private readonly HashSet<string> _only;

        public ShopSetupFileStore(string path, string inside, IEnumerable<string> only, string mutexName)
        {
            _path = path; _inside = inside; _mutex = mutexName;
            _only = only == null ? null : new HashSet<string>(only, StringComparer.Ordinal);
        }

        public string FilePath => _path;

        public IEnumerable<string> Names()
        {
            var o = Part(Load(), false);
            return o == null ? new List<string>() : o.Properties().Select(p => p.Name).Where(Allowed).ToList();
        }

        public JToken Get(string name)
        {
            if (!Allowed(name)) return null;
            var v = Part(Load(), false)?[name];
            return v == null || v.Type == JTokenType.Null ? null : v.DeepClone();
        }

        public void Apply(IList<KeyValuePair<string, JToken>> changes)
        {
            if (changes == null || changes.Count == 0) return;
            Gate(() =>
            {
                var root = Load() ?? new JObject();
                var o = Part(root, true);
                foreach (var c in changes)
                {
                    if (!Allowed(c.Key)) continue;
                    if (c.Value == null || c.Value.Type == JTokenType.Null) o.Remove(c.Key); else o[c.Key] = c.Value.DeepClone();
                }
                ShopSetupFile.WriteText(_path, root.ToString(Formatting.Indented));
            });
        }

        private bool Allowed(string name) => !string.IsNullOrEmpty(name) && (_only == null || _only.Contains(name));

        private JObject Part(JObject root, bool create)
        {
            if (root == null) return null;
            if (_inside == null) return root;
            if (root[_inside] is JObject o) return o;
            if (!create) return null;
            o = new JObject();
            root[_inside] = o;
            return o;
        }

        private JObject Load()
        {
            if (!File.Exists(_path)) return null;
            string text;
            try { text = File.ReadAllText(_path); }
            catch (Exception ex) { throw new IOException(System.IO.Path.GetFileName(_path) + " can't be read: " + ex.Message, ex); }
            if (string.IsNullOrWhiteSpace(text)) return null;
            try { return ShopSetupFile.ParseJson(text) as JObject ?? throw new JsonReaderException("not a JSON object"); }
            catch (JsonException ex) { throw new IOException(System.IO.Path.GetFileName(_path) + " can't be read, so it was not changed: " + ex.Message, ex); }
        }

        private void Gate(Action work)
        {
            if (_mutex == null) { work(); return; }
            using (var m = new Mutex(false, _mutex))
            {
                bool held = false;
                try
                {
                    try { held = m.WaitOne(TimeSpan.FromSeconds(5)); } catch (AbandonedMutexException) { held = true; }
                    if (!held) throw new IOException("The design time file is in use. Close CorelDRAW and try again.");
                    work();
                }
                finally { if (held) m.ReleaseMutex(); }
            }
        }
    }
}
