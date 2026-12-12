using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// The physical disk serial of the drive that holds %SystemDrive% (owner, 2026-12-12, saved memory
    /// trial-launch-key-binding: the machine is recorded when the registration launcher opens). A second thing that ties a
    /// trial to one computer, beside <see cref="MachineId"/>: it survives a reinstall of Windows (a new MachineGuid) and a
    /// new network card (a new MAC), so the same computer trying again later with different info is still recognised.
    ///
    /// The OS volume is mapped to its partition and then to the physical drive through WMI/CIM
    /// (Win32_LogicalDiskToPartition, Win32_DiskDriveToDiskPartition), and that drive's Win32_DiskDrive.SerialNumber is
    /// read; NOT the volume serial. Only the registration setup sends it, and only once, at /api/trial/open (TrialStart.cs):
    /// never the raw volume label, a path or a user name. Any trouble reading it is "" (the serial is optional).
    /// WMI is reached late-bound (WbemScripting.SWbemLocator) so no project needs a System.Management reference.
    /// </summary>
    public static class DiskSerial
    {
        /// <summary>The most characters a serial is sent as (the website's field cap).</summary>
        public const int Max = 128;

        /// <summary>The longest the WMI/CIM read is given before it is abandoned and "" (no serial) is used. The read is
        /// bounded so a wedged Winmgmt service, a corrupt WMI repository or a stalled disk driver — which can make
        /// ExecQuery/iteration block forever — degrades to an empty serial and a normal open, never a launcher stuck on
        /// the welcome screen with Get started greyed and no help/contact path (owner, 2026-12-12).</summary>
        public const int ReadTimeoutMs = 4000;

        private static string _current;
        private static bool _made;

        /// <summary>The normalised serial for this PC's system drive; "" when there is none or it is junk/filler. Worked
        /// out once per run. The hardware read is time-bounded (<see cref="ReadTimeoutMs"/>): a read that hangs is
        /// abandoned and "" is used, so this never holds up the launcher's /open check.</summary>
        public static string Current()
        {
            if (_made) return _current;
            _made = true;
            return _current = Normalize(BoundedRead(Raw, ReadTimeoutMs));
        }

        /// <summary>
        /// Runs <paramref name="read"/> on a background thread and waits at most <paramref name="timeoutMs"/>. A read
        /// that does not finish in time is abandoned (the thread is left to die on its own) and "" is returned; a read
        /// that throws or a null <paramref name="read"/> is "" as well. <see cref="Normalize"/> then treats "" as no
        /// serial. The WMI read (<see cref="Raw"/>) has no timeout of its own and can block forever on a broken WMI
        /// service, so bounding it here is what keeps a stalled read from wedging the open-check. Pure enough that the
        /// self-test drives it with a deliberately slow and a throwing reader.
        /// </summary>
        internal static string BoundedRead(Func<string> read, int timeoutMs)
        {
            if (read == null) return "";
            try
            {
                string got = null;
                var t = new Thread(() => { try { got = read(); } catch (Exception) { /* no serial */ } })
                {
                    IsBackground = true,
                    Name = "disk-serial-read",
                };
                t.Start();
                return t.Join(timeoutMs < 0 ? 0 : timeoutMs) ? (got ?? "") : "";   // timed out: abandon it, send ""
            }
            catch (Exception) { return ""; }
        }

        /// <summary>
        /// A serial as it is sent: all whitespace taken out, upper-cased, cut to <see cref="Max"/>; "" for the empty,
        /// too-short, non-alphanumeric, all-one-character and known-filler values firmware leaves in place of a real
        /// serial (NONE, NULL, N/A, UNKNOWN, "Default string", "To Be Filled By O.E.M.", "0123456789", 0000, FFFF ...).
        /// Pure, so the self-test checks it.
        /// </summary>
        public static string Normalize(string serial)
        {
            if (serial == null) return "";
            var sb = new StringBuilder(serial.Length);
            foreach (var ch in serial) if (!char.IsWhiteSpace(ch)) sb.Append(char.ToUpperInvariant(ch));
            var s = sb.ToString();
            if (s.Length > Max) s = s.Substring(0, Max);
            if (s.Length < 4) return "";                                   // empty or too short
            if (!s.Any(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return "";   // no letters or digits
            if (s.All(c => c == s[0])) return "";                          // one character over and over (0000, FFFF)
            var core = new string(s.Where(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')).ToArray());
            // the filler values, compared with the punctuation and spaces taken out ("N/A" -> NA, "O.E.M." -> OEM)
            if (Array.IndexOf(Filler, core) >= 0) return "";
            return s;
        }

        private static readonly string[] Filler =
        {
            "NONE", "NULL", "NA", "UNKNOWN", "DEFAULTSTRING", "TOBEFILLEDBYOEM", "TOBEFILLED",
            "BADSERIALNUMBER", "SERIALNUMBER", "0123456789",
        };

        /// <summary>The raw Win32_DiskDrive.SerialNumber of the drive that holds %SystemDrive%, or null when it can't be
        /// read (no WMI, a drive type without a serial, any error): never throws.</summary>
        private static string Raw()
        {
            try
            {
                var sys = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Trim();
                if (sys.Length < 2 || sys[1] != ':') sys = "C:";
                sys = char.ToUpperInvariant(sys[0]) + ":";
                var locType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                if (locType == null) return null;
                var locator = Activator.CreateInstance(locType);
                var svc = Call(locator, "ConnectServer");   // local machine, the default namespace (root\cimv2)
                if (svc == null) return null;
                foreach (var part in Query(svc, "ASSOCIATORS OF {Win32_LogicalDisk.DeviceID='" + sys + "'} WHERE AssocClass=Win32_LogicalDiskToPartition"))
                {
                    var partId = Prop(part, "DeviceID") as string;
                    if (string.IsNullOrEmpty(partId)) continue;
                    foreach (var drive in Query(svc, "ASSOCIATORS OF {Win32_DiskPartition.DeviceID='" + partId.Replace("'", "") + "'} WHERE AssocClass=Win32_DiskDriveToDiskPartition"))
                    {
                        var serial = Prop(drive, "SerialNumber") as string;
                        if (!string.IsNullOrWhiteSpace(serial)) return serial;
                    }
                }
            }
            catch (Exception) { /* no serial: "" is sent */ }
            return null;
        }

        private static object Call(object o, string method, params object[] args)
            => o.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, o, args);

        private static object Prop(object o, string name)
            => o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null);

        private static IEnumerable Query(object svc, string wql)
            => (IEnumerable)svc.GetType().InvokeMember("ExecQuery", BindingFlags.InvokeMethod, null, svc, new object[] { wql });
    }
}
