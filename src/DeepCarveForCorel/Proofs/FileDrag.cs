using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>
    /// Dragging a saved file OUT of the page (the DeepCarve Orders docker in CorelDRAW, and DeepCarve Files).
    ///
    /// WebView2 cannot drag a file out of a page by itself. The page cancels its own drag on dragstart and asks the
    /// host ("dragOut"); the host finds the real file (Proofs\LocalFiles.cs) and starts a real Windows drag with it
    /// here, while the mouse button is still held: a file drop (CF_HDROP), so CorelDRAW imports it where it is dropped
    /// on the drawing, and Explorer, e-mail and other programs get the file itself. Always a copy: the saved file is
    /// never moved away.
    /// </summary>
    public static class FileDrag
    {
        /// <summary>What happened to a drag.</summary>
        public sealed class Outcome
        {
            public bool Started { get; set; }
            public bool Dropped { get; set; }
            public string File { get; set; }
            public string Note { get; set; }
        }

        /// <summary>
        /// Starts the drag on the UI thread (blocks until the file is dropped or the drag is cancelled). When the mouse
        /// button was let go before the file was ready (e.g. it had to be downloaded first), nothing is dragged.
        /// </summary>
        public static Outcome Start(DependencyObject source, string path)
        {
            if (source == null) throw new InvalidOperationException("Dragging files out is not available here.");
            // a Windows drag must start on the window's own (STA) thread
            if (!source.CheckAccess()) return source.Dispatcher.Invoke(() => Start(source, path));
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) throw new InvalidOperationException("The file is no longer on this PC: " + path);
            if (!ButtonDown())
                return new Outcome { Started = false, File = path, Note = "The file is ready. Drag it again." };

            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, new[] { Path.GetFullPath(path) });
            // tells Explorer to copy, never move, the file
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(1 /* DROPEFFECT_COPY */)));
            DragDropEffects done;
            try { done = DragDrop.DoDragDrop(source, data, DragDropEffects.Copy); }
            catch (COMException ex)
            {
                Log.Write("file drag: Windows refused the drag: " + ex.Message);
                throw new InvalidOperationException("Windows could not start dragging the file. Use Show in folder and drag it from there.");
            }
            Log.Write("file drag: " + Path.GetFileName(path) + (done == DragDropEffects.None ? " (not dropped)" : " dropped"));
            return new Outcome { Started = true, Dropped = done != DragDropEffects.None, File = path };
        }

        // the physical buttons: a left-handed mouse drags with the "right" one
        private static bool ButtonDown()
            => (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    }
}
