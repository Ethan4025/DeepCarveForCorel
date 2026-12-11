using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;

namespace DeepCarve.Setup
{
    /// <summary>
    /// The DeepCarve look of every setup window (owner, 2026-12-11: "Update the installer menus to be branded for
    /// deepcarve"): the colours of the DeepCarve pages (ui\app.css: navy #173C79, its hover #102c59, the accent blue
    /// #0154A7, ink, muted gray, lines), the DeepCarve wave mark and wordmark drawn as vectors (so they stay sharp at
    /// 100-200% display scale), the app icon, a header, the step bar and the buttons. Only drawing: nothing here installs.
    /// </summary>
    internal static class Brand
    {
        public static readonly Color Navy = Color.FromArgb(0x17, 0x3C, 0x79);
        public static readonly Color NavyHover = Color.FromArgb(0x10, 0x2C, 0x59);
        public static readonly Color NavySoft = Color.FromArgb(0xE7, 0xED, 0xF6);
        public static readonly Color Accent = Color.FromArgb(0x01, 0x54, 0xA7);
        public static readonly Color Ink = Color.FromArgb(0x11, 0x18, 0x27);
        public static readonly Color Muted = Color.FromArgb(0x6B, 0x72, 0x80);
        public static readonly Color Line = Color.FromArgb(0xE5, 0xE7, 0xEB);
        public static readonly Color Soft = Color.FromArgb(0xF5, 0xF7, 0xFA);
        public static readonly Color Good = Color.FromArgb(0x15, 0x80, 0x3D);
        public static readonly Color Bad = Color.FromArgb(0xB9, 0x1C, 0x1C);
        public static readonly Color Disabled = Color.FromArgb(0xC9, 0xD2, 0xE0);

        /// <summary>The version of this setup program ("0.1.12").</summary>
        public static string Version => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        private static float _scale;

        /// <summary>1 at 100% display scale, 2 at 200%: the screen's scale, as Windows Forms scales the setup windows
        /// (setup is DPI-aware per system, app.manifest; Control.DeviceDpi stays 96 then).</summary>
        public static float Scale(Control c)
        {
            if (_scale > 0) return _scale;
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(1f, g.DpiX / 96f); }
            catch { _scale = 1f; }
            return _scale;
        }

        /// <summary>
        /// A window's client height at 96 dpi (owner, 2026-12-11, after a review): <paramref name="want"/>, but never more than
        /// the work area (in screen pixels) divided by the display scale, less <paramref name="margin"/> for the title bar
        /// and a little air; never under <paramref name="least"/>. Windows Forms then scales it by the display scale.
        /// </summary>
        public static int FitHeight(int want, int least, int workAreaPx, float scale, int margin)
        {
            var room = (int)(workAreaPx / Math.Max(1f, scale)) - margin;
            return Math.Max(least, Math.Min(want, room));
        }

        private static Icon _icon;

        /// <summary>The DeepCarve app icon built into this program (src\DeepCarveFiles\app.ico, DeepCarveSetup.csproj), or null.</summary>
        public static Icon AppIcon()
        {
            if (_icon != null) return _icon;
            try { return _icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { return null; }
        }

        /// <summary>The fonts of the setup windows (Segoe UI, as Windows 10 and 11 use).</summary>
        public static Font Text(float size = 10f, FontStyle style = FontStyle.Regular) => new Font("Segoe UI", size, style);
        public static Font Strong(float size = 10f) => new Font("Segoe UI Semibold", size);

        /// <summary>The DeepCarve lockup as in the pages' top bar (ui\app.css: mark 20 px, word 16 px, 6 px apart), the mark
        /// <paramref name="markHeight"/> tall, left edge at <paramref name="x"/>, centred on <paramref name="midY"/>. Its width.</summary>
        public static float DrawLockup(Graphics g, float x, float midY, float markHeight)
        {
            var wordHeight = markHeight * 0.8f;
            var markWidth = (float)(markHeight * MarkWidth / MarkHeight);
            var wordWidth = (float)(wordHeight * WordWidth / WordHeight);
            var gap = markHeight * 0.3f;
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                DrawParts(g, Mark, MarkHeight, x, midY - markHeight / 2f, markHeight);
                DrawParts(g, Word, WordHeight, x + markWidth + gap, midY - wordHeight / 2f, wordHeight);
            }
            finally { g.SmoothingMode = oldMode; }
            return markWidth + gap + wordWidth;
        }

        /// <summary>The wave mark alone (<paramref name="word"/>: the wordmark alone), <paramref name="height"/> tall, its top
        /// left at <paramref name="x"/>, <paramref name="y"/>. Its width. For the registration setup's still welcome.</summary>
        public static float DrawAlone(Graphics g, bool word, float x, float y, float height)
        {
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try { DrawParts(g, word ? Word : Mark, word ? WordHeight : MarkHeight, x, y, height); }
            finally { g.SmoothingMode = oldMode; }
            return (float)(height * (word ? WordWidth / WordHeight : MarkWidth / MarkHeight));
        }

        /// <summary>The width <see cref="DrawLockup"/> takes.</summary>
        public static float LockupWidth(float markHeight)
            => (float)(markHeight * MarkWidth / MarkHeight) + markHeight * 0.3f + (float)(markHeight * 0.8f * WordWidth / WordHeight);

        private static void DrawParts(Graphics g, Part[] parts, double drawingHeight, float x, float y, float height)
        {
            var k = (float)(height / drawingHeight);
            var state = g.Save();
            try
            {
                g.TranslateTransform(x, y);
                g.ScaleTransform(k, k);
                foreach (var p in parts)
                {
                    try
                    {
                        using (var path = p.Path())
                        using (var brush = new LinearGradientBrush(new PointF((float)p.X1, (float)p.Y1), new PointF((float)p.X2, (float)p.Y2 + 0.01f), ColorTranslator.FromHtml(p.From), ColorTranslator.FromHtml(p.To)))
                        {
                            brush.WrapMode = WrapMode.TileFlipXY;
                            g.FillPath(brush, path);
                        }
                    }
                    catch { /* a part that does not draw is left out; setup never stops for the logo */ }
                }
            }
            finally { g.Restore(state); }
        }

        /// <summary>A rectangle with round corners.</summary>
        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            var d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---- the logo: the same drawings as the DeepCarve Tools toolbar (src\DeepCarveForCorel\Workspace\DeepCarveLogo.cs,
        // from ui\assets\mark-blue.svg and ui\assets\wordmark-accent.svg), copied here because setup is a Windows Forms
        // program without the add-on. Change both together.

        /// <summary>One filled path with a vertical gradient given in the drawing's own coordinates.</summary>
        internal sealed class Part
        {
            public readonly double X1, Y1, X2, Y2;
            public readonly string From, To, Data;
            public Part(double x1, double y1, double x2, double y2, string from, string to, string data)
            { X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; From = from; To = to; Data = data; }

            /// <summary>The path data (SVG path commands M L H V C S Z, upper and lower case, after WPF's "F1") as a GDI+ path.</summary>
            public GraphicsPath Path()
            {
                var path = new GraphicsPath(FillMode.Winding);
                var d = Data.StartsWith("F1 ", StringComparison.Ordinal) ? Data.Substring(3) : Data;
                int i = 0;
                char cmd = ' ';
                PointF cur = PointF.Empty, start = PointF.Empty, lastCtrl = PointF.Empty;
                bool lastWasCurve = false;
                var figure = new List<PointF>();
                void Flush(bool close)
                {
                    if (figure.Count > 1) { path.StartFigure(); path.AddBeziers(figure.ToArray()); if (close) path.CloseFigure(); }
                    figure.Clear();
                }
                // every segment is kept as a cubic Bezier (a line is one whose control points lie on it)
                void LineTo(PointF p)
                {
                    if (figure.Count == 0) figure.Add(cur);
                    figure.Add(cur); figure.Add(p); figure.Add(p);
                    cur = p;
                }
                void CurveTo(PointF c1, PointF c2, PointF p)
                {
                    if (figure.Count == 0) figure.Add(cur);
                    figure.Add(c1); figure.Add(c2); figure.Add(p);
                    cur = p; lastCtrl = c2;
                }
                float Num()
                {
                    while (i < d.Length && (d[i] == ' ' || d[i] == ',')) i++;
                    int s = i;
                    if (i < d.Length && (d[i] == '-' || d[i] == '+')) i++;
                    bool dot = false;
                    while (i < d.Length && (char.IsDigit(d[i]) || (d[i] == '.' && !dot)))
                    {
                        if (d[i] == '.') dot = true;
                        i++;
                    }
                    if (i < d.Length && (d[i] == 'e' || d[i] == 'E')) { i++; if (i < d.Length && (d[i] == '-' || d[i] == '+')) i++; while (i < d.Length && char.IsDigit(d[i])) i++; }
                    return float.Parse(d.Substring(s, i - s), NumberStyles.Float, CultureInfo.InvariantCulture);
                }
                bool NumberNext()
                {
                    while (i < d.Length && (d[i] == ' ' || d[i] == ',')) i++;
                    return i < d.Length && (char.IsDigit(d[i]) || d[i] == '-' || d[i] == '+' || d[i] == '.');
                }
                while (true)
                {
                    while (i < d.Length && (d[i] == ' ' || d[i] == ',')) i++;
                    if (i >= d.Length) break;
                    if (char.IsLetter(d[i])) cmd = d[i++];
                    else if (!NumberNext()) break;
                    bool rel = char.IsLower(cmd);
                    float ox = rel ? cur.X : 0, oy = rel ? cur.Y : 0;
                    bool curve = false;
                    switch (char.ToUpperInvariant(cmd))
                    {
                        case 'M':
                            Flush(false);
                            cur = start = new PointF(ox + Num(), oy + Num());
                            cmd = rel ? 'l' : 'L';   // more pairs after a move are lines
                            break;
                        case 'L': LineTo(new PointF(ox + Num(), oy + Num())); break;
                        case 'H': LineTo(new PointF((rel ? cur.X : 0) + Num(), cur.Y)); break;
                        case 'V': LineTo(new PointF(cur.X, (rel ? cur.Y : 0) + Num())); break;
                        case 'C':
                        {
                            var c1 = new PointF(ox + Num(), oy + Num());
                            var c2 = new PointF(ox + Num(), oy + Num());
                            CurveTo(c1, c2, new PointF(ox + Num(), oy + Num()));
                            curve = true;
                            break;
                        }
                        case 'S':
                        {
                            var c1 = lastWasCurve ? new PointF(2 * cur.X - lastCtrl.X, 2 * cur.Y - lastCtrl.Y) : cur;
                            var c2 = new PointF(ox + Num(), oy + Num());
                            CurveTo(c1, c2, new PointF(ox + Num(), oy + Num()));
                            curve = true;
                            break;
                        }
                        case 'Z':
                            if (figure.Count > 0 && (cur.X != start.X || cur.Y != start.Y)) LineTo(start);
                            Flush(true);
                            cur = start;
                            break;
                        default:
                            throw new FormatException("path command " + cmd);
                    }
                    lastWasCurve = curve;
                }
                Flush(false);
                return path;
            }
        }

        internal const double MarkWidth = 337.53, MarkHeight = 294.71;
        internal const double WordWidth = 1688.05, WordHeight = 317.58;

        internal static readonly Part[] Mark =
        {
            new Part(115.56, 248.59, 115.56, 294.93, "#a7c9f1", "#bcd9f6",
                "F1 M0,293.15c17.41-3.42,35.87-5.16,54.58-5.22,21.63,0,42.95,2.3,62.66,6.78h114c-17.16-4.1-33.07-9.88-46.75-17.22-36.86-19.83-83.98-29.15-129.98-29.09-18.21,0-36.68,1.49-54.52,4.54v40.22Z"),
            new Part(168.53, 83.36, 168.53, 178.44, "#01498f", "#0154a7",
                "F1 M0,128.05c17.41-3.54,35.87-5.41,54.58-5.41,41.21,0,81.31,8.76,110.9,25.24,36.92,20.64,83.98,30.4,130.04,30.4,13.99,0,28.1-.93,42.02-2.74v-39.97c-13.61,2.05-27.72,3.17-42.02,3.17-41.09,0-81.12-8.83-110.71-25.36-36.92-20.64-84.1-30.33-130.23-30.27-18.21,0-36.68,1.55-54.52,4.72v40.28H0v-.06Z"),
            new Part(168.94, 0.01, 168.94, 93.19, "#01264e", "#013264",
                "F1 M0,44.76c17.41-3.42,35.87-5.16,54.58-5.22,41.34,0,81.56,8.45,111.14,24.37,36.86,19.83,83.86,29.22,129.73,29.22,13.99,0,28.1-.87,42.02-2.67v-39.91c-13.61,1.99-27.72,3.05-42.02,3.05-41.21,0-81.37-8.52-111.02-24.49C147.63,9.26,100.51,0,54.52,0,36.3,0,17.9,1.49,0,4.54v40.22Z"),
            new Part(168.53, 165.65, 168.53, 260.73, "#2765a4", "#2b72b9",
                "F1 M0,210.35c17.41-3.54,35.87-5.41,54.58-5.41,41.21,0,81.31,8.76,110.9,25.24,36.92,20.64,83.98,30.4,130.04,30.4,13.99,0,28.1-.93,42.02-2.74v-39.97c-13.61,2.05-27.72,3.17-42.02,3.17-41.09,0-81.12-8.83-110.71-25.36-36.92-20.64-84.1-30.33-130.23-30.27-18.21,0-36.68,1.55-54.52,4.72v40.28H0v-.06Z"),
        };
        internal static readonly Part[] Word =
        {
            new Part(101.03, 3.21, 101.03, 248.9, "#003378", "#01264e",
                "F1 M188.16,60.11c-9.45-18.34-22.94-32.39-40.53-42.21-17.47-9.76-38.42-14.67-62.78-14.67H0v245.54h83.36c24.93,0,46.25-4.91,63.96-14.67,17.78-9.88,31.39-23.99,40.84-42.33,9.45-18.46,14.17-40.4,14.17-65.89s-4.72-47.43-14.17-65.77ZM149.62,172.81c-5.72,12.49-14.36,21.94-25.86,28.16-11.44,6.15-25.67,9.2-42.7,9.2h-36.55V41.83h37.73c16.72,0,30.71,3.11,42.02,9.39,11.31,6.15,19.83,15.42,25.55,27.85s8.58,28.03,8.58,46.81-2.92,34.44-8.76,46.93Z"),
            new Part(691.04, 62.34, 691.04, 317.51, "#003378", "#01264e",
                "F1 M767.56,105.05c-6.71-14.05-15.79-24.74-27.16-31.95-11.44-7.27-24.24-10.88-38.42-10.88-10.88,0-19.83,1.8-26.85,5.41-6.9,3.61-12.43,8.02-16.47,13.18-4.04,5.04-7.21,9.76-9.39,14.17h-2.61v-32.82h-42.52v255.42h43.33v-98.03h1.8c2.18,4.48,5.41,9.26,9.57,14.36,4.29,4.97,9.88,9.2,16.78,12.87,7.02,3.54,15.79,5.28,26.17,5.28,14.48,0,27.48-3.67,38.91-11.06,11.56-7.46,20.58-18.28,27.16-32.45,6.59-14.17,9.88-31.39,9.88-51.59s-3.42-37.86-10.19-51.9ZM740.96,187.66c-3.29,9.01-8.21,16.1-14.67,21.26-6.4,5.16-14.36,7.77-23.87,7.77s-17.09-2.49-23.56-7.4c-6.46-5.04-11.44-12-14.86-20.95-3.29-9.01-4.91-19.46-4.91-31.33s1.62-22.38,4.91-31.14c3.42-8.89,8.27-15.79,14.67-20.58,6.46-4.85,14.42-7.27,23.75-7.27s17.65,2.55,24.06,7.58c6.34,5.04,11.19,12,14.48,20.95,3.29,8.89,4.91,19.08,4.91,30.46s-1.68,21.63-4.91,30.65h0Z"),
            new Part(905.08, 0.04, 905.08, 252.04, "#2766a6", "#014a91",
                "F1 M909.42,252.06c-21.51,0-40.84-4.97-57.81-14.98-16.91-10.01-30.27-24.37-40.03-43.2-9.7-18.77-14.48-41.34-14.48-67.69s4.91-49.11,14.67-67.88c9.88-18.9,23.31-33.32,40.22-43.33,17.03-10.01,36.18-14.98,57.5-14.98,13.49,0,26.17,1.93,37.92,5.78,11.87,3.85,22.38,9.51,31.64,16.97,9.26,7.34,16.78,16.41,22.56,27.16,5.91,10.63,9.82,22.81,11.69,36.43h-44.82c-1.18-7.46-3.54-14.05-7.09-19.77-3.42-5.72-7.71-10.57-12.87-14.48-5.04-4.04-10.82-7.09-17.28-9.08-6.46-2.11-13.43-3.11-20.95-3.11-13.43,0-25.24,3.36-35.56,10.07-10.32,6.59-18.4,16.35-24.24,29.34-5.84,12.87-8.7,28.53-8.7,46.93s2.92,34.44,8.7,47.3c5.91,12.74,13.99,22.44,24.24,29.03,10.32,6.46,22.13,9.7,35.43,9.7,7.33,0,14.23-.93,20.58-2.8,6.4-1.99,12.12-4.91,17.28-8.7,5.28-3.98,9.63-8.7,12.99-14.17,3.54-5.59,5.97-12.06,7.4-19.27h44.82c-1.62,11.75-5.28,22.81-10.88,33.13-5.47,10.19-12.74,19.21-21.76,27.04-8.89,7.71-19.33,13.74-31.33,18.15-12,4.41-25.3,6.59-39.85,6.59v-.19Z"),
            new Part(1110.66, 62.34, 1110.66, 252.43, "#2766a6", "#014a91",
                "F1 M1183.42,95.04c-4.41-8.14-10.26-14.61-17.65-19.46-7.33-4.85-15.42-8.27-24.24-10.19-8.76-2.11-17.59-3.11-26.36-3.11-12.87,0-24.62,1.93-35.25,5.78-10.57,3.73-19.52,9.39-26.85,16.97-7.33,7.46-12.62,16.78-15.79,28.03l40.34,5.78c2.18-6.28,6.4-11.69,12.49-16.29,6.28-4.6,14.73-6.9,25.36-6.9,10.07,0,17.78,2.49,23.06,7.4,5.28,4.97,7.89,11.87,7.89,20.76v.81c0,4.16-1.55,7.27-4.6,9.2-2.98,1.99-7.83,3.42-14.48,4.29-6.71.87-15.48,1.93-26.36,3.11-8.89.87-17.53,2.42-25.86,4.6-8.33,2.11-15.85,5.16-22.56,9.2-6.59,4.04-11.81,9.51-15.66,16.29-3.85,6.84-5.78,15.35-5.78,25.73,0,12.06,2.67,22.25,8.08,30.46,5.41,8.27,12.74,14.48,22.07,18.77,9.32,4.16,19.89,6.28,31.64,6.28,9.63,0,18.03-1.37,25.05-4.1,7.15-2.74,13.05-6.34,17.78-10.69,4.85-4.48,8.58-9.26,11.19-14.36h1.31v25.36h41.71v-123.27c0-12.18-2.18-22.38-6.59-30.46h.06ZM1134.38,182.69c0,6.84-1.74,13.12-5.28,18.96-3.54,5.72-8.45,10.32-14.86,13.86-6.34,3.42-13.92,5.1-22.75,5.1s-16.41-2.05-22.25-6.09c-5.84-4.04-8.7-10.13-8.7-18.15,0-5.59,1.49-10.13,4.48-13.68,2.98-3.54,6.96-6.28,12-8.27,5.16-2.11,11-3.54,17.47-4.48,2.86-.31,6.22-.75,10.07-1.31,3.98-.56,7.96-1.18,12-1.99,4.04-.75,7.71-1.62,10.88-2.49,3.17-.99,5.47-2.05,6.9-3.11v21.57l.06.06Z"),
            new Part(1274.61, 61.86, 1274.61, 248.78, "#2766a6", "#014a91",
                "F1 M1222.15,248.77V62.22h42.02v33.26h0c3.29-10.75,11.06-19.02,19.27-24.74,8.27-5.84,17.65-8.76,28.16-8.76,2.3,0,4.91.12,7.89.31,3.05.25,5.59.5,7.58.81v39.85c-1.86-.68-4.79-1.18-8.7-1.62-3.98-.44-7.77-.68-11.38-.68-8.02,0-15.17,1.68-21.45,5.1s-11.19,8.08-14.86,13.99c-3.54,5.91-5.28,12.87-5.28,20.76v108.1h-43.33l.06.19Z"),
            new Part(1427.13, 62.31, 1427.13, 248.67, "#2766a6", "#014a91",
                "F1 M1516.79,62.16 L1451.15,248.71 L1403.04,248.71 L1337.64,62.16 L1383.95,62.16 L1426.66,201.4 L1428.59,201.4 L1470.98,62.16 L1516.79,62.16 Z"),
            new Part(1602.41, 62.27, 1602.41, 252.3, "#2766a6", "#014a91",
                "F1 M1643.1,199.47c-1.74,3.23-3.67,6.15-6.22,8.64-3.61,3.54-8.02,6.15-13.18,7.89-5.04,1.74-10.63,2.61-16.78,2.61-9.45,0-17.72-2.11-24.86-6.28-7.02-4.16-12.56-10.19-16.47-18.15-3.48-7.21-5.28-15.79-5.59-25.55h128.05v-13.49c0-16.16-2.24-30.02-6.78-41.71-4.48-11.75-10.69-21.45-18.65-29.03-7.77-7.58-16.78-13.18-27.04-16.78-10.13-3.61-20.82-5.41-32.14-5.41-17.59,0-32.82,4.04-45.81,12.06-12.99,8.02-23,19.21-30.15,33.63-7.15,14.3-10.69,30.89-10.69,49.92s3.54,35.93,10.69,50.1c7.27,14.17,17.59,25.18,30.96,32.95,13.43,7.71,29.34,11.56,47.8,11.56,14.3,0,26.92-2.11,37.92-6.4,11.06-4.41,20.14-10.57,27.16-18.46,7.15-8.02,12-17.34,14.67-28.03h-42.89v-.06ZM1579.89,102.63c6.59-4.41,14.55-6.59,23.87-6.59s17.16,2.18,23.37,6.59c6.28,4.41,11,10.51,14.17,18.28,2.3,5.47,3.73,11.75,4.35,18.65h-85.66c.56-6.9,2.18-13.3,4.85-19.08,3.42-7.46,8.39-13.43,14.98-17.78l.06-.06Z"),
            new Part(494.61, 62.27, 494.61, 252.3, "#003378", "#01264e",
                "F1 M535.14,199.47c-1.74,3.23-3.67,6.15-6.22,8.64-3.61,3.54-8.02,6.15-13.18,7.89-5.04,1.74-10.63,2.61-16.78,2.61-9.45,0-17.72-2.11-24.86-6.28-7.02-4.16-12.56-10.19-16.47-18.15-3.48-7.21-5.28-15.79-5.59-25.55h128.05v-13.49c0-16.16-2.24-30.02-6.78-41.71-4.48-11.75-10.69-21.45-18.59-29.03-7.83-7.58-16.78-13.18-27.04-16.78-10.13-3.61-20.82-5.41-32.14-5.41-17.59,0-32.82,4.04-45.81,12.06-12.93,8.02-23,19.21-30.15,33.63-7.15,14.3-10.69,30.89-10.69,49.92s3.61,35.93,10.69,50.1c7.27,14.17,17.59,25.18,30.96,32.95,13.43,7.71,29.34,11.56,47.8,11.56,14.3,0,26.92-2.11,37.92-6.4,11.06-4.41,20.14-10.57,27.16-18.46,7.15-8.02,12-17.34,14.67-28.03h-42.89l-.06-.06ZM471.93,102.63c6.59-4.41,14.55-6.59,23.87-6.59s17.16,2.18,23.37,6.59c6.28,4.41,11,10.51,14.17,18.28,2.3,5.47,3.73,11.75,4.35,18.65h-85.66c.56-6.9,2.18-13.3,4.85-19.08,3.42-7.46,8.39-13.43,14.98-17.78l.06-.06Z"),
            new Part(307.55, 62.27, 307.55, 252.3, "#003378", "#01264e",
                "F1 M348.29,199.47c-1.74,3.23-3.67,6.15-6.22,8.64-3.61,3.54-8.02,6.15-13.18,7.89-5.04,1.74-10.63,2.61-16.78,2.61-9.45,0-17.72-2.11-24.86-6.28-7.02-4.16-12.49-10.19-16.47-18.15-3.48-7.21-5.28-15.79-5.59-25.55h128.05v-13.49c0-16.16-2.24-30.02-6.78-41.71-4.48-11.75-10.69-21.45-18.59-29.03-7.83-7.58-16.78-13.18-27.04-16.78-10.13-3.61-20.82-5.41-32.14-5.41-17.59,0-32.82,4.04-45.81,12.06-12.93,8.02-23,19.21-30.15,33.63-7.15,14.3-10.69,30.89-10.69,49.92s3.61,35.93,10.69,50.1c7.27,14.17,17.59,25.18,30.96,32.95,13.43,7.71,29.34,11.56,47.8,11.56,14.3,0,26.92-2.11,37.92-6.4,11.06-4.41,20.14-10.57,27.16-18.46,7.15-8.02,12-17.34,14.67-28.03h-42.89l-.06-.06ZM285.07,102.63c6.59-4.41,14.55-6.59,23.87-6.59s17.16,2.18,23.43,6.59c6.28,4.41,11,10.51,14.17,18.28,2.3,5.47,3.73,11.75,4.35,18.65h-85.66c.56-6.9,2.18-13.3,4.85-19.08,3.42-7.46,8.39-13.43,14.98-17.78v-.06Z"),
        };
    }

    /// <summary>
    /// The header of every setup window: the DeepCarve lockup on white, the product line and the setup's version at the
    /// right, and a navy line under it.
    /// </summary>
    internal sealed class BrandHeader : Control
    {
        private string _line;

        /// <param name="line">The words at the right ("Setup", "Registration setup").</param>
        public BrandHeader(string line)
        {
            _line = line;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Dock = DockStyle.Top;
            Height = 76;
            TabStop = false;
            AccessibleName = "DeepCarve for CorelDRAW " + line + " " + Brand.Version;
        }

        public string Line { get => _line; set { _line = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var s = Brand.Scale(this);
            g.Clear(Color.White);
            float pad = 28 * s, bar = 4 * s;
            float mid = (Height - bar) / 2f;
            var w = Brand.DrawLockup(g, pad, mid, 30 * s);
            // "for CorelDRAW" under the word mark's baseline side, then the setup's own line and version at the right
            using (var small = Brand.Text(9f))
            using (var strong = Brand.Strong(10.5f))
            {
                var right = new Rectangle((int)(pad + w + 12 * s), 0, (int)(Width - pad - (pad + w + 12 * s)), (int)(Height - bar));
                var top = new Rectangle(right.X, right.Y, right.Width, right.Height / 2 + (int)(1 * s));
                var bottom = new Rectangle(right.X, right.Y + right.Height / 2 + (int)(2 * s), right.Width, right.Height / 2);
                var product = "for CorelDRAW 2026  ·  version " + Brand.Version;
                if (TextRenderer.MeasureText(g, product, small).Width <= right.Width)
                {
                    TextRenderer.DrawText(g, _line, strong, top, Brand.Navy, TextFormatFlags.Right | TextFormatFlags.Bottom | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(g, product, small, bottom, Brand.Muted, TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                }
                else   // a narrow window (the sign-in): only its own line
                    TextRenderer.DrawText(g, _line, strong, right, Brand.Navy, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            using (var b = new SolidBrush(Brand.Navy)) g.FillRectangle(b, 0, Height - bar, Width, bar);
        }
    }

    /// <summary>The steps of a setup in a row (Register, Download, Install, Done): done ones ticked, the one being worked
    /// on in navy, a stopped one in red, the ones to come in gray.</summary>
    internal sealed class StepBar : Control
    {
        private string[] _steps;
        private int _current;
        private bool _stopped;

        public StepBar(params string[] steps)
        {
            _steps = steps;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Brand.Soft;
            Dock = DockStyle.Top;
            Height = 70;
            TabStop = false;
            Tell();
        }

        /// <summary>The step being worked on (0 is the first; the count of steps: all done).</summary>
        public int Current { get => _current; set { _current = Math.Max(0, Math.Min(_steps.Length, value)); Invalidate(); Tell(); } }
        /// <summary>The current step stopped with a problem.</summary>
        public bool Stopped { get => _stopped; set { _stopped = value; Invalidate(); Tell(); } }
        public string[] Steps { get => _steps; set { _steps = value; Invalidate(); Tell(); } }

        private void Tell()
        {
            AccessibleName = "Steps: " + string.Join(", ", _steps) + ". " +
                             (_current >= _steps.Length ? "All done." : "Now: " + _steps[_current] + (_stopped ? " (stopped)." : "."));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var s = Brand.Scale(this);
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int n = _steps.Length;
            if (n == 0) return;
            float pad = 28 * s, dia = 24 * s;
            float slot = (Width - 2 * pad) / n;
            float cy = 12 * s + dia / 2f;
            using (var lineDone = new Pen(Brand.Navy, 2 * s))
            using (var lineTodo = new Pen(Brand.Line, 2 * s))
            using (var num = Brand.Strong(9f))
            using (var label = Brand.Text(9f))
            using (var labelNow = Brand.Strong(9f))
            {
                for (int i = 0; i < n - 1; i++)
                {
                    float x1 = pad + slot * (i + 0.5f) + dia / 2f + 6 * s, x2 = pad + slot * (i + 1.5f) - dia / 2f - 6 * s;
                    g.DrawLine(i < _current ? lineDone : lineTodo, x1, cy, x2, cy);
                }
                for (int i = 0; i < n; i++)
                {
                    float cx = pad + slot * (i + 0.5f);
                    var circle = new RectangleF(cx - dia / 2f, cy - dia / 2f, dia, dia);
                    bool done = i < _current, now = i == _current, bad = now && _stopped;
                    var fill = bad ? Brand.Bad : done || now ? Brand.Navy : Color.White;
                    using (var b = new SolidBrush(fill)) g.FillEllipse(b, circle);
                    if (!done && !now) using (var p = new Pen(Brand.Disabled, 1.5f * s)) g.DrawEllipse(p, circle);
                    if (done)
                    {
                        using (var p = new Pen(Color.White, 2.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(p, new[] { new PointF(cx - 5.5f * s, cy + 0.2f * s), new PointF(cx - 1.5f * s, cy + 4f * s), new PointF(cx + 5.5f * s, cy - 4f * s) });
                    }
                    else
                    {
                        var text = bad ? "!" : (i + 1).ToString(CultureInfo.InvariantCulture);
                        TextRenderer.DrawText(g, text, num, Rectangle.Round(circle), now ? Color.White : Brand.Muted,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    }
                    var lr = new Rectangle((int)(cx - slot / 2f), (int)(cy + dia / 2f + 4 * s), (int)slot, (int)(20 * s));
                    TextRenderer.DrawText(g, _steps[i], now ? labelNow : label, lr, bad ? Brand.Bad : now ? Brand.Navy : done ? Brand.Ink : Brand.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                }
            }
            using (var p = new Pen(Brand.Line, 1)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    /// <summary>A setup button in the DeepCarve style: navy (the main action) or white with a navy edge.</summary>
    internal sealed class BrandButton : Button
    {
        private bool _hover, _down;

        public BrandButton(string text, bool primary)
        {
            Text = text;
            Primary = primary;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = Brand.Strong(10f);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(22, 6, 22, 6);
            MinimumSize = new Size(110, 36);
            Cursor = Cursors.Hand;
        }

        public bool Primary { get; set; }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var s = Brand.Scale(this);
            g.Clear(Parent?.BackColor ?? Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, edge, text;
            if (!Enabled) { fill = Primary ? Brand.Disabled : Color.White; edge = Brand.Disabled; text = Primary ? Color.White : Brand.Muted; }
            else if (Primary) { fill = _down || _hover ? Brand.NavyHover : Brand.Navy; edge = fill; text = Color.White; }
            else { fill = _down ? Brand.NavySoft : _hover ? Brand.Soft : Color.White; edge = Brand.Navy; text = Brand.Navy; }
            using (var path = Brand.Rounded(r, 6 * s))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(edge, Math.Max(1f, s))) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues)
                using (var p = new Pen(Primary ? Color.White : Brand.Navy, 1) { DashStyle = DashStyle.Dot })
                using (var path = Brand.Rounded(new RectangleF(3 * s, 3 * s, Width - 6 * s - 1, Height - 6 * s - 1), 4 * s))
                    g.DrawPath(p, path);
        }
    }
}
