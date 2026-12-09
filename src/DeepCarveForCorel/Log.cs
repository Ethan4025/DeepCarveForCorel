using System;
using System.IO;

namespace DeepCarve.Corel
{
    internal static class Log
    {
        public static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DeepCarveForCorel", "addon.log");

        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.AppendAllText(FilePath, DateTime.Now.ToString("s") + "  " + message + Environment.NewLine);
            }
            catch { /* logging must never break the docker */ }
        }

        /// <summary>Once per process: a log over about 2 MB becomes addon.log.old and a new log starts.
        /// DeepCarve Files writes the same file: if it holds it right now, the move is skipped this time.</summary>
        internal static void RotateIfLarge()
        {
            try
            {
                var info = new FileInfo(FilePath);
                if (!info.Exists || info.Length < 2L * 1024 * 1024) return;
                var old = FilePath + ".old";
                File.Delete(old);
                File.Move(FilePath, old);
            }
            catch { /* the other process has it open: try again next start */ }
        }
    }
}
