using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// The signed-answer check: RSA-2048, SHA-256, PKCS#1 v1.5 (RS256) over the exact UTF-8 bytes of the payload string,
    /// the public key as modulus and exponent in base64. The same check, key format and JSON/time rules as the
    /// deepcarve.online answer (LicenseStore in src\Shared\Subscription.cs); written again here only because that file is
    /// compiled into DeepCarve.dll and calls the add-on's log, and this code must also work after DeepCarve.dll is removed.
    /// </summary>
    internal static class SignedAnswer
    {
        internal const int MaxBytes = 64 * 1024;

        /// <summary>True when <paramref name="signatureBase64"/> is a good signature of <paramref name="payload"/>.</summary>
        public static bool Good(string payload, string signatureBase64, string modulusBase64, string exponentBase64)
        {
            if (string.IsNullOrEmpty(payload) || string.IsNullOrEmpty(signatureBase64)) return false;
            byte[] sig, n, e;
            try
            {
                sig = Convert.FromBase64String(signatureBase64.Trim());
                n = Convert.FromBase64String(modulusBase64 ?? "");
                e = Convert.FromBase64String(exponentBase64 ?? "");
            }
            catch (FormatException) { return false; }
            n = StripLeadingZeros(n);
            e = StripLeadingZeros(e);
            if (n.Length < 256 || e.Length == 0) return false;            // RSA-2048 at least
            try
            {
                using (var rsa = new RSACng())
                {
                    rsa.ImportParameters(new RSAParameters { Modulus = n, Exponent = e });
                    return rsa.VerifyData(Encoding.UTF8.GetBytes(payload), sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (CryptographicException) { return false; }
        }

        /// <summary>{ "payload", "signature" } out of an answer; false when it is not that shape.</summary>
        public static bool Split(string signedJson, out string payload, out string signature)
        {
            payload = signature = null;
            if (string.IsNullOrWhiteSpace(signedJson) || signedJson.Length > MaxBytes) return false;
            JObject o;
            try { o = ReadJson(signedJson) as JObject; } catch (JsonException) { return false; }
            if (o == null) return false;
            payload = (o["payload"] as JValue)?.Value as string;
            signature = (o["signature"] as JValue)?.Value as string;
            return !string.IsNullOrEmpty(payload) && !string.IsNullOrEmpty(signature);
        }

        // ---- small helpers (as in LicenseStore) ---------------------------------------------------------------------

        internal static JToken ReadJson(string text)
        {
            using (var reader = new JsonTextReader(new StringReader(text ?? "")) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 })
                return JToken.ReadFrom(reader);
        }

        internal static string Text(JToken t)
            => t == null || t.Type == JTokenType.Null || t is JContainer ? null : Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture);

        internal static bool Time(JToken t, out DateTime utc)
        {
            utc = default(DateTime);
            var s = t?.Type == JTokenType.String ? (string)t : null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            if (!DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)) return false;
            if (d.Year < 2001 || d.Year > 9000) return false;
            utc = DateTime.SpecifyKind(d, DateTimeKind.Utc);
            return true;
        }

        internal static string Stamp(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);

        internal static byte[] StripLeadingZeros(byte[] b)
        {
            int i = 0;
            while (i < b.Length - 1 && b[i] == 0) i++;
            if (i == 0) return b;
            var r = new byte[b.Length - i];
            Array.Copy(b, i, r, 0, r.Length);
            return r;
        }

        /// <summary>Writes a file through a temp file beside it (two programs may write at once).</summary>
        internal static void ReplaceFile(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        if (File.Exists(path)) File.Replace(tmp, path, null);
                        else File.Move(tmp, path);
                        return;
                    }
                    catch (IOException) when (attempt < 4) { Thread.Sleep(50 * (attempt + 1)); }
                }
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        internal static JObject ReadFile(string path)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > MaxBytes) return null;
                return ReadJson(File.ReadAllText(path, Encoding.UTF8)) as JObject;
            }
            catch (JsonException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}
