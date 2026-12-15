using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks of shape carving's pure part (ShapeCarvePure) without CorelDRAW (tools\check-build.ps1 runs
    /// <see cref="SelfTest"/>): the areas inside the black lines, the depth of each form, the stages, the outlines, the tags,
    /// the colour code and the heatmap addresses. Writes nothing anywhere.
    /// </summary>
    internal static class ShapeCarveSelfTest
    {
        internal static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); }
            try { Areas(Check); } catch (Exception ex) { bad.Add("areas: " + ex.Message); }
            try { Forms(Check); } catch (Exception ex) { bad.Add("forms: " + ex.Message); }
            try { Stages(Check); } catch (Exception ex) { bad.Add("stages: " + ex.Message); }
            try { Outlines(Check); } catch (Exception ex) { bad.Add("outlines: " + ex.Message); }
            try { Tags(Check); } catch (Exception ex) { bad.Add("tags: " + ex.Message); }
            try { Codes(Check); } catch (Exception ex) { bad.Add("colour code: " + ex.Message); }
            try { Files(Check); } catch (Exception ex) { bad.Add("files: " + ex.Message); }
            return bad;
        }

        // a ring of black (a square outline) with a black bar across the middle: two white areas inside, white outside
        private static bool[] TwoRooms(int w, int h)
        {
            var b = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool ring = (x >= 4 && x <= w - 5 && (y == 4 || y == 5 || y == h - 5 || y == h - 6)) || (y >= 4 && y <= h - 5 && (x == 4 || x == 5 || x == w - 5 || x == w - 6));
                    bool bar = y >= 4 && y <= h - 5 && x >= w / 2 - 1 && x <= w / 2;
                    b[y * w + x] = ring || bar;
                }
            return b;
        }

        private static void Areas(Action<bool, string> check)
        {
            int w = 40, h = 30;
            var lab = ShapeCarvePure.Areas(TwoRooms(w, h), w, h, 4, out int n);
            check(n == 2, "two white areas inside the black lines (got " + n + ")");
            check(lab[0] == 0 && lab[w * h - 1] == 0, "white touching the border is the face, not an area");
            check(lab[15 * w + 10] != 0 && lab[15 * w + 30] != 0 && lab[15 * w + 10] != lab[15 * w + 30], "the two rooms are two areas");
            check(lab[4 * w + 10] == 0, "a black line is not an area");
            // a speck smaller than the least is left out
            var lab2 = ShapeCarvePure.Areas(TwoRooms(w, h), w, h, 10000, out int n2);
            check(n2 == 0 && lab2.All(v => v == 0), "areas under the least size are left out");
            // nothing black: no area (all white touches the border)
            ShapeCarvePure.Areas(new bool[w * h], w, h, 1, out int n3);
            check(n3 == 0, "an all-white picture has no area");
            check(ShapeCarvePure.PpiFor(8, 4) == 125 && ShapeCarvePure.PpiFor(0.5, 0.5) == ShapeCarvePure.MaxPpi && ShapeCarvePure.PpiFor(100, 10) == ShapeCarvePure.MinPpi, "picture resolution");
            check(ShapeCarvePure.MinPx(100) == 50, "least area in pixels at 100 ppi");
        }

        private static int[] Room(int w, int h)
        {
            // one area: the whole picture but a 1-pixel frame
            var lab = new int[w * h];
            for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++) lab[y * w + x] = 1;
            return lab;
        }

        private static void Forms(Action<bool, string> check)
        {
            int w = 41, h = 41;
            var lab = Room(w, h);
            int mid = 20 * w + 20, near = 20 * w + 1;
            float[] D(ShapeCarvePure.Form f) => ShapeCarvePure.Depths(lab, w, h, 1, i => f);
            // radial (owner 2026-12-15): deepest in the middle, the face at the black line
            var r = D(new ShapeCarvePure.Form { Kind = ShapeCarvePure.Radial });
            check(Math.Abs(r[mid] - 1) < 1e-6 && r[near] < 0.4, "radial: deepest in the middle (" + r[mid] + "), near the face at the line (" + r[near] + ")");
            check(r[0] == 0, "off the areas: 0");
            // reverse radial: deepest at the black line, the face in the middle
            var rr = D(new ShapeCarvePure.Form { Kind = ShapeCarvePure.Reverse });
            check(rr[mid] < 1e-6 && rr[near] > 0.6, "reverse radial: the face in the middle (" + rr[mid] + "), deep at the line (" + rr[near] + ")");
            // the default is radial
            var df = ShapeCarvePure.Depths(lab, w, h, 1, i => null);
            check(Math.Abs(df[mid] - r[mid]) < 1e-6 && Math.Abs(df[near] - r[near]) < 1e-6, "no form: radial");
            // slope, 0 degrees: deep on the right, the face on the left
            var s0 = D(new ShapeCarvePure.Form { Kind = ShapeCarvePure.Slope, Angle = 0 });
            check(s0[20 * w + 39] > 0.99 && s0[20 * w + 1] < 0.01 && Math.Abs(s0[mid] - 0.5) < 0.03, "slope 0: deep on the right, the face on the left");
            // slope, 90 degrees: deep at the TOP (up the drawing; row 0 is the top)
            var s90 = D(new ShapeCarvePure.Form { Kind = ShapeCarvePure.Slope, Angle = 90 });
            check(s90[1 * w + 20] > 0.99 && s90[39 * w + 20] < 0.01, "slope 90: deep at the top");
            // ripples: two of them, deep at both ends and in the middle, shallow between, never above the floor
            var rp = D(new ShapeCarvePure.Form { Kind = ShapeCarvePure.Ripples, Angle = 0, Count = 2 });
            check(rp[20 * w + 1] > 0.99 && rp[mid] > 0.99 && rp[20 * w + 39] > 0.99, "ripples: deep at both ends and the middle");
            check(Math.Abs(rp[20 * w + 10] - ShapeCarvePure.RippleFloor) < 0.03 && rp.Where((v, i) => lab[i] > 0).Min() >= ShapeCarvePure.RippleFloor - 1e-6, "ripples: shallowest at the floor");
            var rpf = D(new ShapeCarvePure.Form { Kind = ShapeCarvePure.Ripples, Angle = 0, Count = 2, Flip = true });
            check(Math.Abs(rpf[20 * w + 1] - ShapeCarvePure.RippleFloor) < 0.03, "ripples flipped: start shallow");
            // along its length: an L-shaped stem, deep at one end, the face at the other, following the bend
            int W = 30, H = 30;
            var L = new int[W * H];
            for (int y = 2; y < 28; y++) for (int x = 2; x < 6; x++) L[y * W + x] = 1;     // the upright
            for (int y = 24; y < 28; y++) for (int x = 2; x < 28; x++) L[y * W + x] = 1;   // the foot
            var len = ShapeCarvePure.Depths(L, W, H, 1, i => new ShapeCarvePure.Form { Kind = ShapeCarvePure.Length });
            double top = len[2 * W + 3], toe = len[25 * W + 27], bend = len[25 * W + 4];
            check((top > 0.9 && toe < 0.1) || (toe > 0.9 && top < 0.1), "along its length: one end deep, the other at the face (" + top + ", " + toe + ")");
            check(bend > 0.3 && bend < 0.7, "along its length: the bend half way (" + bend + ")");
            var lenF = ShapeCarvePure.Depths(L, W, H, 1, i => new ShapeCarvePure.Form { Kind = ShapeCarvePure.Length, Flip = true });
            check(Math.Abs(lenF[2 * W + 3] - (1 - top)) < 0.02, "along its length, flipped: the other end deep");
            // flip deep side
            var f1 = new ShapeCarvePure.Form { Kind = ShapeCarvePure.Radial }; f1.Flipped();
            var f2 = new ShapeCarvePure.Form { Kind = ShapeCarvePure.Slope, Angle = 30 }; f2.Flipped();
            var f3 = new ShapeCarvePure.Form { Kind = ShapeCarvePure.Length }; f3.Flipped();
            check(f1.Kind == ShapeCarvePure.Reverse && Math.Abs(f2.Angle - 210) < 1e-9 && f3.Flip, "flip deep side");
            check(ShapeCarvePure.Gray(1) == 0 && ShapeCarvePure.Gray(0) == 255 && ShapeCarvePure.Gray(0.5) == 128 && Math.Abs(ShapeCarvePure.FractionOf(0) - 1) < 1e-9
                  && ShapeCarvePure.FractionOf(255) == 0, "dark is deep, white is the face");
        }

        private static void Stages(Action<bool, string> check)
        {
            var f = new float[] { 0, 0.1f, 0.25f, 0.3f, 0.6f, 1f };
            var lab = new[] { 0, 1, 1, 1, 1, 1 };
            var s1 = ShapeCarvePure.Stage(f, lab, 1, 4); var s2 = ShapeCarvePure.Stage(f, lab, 2, 4); var s4 = ShapeCarvePure.Stage(f, lab, 4, 4);
            check(!s1[0] && s1.Skip(1).All(v => v), "stage 1 is every area");
            check(!s2[1] && !s2[2] && s2[3] && s2[4] && s2[5], "stage 2: deeper than a quarter");
            check(!s4[4] && s4[5], "stage 4: deeper than three quarters");
            check(Math.Abs(ShapeCarvePure.Staged(0.3, 4) - 0.5) < 1e-9 && Math.Abs(ShapeCarvePure.Staged(1, 4) - 1) < 1e-9 && ShapeCarvePure.Staged(0, 4) == 0, "the depth after the stages");
            check(ShapeCarvePure.ClampStages(0) == 1 && ShapeCarvePure.ClampStages(99) == ShapeCarvePure.MaxStages && ShapeCarvePure.ClampStages(double.NaN) == 4, "stages setting kept in range");
            check(ShapeCarvePure.ClampDepth(-1) == ShapeCarvePure.DefaultDepth && ShapeCarvePure.ClampDepth(0.25) == 0.25 && ShapeCarvePure.DefaultDepth == 0.375, "depth setting (3/8 in by default)");
        }

        private static void Outlines(Action<bool, string> check)
        {
            // a 4 x 3 block: one loop of 4 corners, area 12
            int w = 8, h = 6;
            var b = new bool[w * h];
            for (int y = 1; y < 4; y++) for (int x = 2; x < 6; x++) b[y * w + x] = true;
            var loops = ShapeCarvePure.Outlines(b, w, h);
            check(loops.Count == 1 && loops[0].Count == 4 && Math.Abs(Math.Abs(ShapeCarvePure.Area(loops[0])) - 12) < 1e-9, "a block: one loop of four corners");
            // a ring: an outer loop and a hole, areas 25 and 9
            int W = 9, H = 9;
            var r = new bool[W * H];
            for (int y = 2; y < 7; y++) for (int x = 2; x < 7; x++) r[y * W + x] = !(x >= 3 && x <= 5 && y >= 3 && y <= 5);
            var rl = ShapeCarvePure.Outlines(r, W, H);
            var areas = rl.Select(l => Math.Abs(ShapeCarvePure.Area(l))).OrderBy(a => a).ToList();
            check(rl.Count == 2 && Math.Abs(areas[0] - 9) < 1e-9 && Math.Abs(areas[1] - 25) < 1e-9, "a ring: outer loop and hole");
            // two pixels touching only at a corner: two loops
            var c = new bool[4 * 4]; c[1 * 4 + 1] = true; c[2 * 4 + 2] = true;
            check(ShapeCarvePure.Outlines(c, 4, 4).Count == 2, "pixels meeting at a corner stay apart");
            // a disc's outline simplified: far fewer points than pixel steps, area close
            int R = 30, S = 2 * R + 4;
            var disc = new bool[S * S]; int inside = 0;
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { double dx = x + 0.5 - S / 2.0, dy = y + 0.5 - S / 2.0; if (dx * dx + dy * dy <= R * R) { disc[y * S + x] = true; inside++; } }
            var dl = ShapeCarvePure.Outlines(disc, S, S, 0.75);
            check(dl.Count == 1 && dl[0].Count < 120 && Math.Abs(Math.Abs(ShapeCarvePure.Area(dl[0])) - inside) / inside < 0.03, "a disc: simplified and still its size (" + dl.FirstOrDefault()?.Count + " points)");
            check(ShapeCarvePure.Outlines(new bool[16], 4, 4).Count == 0, "nothing set: no outline");
        }

        private static void Tags(Action<bool, string> check)
        {
            var id = ShapeCarvePure.NewId();
            check(ShapeCarvePure.IsId(id) && !ShapeCarvePure.IsId("ABCDEF12") && !ShapeCarvePure.IsId("123") && !ShapeCarvePure.IsId(null), "carve ids");
            var f = new ShapeCarvePure.Form { Kind = ShapeCarvePure.Ripples, Angle = -90, Count = 3, Flip = true };
            var back = ShapeCarvePure.Form.Parse(f.ToJson(id), out var gotId);
            check(back != null && gotId == id && back.Kind == ShapeCarvePure.Ripples && Math.Abs(back.Angle - 270) < 1e-9 && back.Count == 3 && back.Flip, "a form's tag reads back");
            check(ShapeCarvePure.Form.Parse("{\"id\":\"" + id + "\",\"form\":\"spiral\"}", out _).Kind == ShapeCarvePure.Radial, "an unknown form reads as radial");
            check(ShapeCarvePure.Form.Parse("{\"form\":\"radial\"}", out _) == null && ShapeCarvePure.Form.Parse("not json", out _) == null && ShapeCarvePure.Form.Parse(null, out _) == null, "not a carve area");
            var m = new ShapeCarvePure.MapInfo { Id = id, Depth = 0.375, File = id + "-0123456789ab.png" };
            var mb = ShapeCarvePure.MapInfo.Parse(m.ToJson());
            check(mb != null && mb.Id == id && mb.File == m.File && Math.Abs(mb.Depth - 0.375) < 1e-9, "the heatmap's tag reads back");
            check(ShapeCarvePure.MapInfo.Parse("{\"id\":\"" + id + "\",\"file\":\"..\\\\x.png\"}") == null, "a heatmap tag naming another file is refused");
            check(ShapeCarvePure.StageId(ShapeCarvePure.StageJson(id, 2, 4)) == id && ShapeCarvePure.StageId("{}") == null, "a stage's tag");
            foreach (var k in ShapeCarvePure.Forms) check(!string.IsNullOrEmpty(ShapeCarvePure.Words(k)) && ShapeCarvePure.Words(k) != k, "words of " + k);
            check(ShapeCarvePure.StageLayer(3) == "Shape carve stage 3", "stage layer name");
        }

        private static void Codes(Action<bool, string> check)
        {
            foreach (var i in new[] { 1, 2, 15, 16, 224, 225, 226, 1000, ShapeCarvePure.MaxCodes })
            {
                var c = ShapeCarvePure.CodeColor(i);
                check(ShapeCarvePure.CodeOf(c[0], c[1], c[2]) == i, "area code " + i + " reads back");
                check(ShapeCarvePure.CodeOf(c[0] + 5, c[1] - 5, c[2] + 3) == i, "area code " + i + " a little off reads back");
            }
            check(ShapeCarvePure.CodeOf(0, 0, 0) == 0 && ShapeCarvePure.CodeOf(255, 255, 255) == 0 && ShapeCarvePure.CodeOf(3, 100, 100) == 0, "black, white and the like are no area");
        }

        private static void Files(Action<bool, string> check)
        {
            var id = "0a1b2c3d";
            var name = ShapeCarvePure.FileName(id, new byte[] { 1, 2, 3 });
            check(ShapeCarvePure.IsFileName(name + ".png") && name.StartsWith(id + "-"), "a heatmap file name");
            check(ShapeCarvePure.FileName(id, new byte[] { 1, 2, 4 }) != name, "another picture, another name");
            var root = Path.Combine(Path.GetTempPath(), "dc-carve-check");
            const string pre = "https://dcart.local/p3art/";
            check(ShapeCarvePure.FileIn(pre + "heat/" + name + ".png", pre, root) == Path.Combine(root, name + ".png"), "a heatmap address gives its file");
            check(ShapeCarvePure.FileIn(pre + "heat/" + name + ".png?x=1", pre, root) == Path.Combine(root, name + ".png"), "a query is ignored");
            foreach (var bad in new[] { "heat/../x.png", "heat/" + name + ".jpg", "heat/x.png", "0a1b2c3d/1.png", "heat/" })
                check(ShapeCarvePure.FileIn(pre + bad, pre, root) == null, "refused: " + bad);
            check(ShapeCarvePure.FileIn("https://deepcarve.local/p3art/heat/" + name + ".png", pre, root) == null, "another host is refused");
        }
    }
}
