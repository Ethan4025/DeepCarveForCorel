using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCarve.Corel;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Proofs;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace DeepCarve.Files
{
    /// <summary>What DeepCarve Files keeps on this PC: %LOCALAPPDATA%\DeepCarveForCorel\files.json.</summary>
    public sealed class FilesSettings
    {
        public bool KeepOnTop { get; set; } = true;
        public double Left { get; set; } = double.NaN;
        public double Top { get; set; } = double.NaN;
        public double Width { get; set; } = 440;
        public double Height { get; set; } = 760;
        public string LastFolder { get; set; }           // where Choose file opened last
        /// <summary>The local documents folder (Proofs\LocalFiles.cs); empty: the CorelDRAW add-on's setting on this PC, else Documents\DeepCarve\Files.</summary>
        public string LocalFolder { get; set; }

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeepCarveForCorel", "files.json");

        public static FilesSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<FilesSettings>(File.ReadAllText(FilePath)) ?? new FilesSettings();
            }
            catch (Exception ex) { Log.Write("files: settings unreadable, using defaults: " + ex.Message); }
            return new FilesSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var tmp = FilePath + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonConvert.SerializeObject(this, Formatting.Indented));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* left for the next save to write over */ }
                throw;
            }
        }

        /// <summary>The settings file, for messages.</summary>
        public static string SettingsFile => FilePath;
    }
}
