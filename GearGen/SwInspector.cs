// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;
using System.Globalization;
using SolidWorks.Interop.sldworks;

namespace GearGen
{
    /// <summary>アクティブな部品を測定し、計算値と照合する（読み取りのみ。画像保存を除く）。</summary>
    public static class SwInspector
    {
        public static bool Run(GearShape g, string bmp, Action<string> log)
        {
            var app = SwGearBuilder.Connect();
            var doc = (ModelDoc2)app.ActiveDoc;
            if (doc == null) throw new InvalidOperationException("部品が開かれていません。");
            log("部品: " + doc.GetTitle());
            bool ok = true;

            var f = (Feature)doc.FirstFeature();
            while (f != null)
            {
                bool warn;
                int code = f.GetErrorCode2(out warn);
                if (code != 0) { ok = false; log("  NG フィーチャー " + f.Name + " エラーコード " + code + (warn ? "（警告）" : "")); }
                CheckSketch(f, ref ok, log);
                var sub = (Feature)f.GetFirstSubFeature();
                while (sub != null) { CheckSketch(sub, ref ok, log); sub = (Feature)sub.GetNextSubFeature(); }
                f = (Feature)f.GetNextFeature();
            }

            var bodies = (object[])((PartDoc)doc).GetBodies2(0, false);
            int count = bodies == null ? 0 : bodies.Length;
            log("  ボディ数 " + count + "（期待 1）");
            if (count != 1) return false;
            var body = (Body2)bodies[0];

            double vol = ((double[])body.GetMassProperties(1.0))[3] * 1e9;
            double expect = g.SectionArea() * g.P.FaceWidth;
            double rel = (vol - expect) / expect;
            bool vOk = Math.Abs(rel) < 1e-3;
            ok &= vOk;
            log(string.Format(CultureInfo.InvariantCulture, "  {0} 体積 {1:0.0000} mm3 / 計算 {2:0.0000} mm3 / 差 {3:+0.0000%;-0.0000%}", vOk ? "ok" : "NG", vol, expect, rel));

            // 歯先の角（半径 Ra の頂点）の角度を両端面と山歯の折り返しで調べる
            foreach (double z in g.IsHerringbone ? new[] { 0.0, g.HelixWidth, g.P.FaceWidth } : new[] { 0.0, g.P.FaceWidth })
            {
                int n; double worst, worstRev;
                TipError(body, g, z, out n, out worst, out worstRev);
                // 山歯の折り返しは、ミラーした面どうしの継ぎ目で数 µm ずれる
                bool fold = g.IsHerringbone && z == g.HelixWidth;
                bool zOk = n == 2 * g.Z && worst < (fold ? 1e-3 : 1e-4);
                ok &= zOk;
                log(string.Format(CultureInfo.InvariantCulture, "  {0} z={1}: 歯先の角 {2} 個（期待 {3}）, 角度誤差 最大 {4:0.0e+0} rad（逆ねじれと仮定した場合 {5:0.0e+0}）",
                    zOk ? "ok" : "NG", z, n, 2 * g.Z, worst, worstRev));
            }

            if (bmp != null)
            {
                doc.ShowNamedView2("", 7); // 等角投影
                doc.ViewZoomtofit2();
                log("  画像保存 " + doc.SaveBMP(bmp, 1200, 900));
            }
            log(ok ? "検査 合格" : "検査 不合格");
            return ok;
        }

        /// <summary>高さ z [mm] の面にある歯先の角の数と、計算上の角度からの最大のずれ [rad]（worstRev は逆ねじれと仮定した場合）。</summary>
        public static void TipError(Body2 body, GearShape g, double z, out int n, out double worst, out double worstRev)
        {
            n = 0; worst = 0; worstRev = 0;
            Vec2 tip = g.TipPoint;
            double gamma = Math.Atan2(tip.X, tip.Y), tw = g.TwistAt(z);
            foreach (object o in (object[])body.GetVertices())
            {
                var p = (double[])((Vertex)o).GetPoint();
                double x = p[0] * 1000, y = p[1] * 1000;
                if (Math.Abs(p[2] * 1000 - z) > 1e-3 || Math.Abs(Math.Sqrt(x * x + y * y) - g.Ra) > 1e-3) continue;
                n++;
                double a = Math.Atan2(y, x);
                worst = Math.Max(worst, Err(a, tw, gamma, g.Z));
                worstRev = Math.Max(worstRev, Err(a, -tw, gamma, g.Z));
            }
        }

        static void CheckSketch(Feature f, ref bool ok, Action<string> log)
        {
            string type = f.GetTypeName2();
            if (type != "ProfileFeature" && type != "3DProfileFeature") return;
            int st = ((Sketch)f.GetSpecificFeature2()).GetConstrainedStatus(); // 3 = 完全拘束
            if (st != 3) ok = false;
            log("  " + (st == 3 ? "ok" : "NG") + " スケッチ「" + f.Name + "」 " + (st == 3 ? "完全拘束" : "拘束状態 " + st));
        }

        static double Err(double a, double twist, double gamma, int z)
        {
            double pitch = 2 * Math.PI / z, best = double.MaxValue;
            foreach (double s in new[] { gamma, -gamma })
            {
                double d = a - (Math.PI / 2 + twist + s);
                d -= pitch * Math.Round(d / pitch);
                best = Math.Min(best, Math.Abs(d));
            }
            return best;
        }
    }
}
