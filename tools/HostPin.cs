// The Trial edition's host pin (owner, 2026-12-12): every network address in the Trial add-on, DeepCarve Files (Trial
// build) and both Trial setups is one of a short list. Compiled by tools\check-hosts.ps1 (Add-Type: C# 5, no newer
// syntax here). Two scans:
//   source: the C# files the Trial builds compile (comments left out, #if evaluated with the Trial constants), every
//           string literal; every text file of the add-on's pages (ui: html, js, css, json, svg, md, txt and the
//           licence files; ui\index.html too, without its change log) and the text setup embeds (its animation page,
//           register.txt), outside comments: scheme://host, //host, and bare host names (name.com, name.net,
//           name.design ...), so a URL put together in code ("https://" + "x.com") is caught by its parts;
//   binary: DeepCarve's OWN compiled code: the string literals (#US heap) and the attribute arguments and constants
//           (#Blob heap) of each compiled Trial assembly given. NOT scanned in the binaries: embedded resources (their
//           sources are scanned above), the third-party DLLs that ship beside or inside them (Newtonsoft.Json, the
//           Microsoft WebView2 DLLs and loader) and Authenticode signatures. Those hold metadata and licence text only
//           (Newtonsoft's RepositoryUrl github.com/JamesNK, the Geist licence's github.com/vercel/geist-font,
//           learn.microsoft.com help texts, certificate CRL/OCSP hosts), which DeepCarve never fetches.
//   Neither scan sees a URL that only arrives as data at run time (a proof's media link from deepcarve.online): that
//   path is not pinned to this list (docs\trial-key.md, "Host pin").
// Every host-like word found is sorted into: an allowed network host, this PC, a reserved name that never resolves
// (RFC 2606 / 6761), a browser virtual host (pages served from memory or the add-on folder), an XML namespace name,
// block-list data, or an explicit exception. Anything else is a problem, and so is any mention of github.com,
// api.github.com, a HubSpot form host, or deepcarve.design without "download." or "display." (Add to Display, owner,
// 2026-12-15: the Trial has the full DeepCarve's features apart from licensing).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DeepCarve.Tools
{
    public static class HostPin
    {
        /// <summary>The ONLY hosts the Trial builds may talk to over the network.</summary>
        public static readonly string[] Network =
        {
            "download.deepcarve.design",            // every trial, license, update, restore and download call
            "deepcarve.online",                     // the sign-in page and the subscription check
            "api.deepcarve.online",                 // the subscription check and the signed-in account's own data
                                                    // (orders, pricing, quotes, stage files, shop setup, proof upload)
            "objects.githubusercontent.com",        // GitHub's signed release-file host: only as a redirect of a link the site gave
            "release-assets.githubusercontent.com", // the same, GitHub's newer release-asset host
            // Add to Display (owner, 2026-12-15: "make sure the full and trial have the same features apart from
            // licensing"): the Trial sends a monument to the shop's Virtual Display library like the full DeepCarve
            "display.deepcarve.design",             // the Virtual Display's library API (Proof3D\DisplayLibrary.cs), with the shop's key
            "vercel.com",                           // Vercel Blob's upload address, only as an upload ticket the Virtual Display gave
        };

        /// <summary>Allowed network hosts by ending (any name under it): Vercel's file storage, where the Virtual Display
        /// keeps a shop's .glb files (owner, 2026-12-15). The add-on PUTs there only to an upload ticket the Virtual Display
        /// gave (DisplayLibrary.UploadTarget: https, vercel.com or *.blob.vercel-storage.com, nothing else).</summary>
        public static readonly string[] NetworkEndings = { ".blob.vercel-storage.com" };

        /// <summary>An allowed network host: on the list, or under one of its endings.</summary>
        public static bool IsNetwork(string h)
        {
            h = (h ?? "").ToLowerInvariant().TrimEnd('.');
            if (Network.Contains(h)) return true;
            foreach (var e in NetworkEndings)
                if (h == e.TrimStart('.') || h.EndsWith(e, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Pages served from memory or from the add-on's own folder through WebView2 host mappings: never on the network.</summary>
        public static readonly string[] Virtual = { "deepcarve.local", "dcart.local", "dclib.local", "setup.deepcarve.example" };

        /// <summary>XML namespace names (identifiers in SVG and XAML, never fetched).</summary>
        public static readonly string[] Namespaces = { "www.w3.org", "www.inkscape.org", "sodipodi.sourceforge.net", "schemas.microsoft.com", "schemas.openxmlformats.org", "purl.org", "ns.adobe.com" };

        /// <summary>The owner's block list (an email domain to refuse), data, never an address.</summary>
        public static readonly string[] BlockListData = { "memorialdesigner.com" };

        /// <summary>Explicit exceptions: a file (relative, \ separated, lower case) and the hosts it may name, with why.</summary>
        public static readonly string[][] Exceptions =
        {
            new[] { @"ui\shapebuilder\vendor\replicad\replicad.js", "the vendored replicad/opentype.js library's credits and error-message texts (never fetched)",
                    "github.com", "threadlocalmutex.com", "www.microsoft.com", "docs.microsoft.com" },
            // the stage tabs' words for the beta site: a Trial build has no beta site (SiteProfile.Beta is production
            // there and StageBridge offers one server only), so these words never show and nothing is fetched from it
            new[] { @"ui\stage-tabs.js", "the stage tabs' name for the beta site (none in a Trial build: SiteProfile.Beta = production)", "beta.deepcarve.online" },
            new[] { @"ui\help\stage-tabs.md", "the stage tabs' help names the beta site (none in a Trial build)", "beta.deepcarve.online" },
            new[] { @"ui\stage-selftest.js", "the stage tabs' self-test words (never fetched)", "beta.deepcarve.online" },
            new[] { @"ui\preview-mock.js", "the browser preview's made-up answers (never loaded by the add-on)", "beta.deepcarve.online" },
        };

        /// <summary>Text files that are licences (shipped as the licence asks, never fetched): their hosts are listed, not checked.</summary>
        public static bool IsLicenceText(string file)
        {
            var n = Path.GetFileName(file ?? "").ToLowerInvariant();
            return n.StartsWith("license", StringComparison.Ordinal) || n.StartsWith("licence", StringComparison.Ordinal) || n == "ofl.txt"
                || n.StartsWith("readme-lgpl", StringComparison.Ordinal) || n.EndsWith(".license.txt", StringComparison.Ordinal);
        }

        private static readonly string Tlds = "com|net|org|online|design|io|dev|app|co|us|cloud|site|xyz|info|me|gg|tv|edu|gov|biz|ly|local|example|invalid|test|localhost";
        private static readonly Regex UrlRx = new Regex(@"(?i)\b(?:https?|wss?|ftp)://\[?([a-z0-9._:-]+?)\]?(?=[:/?#""'\s\\)<>]|$)", RegexOptions.Compiled);
        private static readonly Regex HostRx = new Regex(@"(?i)(?<![a-z0-9._-])((?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+(?:" + Tlds + @"))(?![a-z0-9-])", RegexOptions.Compiled);
        // pages: a URL without its scheme ("//host/x") and bare host names with the common public endings only (a page's
        // code has words like state.app or x.me that are not hosts; .local, .test and .example are reserved anyway)
        private static readonly Regex SchemelessRx = new Regex(@"(?i)(?<![a-z0-9:/\\])//((?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,})(?![a-z0-9-])", RegexOptions.Compiled);
        private static readonly Regex PageHostRx = new Regex(@"(?i)(?<![a-z0-9_@-])((?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)*(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)\.(?:com|net|org|online|design|io|dev|cloud|site|info|gg|ly|edu|gov|biz|ai|so|app))(?![a-z0-9_-])", RegexOptions.Compiled);
        private static readonly Regex ForbiddenRx = new Regex(@"(?i)hsforms|hubspot\.|hs-scripts|hscollectedforms|hsappstatic|(?<![a-z0-9.-])(?:api\.)?github\.com", RegexOptions.Compiled);

        public sealed class Finding
        {
            public string Where;   // file (and line) or assembly
            public string Host;
            public string Kind;    // network, loopback, reserved, virtual, namespace, blocklist, exception, licence, PROBLEM
            public string Why;
        }

        // ---- sorting one host

        public static bool IsReserved(string h)
        {
            h = h.TrimEnd('.');
            foreach (var t in new[] { "test", "invalid", "example", "localhost" })
                if (h == t || h.EndsWith("." + t, StringComparison.Ordinal)) return true;
            foreach (var d in new[] { "example.com", "example.net", "example.org" })
                if (h == d || h.EndsWith("." + d, StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool IsLoopback(string h)
        {
            return h == "localhost" || h == "::1" || h.StartsWith("127.", StringComparison.Ordinal);
        }

        /// <summary>The kind of one host found in <paramref name="file"/> (relative path, or an assembly name).</summary>
        public static string Sort(string host, string file, out string why)
        {
            var h = host.ToLowerInvariant();
            why = null;
            if (h.TrimEnd('.') == "deepcarve.design" || h.EndsWith(".deepcarve.design", StringComparison.Ordinal) && h != "download.deepcarve.design" && h != "display.deepcarve.design")
            { why = "deepcarve.design without \"download.\" or \"display.\": every trial, license, update, restore and download call goes to download.deepcarve.design, Add to Display to display.deepcarve.design"; return "PROBLEM"; }
            if (h == "github.com" || h == "api.github.com" || h.EndsWith(".github.com", StringComparison.Ordinal))
            {
                if (Excepted(h, file, out why)) return "exception";
                why = "GitHub itself: the Trial builds hold no GitHub key and ask GitHub nothing (only its signed file hosts, as redirects of a site link)";
                return "PROBLEM";
            }
            if (h.Contains("hsforms") || h.Contains("hubspot")) { why = "a HubSpot form host: the registration form is setup's own, the site keeps the lead"; return "PROBLEM"; }
            if (IsNetwork(h)) return "network";
            if (IsLoopback(h)) return "loopback";
            if (Virtual.Contains(h)) return "virtual";
            if (IsReserved(h)) return "reserved";
            if (Namespaces.Contains(h)) return "namespace";
            if (BlockListData.Contains(h)) return "blocklist";
            if (Excepted(h, file, out why)) return "exception";
            why = "not on the Trial edition's host list";
            return "PROBLEM";
        }

        private static bool Excepted(string h, string file, out string why)
        {
            why = null;
            var f = (file ?? "").Replace('/', '\\').ToLowerInvariant();
            foreach (var e in Exceptions)
                if (f.EndsWith(e[0], StringComparison.Ordinal) && e.Skip(2).Contains(h)) { why = e[1]; return true; }
            return false;
        }

        /// <summary>Every host named in one piece of text (a string literal or a line of a page).</summary>
        public static IEnumerable<string> Hosts(string text, bool barewords)
        {
            return Hosts(text, barewords, 0);
        }

        /// <summary>The same, for a line of a page: also //host, and bare names with a common public ending: in a code
        /// page (html, js, css, json, svg) inside its quoted strings and attribute values only (code like state.design
        /// or console.info is not a host), in markdown and plain text anywhere.</summary>
        public static IEnumerable<string> PageHosts(string text, bool code)
        {
            return Hosts(text, false, code ? 2 : 1);
        }

        private static readonly Regex QuotedRx = new Regex("\"(?:[^\"\\\\]|\\\\.)*\"|'(?:[^'\\\\]|\\\\.)*'|`(?:[^`\\\\]|\\\\.)*`", RegexOptions.Compiled);

        /// <summary>Is a page code (its bare host names are looked for in quoted strings only)?</summary>
        public static bool IsCodePage(string file)
        {
            var e = Path.GetExtension(file ?? "").ToLowerInvariant();
            return e == ".html" || e == ".htm" || e == ".js" || e == ".mjs" || e == ".css" || e == ".svg" || e == ".json";
        }

        private static IEnumerable<string> Hosts(string text, bool barewords, int page)   // page: 0 no, 1 text, 2 code
        {
            var seen = new HashSet<string>();
            foreach (Match m in UrlRx.Matches(text))
            {
                var h = m.Groups[1].Value.Trim('.').ToLowerInvariant();
                if (h.Length > 0 && seen.Add(h)) yield return h;
            }
            if (page > 0)
            {
                foreach (Match m in SchemelessRx.Matches(text))
                {
                    var h = m.Groups[1].Value.Trim('.').ToLowerInvariant();
                    if (seen.Add(h)) yield return h;
                }
                var bare = page == 2 ? string.Join(" ", QuotedRx.Matches(text).Cast<Match>().Select(q => q.Value)) : text;
                foreach (Match m in PageHostRx.Matches(bare))
                {
                    var h = m.Groups[1].Value.ToLowerInvariant();
                    if (!seen.Any(s => s.EndsWith(h, StringComparison.Ordinal)) && seen.Add(h)) yield return h;
                }
            }
            if (barewords)
                foreach (Match m in HostRx.Matches(text))
                {
                    var h = m.Groups[1].Value.ToLowerInvariant();
                    if (seen.Add(h)) yield return h;
                }
            foreach (Match m in ForbiddenRx.Matches(text))
            {
                var h = m.Value.ToLowerInvariant();
                if (!seen.Contains(h) && !seen.Any(s => s.Contains(h)) && seen.Add(h)) yield return h;
            }
        }

        // ---- the C# source: comments out, #if evaluated, string literals

        /// <summary>The string literals of a C# file that the given constants compile, with their line numbers.</summary>
        public static List<KeyValuePair<int, string>> CSharpStrings(string text, ICollection<string> defines)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n');
            var kept = new StringBuilder();
            var stack = new Stack<bool[]>();   // [active, taken, parentActive]
            bool active = true;
            foreach (var raw in lines)
            {
                var t = raw.Trim();
                if (t.StartsWith("#if ") || t.StartsWith("#if(") || t.StartsWith("#elif") || t.StartsWith("#else") || t.StartsWith("#endif"))
                {
                    if (t.StartsWith("#if"))
                    {
                        bool v = Eval(StripComment(t.Substring(3)), defines);
                        stack.Push(new[] { active && v, v, active });
                    }
                    else if (t.StartsWith("#elif"))
                    {
                        var top = stack.Pop();
                        bool v = !top[1] && Eval(StripComment(t.Substring(5)), defines);
                        stack.Push(new[] { top[2] && v, top[1] || v, top[2] });
                    }
                    else if (t.StartsWith("#else"))
                    {
                        var top = stack.Pop();
                        stack.Push(new[] { top[2] && !top[1], true, top[2] });
                    }
                    else stack.Pop();
                    active = stack.Count == 0 || stack.Peek()[0];
                    kept.Append('\n');
                    continue;
                }
                kept.Append(active ? raw : "").Append('\n');
            }
            return Literals(kept.ToString());
        }

        private static string StripComment(string s)
        {
            var i = s.IndexOf("//", StringComparison.Ordinal);
            return (i >= 0 ? s.Substring(0, i) : s).Trim();
        }

        private static bool Eval(string expr, ICollection<string> defines)
        {
            int pos = 0;
            var toks = Regex.Matches(expr, @"\|\||&&|==|!=|[!()]|[A-Za-z_][A-Za-z0-9_]*").Cast<Match>().Select(m => m.Value).ToList();
            return Or(toks, ref pos, defines);
        }
        private static bool Or(List<string> t, ref int p, ICollection<string> d)
        {
            bool v = And(t, ref p, d);
            while (p < t.Count && t[p] == "||") { p++; bool r = And(t, ref p, d); v = v || r; }
            return v;
        }
        private static bool And(List<string> t, ref int p, ICollection<string> d)
        {
            bool v = Eq(t, ref p, d);
            while (p < t.Count && t[p] == "&&") { p++; bool r = Eq(t, ref p, d); v = v && r; }
            return v;
        }
        private static bool Eq(List<string> t, ref int p, ICollection<string> d)
        {
            bool v = Unary(t, ref p, d);
            while (p < t.Count && (t[p] == "==" || t[p] == "!="))
            {
                bool eq = t[p] == "=="; p++;
                bool r = Unary(t, ref p, d);
                v = eq ? v == r : v != r;
            }
            return v;
        }
        private static bool Unary(List<string> t, ref int p, ICollection<string> d)
        {
            if (p >= t.Count) return false;
            var s = t[p++];
            if (s == "!") return !Unary(t, ref p, d);
            if (s == "(") { bool v = Or(t, ref p, d); if (p < t.Count && t[p] == ")") p++; return v; }
            if (s == "true") return true;
            if (s == "false") return false;
            return d.Contains(s);
        }

        /// <summary>The string and character literals of C# code (regular, verbatim, interpolated, raw), comments skipped.</summary>
        public static List<KeyValuePair<int, string>> Literals(string code)
        {
            var list = new List<KeyValuePair<int, string>>();
            int i = 0, line = 1, n = code.Length;
            while (i < n)
            {
                char c = code[i];
                if (c == '\n') { line++; i++; continue; }
                if (c == '/' && i + 1 < n && code[i + 1] == '/') { while (i < n && code[i] != '\n') i++; continue; }
                if (c == '/' && i + 1 < n && code[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < n && !(code[i] == '*' && code[i + 1] == '/')) { if (code[i] == '\n') line++; i++; }
                    i += 2; continue;
                }
                if (c == '\'')
                {
                    i++;
                    while (i < n && code[i] != '\'' && code[i] != '\n') { if (code[i] == '\\') i++; i++; }
                    i++; continue;
                }
                bool verbatim = false;
                int start = i;
                while (i < n && (code[i] == '$' || code[i] == '@')) { if (code[i] == '@') verbatim = true; i++; }
                if (i < n && code[i] == '"')
                {
                    int startLine = line;
                    var sb = new StringBuilder();
                    i++;
                    if (verbatim)
                    {
                        while (i < n)
                        {
                            if (code[i] == '"') { if (i + 1 < n && code[i + 1] == '"') { sb.Append('"'); i += 2; continue; } i++; break; }
                            if (code[i] == '\n') line++;
                            sb.Append(code[i]); i++;
                        }
                    }
                    else
                    {
                        while (i < n && code[i] != '"' && code[i] != '\n')
                        {
                            if (code[i] == '\\' && i + 1 < n) { sb.Append(code[i]).Append(code[i + 1]); i += 2; continue; }
                            sb.Append(code[i]); i++;
                        }
                        i++;
                    }
                    list.Add(new KeyValuePair<int, string>(startLine, sb.ToString()));
                    continue;
                }
                if (i == start) i++;
            }
            return list;
        }

        // ---- the pages: scheme://host outside comments

        public static List<KeyValuePair<int, string>> PageText(string text, string ext)
        {
            return PageText(text, ext, null);
        }

        /// <summary>The lines of a page to scan. Block comments (/* */ in js and css, <!-- --> in html and svg) are blanked,
        /// keeping the lines; a // comment only when the line starts with it (a "//" inside a string, as in "https://", is
        /// not a comment). Markdown and plain text are read whole. ui\index.html's change log (the paragraphs after
        /// "&lt;h3&gt;Change log&lt;/h3&gt;" up to the next &lt;/div&gt;) is left out only while it holds nothing but text
        /// markup (p, strong, b, br, code, em, i, ul, li): a script, link, image or frame there is scanned.</summary>
        public static List<KeyValuePair<int, string>> PageText(string text, string ext, string rel)
        {
            var e = (ext ?? "").ToLowerInvariant();
            var t = text.Replace("\r\n", "\n");
            if (rel != null && rel.Replace('/', '\\').Equals(@"ui\index.html", StringComparison.OrdinalIgnoreCase)) t = BlankChangeLog(t);
            bool code = e == ".html" || e == ".htm" || e == ".js" || e == ".css" || e == ".svg" || e == ".json";
            if (code) t = Regex.Replace(t, @"/\*.*?\*/|<!--.*?-->", m => new string('\n', m.Value.Count(ch => ch == '\n')), RegexOptions.Singleline);
            var lines = t.Split('\n');
            var list = new List<KeyValuePair<int, string>>();
            for (int k = 0; k < lines.Length; k++)
            {
                var l = lines[k];
                if (code && l.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                list.Add(new KeyValuePair<int, string>(k + 1, l));
            }
            return list;
        }

        /// <summary>Is ui\index.html's change log left out? (for the report: false when it holds more than text markup)</summary>
        public static bool ChangeLogSkipped(string text)
        {
            var t = text.Replace("\r\n", "\n");
            return BlankChangeLog(t) != t;
        }

        private static string BlankChangeLog(string t)
        {
            int a = t.IndexOf("<h3>Change log</h3>", StringComparison.Ordinal);
            if (a < 0) return t;
            a += "<h3>Change log</h3>".Length;
            int b = t.IndexOf("</div>", a, StringComparison.Ordinal);
            if (b < 0) return t;
            var region = t.Substring(a, b - a);
            var textTags = new HashSet<string> { "p", "strong", "b", "br", "code", "em", "i", "ul", "li" };
            foreach (Match m in Regex.Matches(region, @"<\s*/?\s*([a-zA-Z0-9]+)"))
                if (!textTags.Contains(m.Groups[1].Value.ToLowerInvariant())) return t;
            if (region.IndexOf('<') >= 0 && Regex.IsMatch(region, @"(?i)\b(?:src|href|style|on[a-z]+)\s*=")) return t;
            return t.Substring(0, a) + new string('\n', region.Count(ch => ch == '\n')) + t.Substring(b);
        }

        // ---- the compiled assemblies: the #US heap

        /// <summary>The user strings (string literals) of a .NET assembly file; empty when it is not one.</summary>
        public static List<string> UserStrings(string file)
        {
            return MetadataStrings(file, false);
        }

        /// <summary>The user strings, and with <paramref name="blob"/> also the text runs of the #Blob heap: custom
        /// attribute arguments (UTF-8) and the values of constants (UTF-16), so a URL in an attribute or in a const
        /// that no code reads is seen too.</summary>
        public static List<string> MetadataStrings(string file, bool blob)
        {
            var result = new List<string>();
            var b = File.ReadAllBytes(file);
            if (b.Length < 0x100 || b[0] != 'M' || b[1] != 'Z') return result;
            int pe = BitConverter.ToInt32(b, 0x3C);
            if (pe <= 0 || pe + 24 > b.Length || BitConverter.ToUInt32(b, pe) != 0x00004550) return result;
            int sections = BitConverter.ToUInt16(b, pe + 6);
            int optSize = BitConverter.ToUInt16(b, pe + 20);
            int opt = pe + 24;
            int magic = BitConverter.ToUInt16(b, opt);
            int dirs = opt + (magic == 0x20b ? 112 : 96);
            int cliRva = BitConverter.ToInt32(b, dirs + 14 * 8);
            if (cliRva == 0) return result;
            int secTable = opt + optSize;
            Func<int, int> off = rva =>
            {
                for (int s = 0; s < sections; s++)
                {
                    int h = secTable + s * 40;
                    int va = BitConverter.ToInt32(b, h + 12), vsize = BitConverter.ToInt32(b, h + 8), raw = BitConverter.ToInt32(b, h + 20), rsize = BitConverter.ToInt32(b, h + 16);
                    if (rva >= va && rva < va + Math.Max(vsize, rsize)) return rva - va + raw;
                }
                return -1;
            };
            int cli = off(cliRva);
            if (cli < 0) return result;
            int md = off(BitConverter.ToInt32(b, cli + 8));
            if (md < 0 || BitConverter.ToUInt32(b, md) != 0x424A5342) return result;
            int verLen = BitConverter.ToInt32(b, md + 12);
            int p = md + 16 + verLen;
            int streams = BitConverter.ToUInt16(b, p + 2);
            p += 4;
            for (int s = 0; s < streams; s++)
            {
                int so = BitConverter.ToInt32(b, p), size = BitConverter.ToInt32(b, p + 4);
                int q = p + 8;
                var name = new StringBuilder();
                while (b[q] != 0) name.Append((char)b[q++]);
                q++;
                p = (q + 3) & ~3;
                if (blob && name.ToString() == "#Blob") { result.AddRange(TextRuns(b, md + so, Math.Min(b.Length, md + so + size))); continue; }
                if (name.ToString() != "#US") continue;
                int start = md + so, end = start + size, i = start + 1;
                while (i < end)
                {
                    int len, first = b[i];
                    if ((first & 0x80) == 0) { len = first; i += 1; }
                    else if ((first & 0xC0) == 0x80) { len = ((first & 0x3F) << 8) | b[i + 1]; i += 2; }
                    else { len = ((first & 0x1F) << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]; i += 4; }
                    if (len == 0) continue;
                    if (len > 1 && i + len - 1 <= b.Length) result.Add(Encoding.Unicode.GetString(b, i, len - 1));
                    i += len;
                }
            }
            return result;
        }

        /// <summary>Runs of 4+ printable characters in bytes [start, end): one-byte (ASCII / UTF-8) and UTF-16LE.</summary>
        public static List<string> TextRuns(byte[] b, int start, int end)
        {
            var runs = new List<string>();
            var sb = new StringBuilder();
            for (int i = start; i <= end; i++)
            {
                if (i < end && b[i] >= 0x20 && b[i] < 0x7F) { sb.Append((char)b[i]); continue; }
                if (sb.Length >= 4) runs.Add(sb.ToString());
                sb.Length = 0;
            }
            for (int odd = 0; odd < 2; odd++)
            {
                sb.Length = 0;
                for (int i = start + odd; i <= end; i += 2)
                {
                    if (i + 1 < end && b[i] >= 0x20 && b[i] < 0x7F && b[i + 1] == 0) { sb.Append((char)b[i]); continue; }
                    if (sb.Length >= 4) runs.Add(sb.ToString());
                    sb.Length = 0;
                }
            }
            return runs;
        }

        // ---- the scans

        public static List<Finding> ScanSources(string root, IEnumerable<string> csFiles, IEnumerable<string[]> defineSets, IEnumerable<string> pageFiles)
        {
            var found = new List<Finding>();
            var sets = defineSets.Select(s => (ICollection<string>)new HashSet<string>(s)).ToList();
            foreach (var f in csFiles)
            {
                var rel = Rel(root, f);
                var text = File.ReadAllText(f);
                var hits = new Dictionary<string, Finding>();
                foreach (var set in sets)
                    foreach (var lit in CSharpStrings(text, set))
                        foreach (var h in Hosts(lit.Value, true))
                        {
                            var key = h + "|" + lit.Key;
                            if (hits.ContainsKey(key)) continue;
                            string why;
                            var kind = Sort(h, rel, out why);
                            hits[key] = new Finding { Where = rel + ":" + lit.Key, Host = h, Kind = kind, Why = why };
                        }
                found.AddRange(hits.Values);
            }
            foreach (var f in pageFiles)
            {
                var rel = Rel(root, f);
                bool licence = IsLicenceText(rel), code = IsCodePage(rel);
                foreach (var l in PageText(File.ReadAllText(f), Path.GetExtension(f), rel))
                    foreach (var h in PageHosts(l.Value, code))
                    {
                        string why = null;
                        var kind = licence ? "licence" : Sort(h, rel, out why);
                        found.Add(new Finding { Where = rel + ":" + l.Key, Host = h, Kind = kind, Why = why });
                    }
            }
            return found;
        }

        public static List<Finding> ScanBinaries(IEnumerable<string> files)
        {
            var found = new List<Finding>();
            foreach (var f in files)
            {
                var name = Path.GetFileName(f);
                var hits = new HashSet<string>();
                foreach (var s in MetadataStrings(f, true))
                    foreach (var h in Hosts(s, true))
                        if (hits.Add(h))
                        {
                            string why;
                            var kind = Sort(h, name, out why);
                            found.Add(new Finding { Where = name, Host = h, Kind = kind, Why = why });
                        }
            }
            return found;
        }

        /// <summary>The scanner's own check (review, 2026-12-12): ways a host was missed before. Empty when all pass.</summary>
        public static List<string> SelfTest()
        {
            var bad = new List<string>();
            Func<string, bool, string, bool> page = (line, code, host) => PageHosts(line, code).Contains(host);
            if (!page("const SITE=\"deepcarve.design\"; fetch(\"https://\"+SITE+\"/x\");", true, "deepcarve.design")) bad.Add("a bare deepcarve.design in a page string");
            if (!page("const h='cdn.jsdelivr.net';", true, "cdn.jsdelivr.net")) bad.Add("a bare host in a page string");
            if (!page("fetch(\"//tracker.example-cdn.net/x.js\");", true, "tracker.example-cdn.net")) bad.Add("a //host URL");
            if (!page("See [x](https://evil-host.com/).", false, "evil-host.com")) bad.Add("a link in markdown");
            if (page("console.info(state.design, o.sh, v.xyz);", true, "console.info") || page("x = state.design;", true, "state.design")) bad.Add("code read as a host");
            if (!PageText(" * fetch(\"https://evil-host.com/x\");", ".js", "ui\\app.js").Any(l => l.Value.Contains("evil-host.com"))) bad.Add("a code line starting with * dropped");
            var index = "<div><h3>Change log</h3><p>moved off api.github.com</p></div><script src=\"https://js-na2.hsforms.net/x.js\"></script>";
            var kept = string.Join("\n", PageText(index, ".html", @"ui\index.html").Select(l => l.Value));
            if (kept.Contains("moved off") || !kept.Contains("hsforms")) bad.Add("ui\\index.html: the change log left out, the rest read");
            var hidden = "<div><h3>Change log</h3><p>x</p><script src=\"https://js-na2.hsforms.net/x.js\"></script></div>";
            if (!string.Join("\n", PageText(hidden, ".html", @"ui\index.html").Select(l => l.Value)).Contains("hsforms")) bad.Add("ui\\index.html: a script in the change log is read");
            if (!Hosts("https://api.git" + "hub.com/x", true).Contains("api.github.com")) bad.Add("api.github.com in a literal");
            var blob = Encoding.UTF8.GetBytes("\u0001\u0000https://cdn.jsdelivr.net/a\u0000").Concat(Encoding.Unicode.GetBytes("https://api.example-cdn.net/b")).ToArray();
            var runs = TextRuns(blob, 0, blob.Length);
            if (!runs.Any(r => r.Contains("cdn.jsdelivr.net")) || !runs.Any(r => r.Contains("api.example-cdn.net"))) bad.Add("text runs of the #Blob heap (UTF-8 and UTF-16)");
            if (Sort("download.deepcarve.design", "x", out _why) != "network" || Sort("deepcarve.design", "x", out _why) != "PROBLEM" || Sort("api.deepcarve.design", "x", out _why) != "PROBLEM"
                || Sort("display.deepcarve.design", "x", out _why) != "network" || Sort("vercel.com", "x", out _why) != "network"
                || Sort("abc.public.blob.vercel-storage.com", "x", out _why) != "network" || Sort("blob.vercel-storage.com.evil.net", "x", out _why) != "PROBLEM"
                || Sort("evilblob.vercel-storage.com", "x", out _why) != "PROBLEM" || Sort("api.vercel.com", "x", out _why) != "PROBLEM"
                || Sort("github.com", "x", out _why) != "PROBLEM" || Sort("js-na2.hsforms.net", "x", out _why) != "PROBLEM" || Sort("cdn.jsdelivr.net", "x", out _why) != "PROBLEM")
                bad.Add("sorting the hosts");
            return bad;
        }
        private static string _why;

        /// <summary>How many user strings an assembly has (0: not read as .NET, which the script reports).</summary>
        public static int CountStrings(string file) { return UserStrings(file).Count; }

        private static string Rel(string root, string f)
        {
            var full = Path.GetFullPath(f);
            var r = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            return full.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? full.Substring(r.Length) : full;
        }
    }
}
