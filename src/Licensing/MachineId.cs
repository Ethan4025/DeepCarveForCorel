using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// The id that ties a trial key to one computer (owner, 2026-12-11: "keys can only be used by one computer, we can tie
    /// the mac address to the license"). SHA-256, 64 lowercase hex, of a fixed text, Windows' MachineGuid and the MAC
    /// address of the PC's network card. Only the hash leaves the PC: never the MachineGuid, the MAC, a user name or a path.
    /// </summary>
    public static class MachineId
    {
        private const string Salt = "deepcarve-trial";
        private static string _current;

        /// <summary>The id of this PC (worked out once per run).</summary>
        public static string Current() => _current ?? (_current = Compute(ReadMachineGuid(), PrimaryMac()));

        /// <summary>The id from its two parts (the self-test checks it is stable and changes with either part).</summary>
        public static string Compute(string machineGuid, string mac)
        {
            var text = Salt + "|" + (machineGuid ?? "").Trim().ToLowerInvariant() + "|" + (mac ?? "").Trim().ToUpperInvariant();
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder(64);
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>True for 64 lowercase hex letters.</summary>
        public static bool LooksRight(string id)
            => id != null && id.Length == 64 && id.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

        /// <summary>HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid (64-bit view), or "" when it can't be read.</summary>
        internal static string ReadMachineGuid()
        {
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                    return (k?.GetValue("MachineGuid") as string) ?? "";
            }
            catch (Exception) { return ""; }
        }

        private static readonly string[] NotAPlug =
        {
            "virtual", "hyper-v", "vmware", "virtualbox", "vpn", "tap-", "tap ", "tunnel", "bluetooth", "loopback",
            "miniport", "teredo", "pseudo", "npcap", "wintun", "wireguard", "zerotier", "tailscale", "docker"
        };

        /// <summary>
        /// The MAC of the PC's own network card: Ethernet or Wi-Fi cards that are not virtual, the lowest address, whether
        /// the card is connected or not (so it stays the same when the cable is pulled). "" when there is none.
        /// </summary>
        internal static string PrimaryMac()
        {
            try
            {
                var macs = new List<string>();
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                        nic.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
                        nic.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet) continue;
                    var d = ((nic.Description ?? "") + " " + (nic.Name ?? "")).ToLowerInvariant();
                    if (NotAPlug.Any(d.Contains)) continue;
                    var mac = PickMac(nic.GetPhysicalAddress()?.GetAddressBytes());
                    if (mac != null) macs.Add(mac);
                }
                return macs.OrderBy(m => m, StringComparer.Ordinal).FirstOrDefault() ?? "";
            }
            catch (Exception) { return ""; }
        }

        /// <summary>"001A2B3C4D5E" for a real card's address; null for none, all zero, or a made-up (locally set) one.</summary>
        internal static string PickMac(byte[] b)
        {
            if (b == null || b.Length != 6 || b.All(x => x == 0)) return null;
            if ((b[0] & 0x02) != 0) return null;       // locally administered: random Wi-Fi addresses, VPNs
            return string.Concat(b.Select(x => x.ToString("X2")));
        }
    }
}
