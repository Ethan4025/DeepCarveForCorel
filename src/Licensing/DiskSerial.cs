using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;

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

        private static string _current;
        private static bool _made;

        /// <summary>The normalised serial for this PC's system drive; "" when there is none or it is junk/filler. Worked
        /// out once per run.</summary>
        public static string Current()
        {
            if (_made) return _current;
            _made = true;
            return _current = Normalize(Raw());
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
