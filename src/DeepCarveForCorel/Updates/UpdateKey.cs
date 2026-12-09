using System;
using System.IO;
using System.Text;

namespace DeepCarve.Corel.Updates
{
    /// <summary>
    /// The read-only key for the private releases repo (owner, 2026-12-09: "Can we set up a password for it? I do not want
    /// to make it public"). The owner makes it on GitHub and saves it in tools\update-key.txt (never in git);
    /// tools\make-update-key.ps1 turns it into obj\update.key ("DCK1" and the key's UTF-8 bytes XORed with <see cref="Pad"/>),
    /// which the build embeds as the resource "DeepCarve.update.key". A copy built without it has no key: updates are off.
    ///
    /// Honest limit (docs\Updates.md): this only keeps the key from being read as plain text. Anyone with the add-on can
    /// get it out and download the installers with it; it cannot read the code repo or change anything.
    /// The key is never written to the log, a page message or an error.
    /// </summary>
    internal static class UpdateKey
    {
        public const string ResourceName = "DeepCarve.update.key";
        private static readonly byte[] Magic = { (byte)'D', (byte)'C', (byte)'K', (byte)'1' };

        /// <summary>The same 32 bytes as $pad in tools\make-update-key.ps1 (change both together).</summary>
        private static readonly byte[] Pad =
        {
            0xB4, 0x7A, 0x4F, 0x3D, 0x7A, 0xA8, 0x34, 0xEE, 0x7E, 0xF6, 0x99, 0x9E, 0x3D, 0xD7, 0xBA, 0x07,
            0xAF, 0xA6, 0x8B, 0x60, 0xD9, 0xF2, 0xEA, 0xD7, 0xF6, 0x32, 0x54, 0xEA, 0x67, 0xF8, 0xE6, 0x9D
        };

        private static bool _read;
        private static string _key;

        /// <summary>The key built into this copy, or null (none built in, or not readable).</summary>
        public static string Read()
        {
            if (_read) return _key;
            try
            {
                using (var s = typeof(UpdateKey).Assembly.GetManifestResourceStream(ResourceName))
                {
                    if (s != null)
                    {
                        using (var ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            _key = Decode(ms.ToArray());
                        }
                    }
                }
            }
            catch (Exception) { _key = null; }
            _read = true;
            return _key;
        }

        /// <summary>"DCK1" + XORed bytes -> the key; null for a bad magic or an empty key.</summary>
        internal static string Decode(byte[] data)
        {
            if (data == null || data.Length <= Magic.Length) return null;
            for (int i = 0; i < Magic.Length; i++) if (data[i] != Magic[i]) return null;
            var plain = new byte[data.Length - Magic.Length];
            for (int i = 0; i < plain.Length; i++) plain[i] = (byte)(data[i + Magic.Length] ^ Pad[i % Pad.Length]);
            string key;
            try { key = new UTF8Encoding(false, true).GetString(plain).Trim(); }
            catch (Exception) { return null; }
            // one line of plain characters, as GitHub's keys are
            if (key.Length == 0) return null;
            foreach (var c in key) if (c <= ' ' || c > '~') return null;
            return key;
        }

        /// <summary>The key -> "DCK1" + XORed bytes (what tools\make-update-key.ps1 writes; used by the self-test).</summary>
        internal static byte[] Encode(string key)
        {
            var plain = Encoding.UTF8.GetBytes((key ?? "").Trim());
            var data = new byte[Magic.Length + plain.Length];
            Array.Copy(Magic, data, Magic.Length);
            for (int i = 0; i < plain.Length; i++) data[i + Magic.Length] = (byte)(plain[i] ^ Pad[i % Pad.Length]);
            return data;
        }
    }
}
