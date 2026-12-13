// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;
using GearGen;

// ラック工具の転がり（創成）を数値シミュレーションし、解析解の歯溝境界と比較する。
// 境界上の各点 p について  d(p) = min_φ  符号付き距離(p, 回転φでの工具歯)  を求める。
//   d ≈ 0 : 工具がちょうど触れる（正しい）
//   d < 0 : 工具が境界より深く削る（解析解が歯を残しすぎ）
//   d > 0 : 工具が届かない（解析解が削りすぎ）
static class Program
{
    static int failures = 0;

    static int Main()
    {
        Check("標準 z=20", new GearParams { Module = 1, Teeth = 20 });
        Check("切り下げ z=8", new GearParams { Module = 1, Teeth = 8 });
        Check("強い切り下げ z=5", new GearParams { Module = 1, Teeth = 5 });
        Check("転位で回避 z=8 x=0.6", new GearParams { Module = 1, Teeth = 8, ProfileShift = 0.6 });
        Check("負転位 z=40 x=-0.5", new GearParams { Module = 2, Teeth = 40, ProfileShift = -0.5 });
        Check("歯元R=0 z=12", new GearParams { Module = 1, Teeth = 12, RootRadiusCoeff = 0 });
        Check("はすば z=15 β=30", new GearParams { Module = 1.5, Teeth = 15, HelixAngleDeg = 30 });
        Check("圧力角14.5 z=12", new GearParams { Module = 1, Teeth = 12, PressureAngleDeg = 14.5 });
        Check("バックラッシュ0.1 z=30", new GearParams { Module = 1, Teeth = 30, Backlash = 0.1 });
        Check("大歯数 z=200", new GearParams { Module = 0.5, Teeth = 200 });
        Check("歯元R大 ρ*=0.6 z=25", new GearParams { Module = 1, Teeth = 25, RootRadiusCoeff = 0.6 });

        // 既知の値との照合
        var g = new GearGeometry(new GearParams { Module = 1, Teeth = 17, RootRadiusCoeff = 0 });
        Expect("最小転位 (z=17, ρ=0) = 1.25 − z·sin²α/2（ρ=0 の理論式）",
            Math.Abs(g.MinShiftNoUndercut - (1.25 - 17 * Math.Pow(Math.Sin(20 * Math.PI / 180), 2) / 2)) < 1e-12);
        double a, aw;
        var g1 = new GearGeometry(new GearParams { Module = 2, Teeth = 20 });
        g1.CenterDistance(40, 0, out a, out aw);
        Expect("標準中心距離 m2 z20+z40 = 60", Math.Abs(a - 60) < 1e-9 && Math.Abs(aw - 20) < 1e-9);
        var g2 = new GearGeometry(new GearParams { Module = 1, Teeth = 10, ProfileShift = 0.5 });
        g2.CenterDistance(30, 0, out a, out aw);
        // 手計算: inv αw = 2 tan20° × 0.5/40 + inv20° = 0.0090993 + 0.0149044 = 0.0240037 → αw = 23.299°
        //         a = 20 × cos20° / cos23.299° = 20.4625
        Expect(string.Format("転位中心距離 z10(x0.5)+z30: a={0:0.0000}, αw={1:0.000}°（期待 20.4625, 23.299°）", a, aw),
            Math.Abs(aw - 23.299) < 0.001 && Math.Abs(a - 20.4625) < 0.0005);

        // 式の文字列が数値関数と一致するか
        CheckExpr(new GearGeometry(new GearParams { Module = 1, Teeth = 8 }));
        CheckExpr(new GearGeometry(new GearParams { Module = 3, Teeth = 23, HelixAngleDeg = 20, ProfileShift = 0.3 }));

        Console.WriteLine("\n内歯車（外歯車を転がして食い込みを確認）");
        // 歯先が標準たけ（ha*=1）だと内歯車の歯先が相手の歯元Rに当たる。接触経路の理論式（歯面の余裕 −0.53 mm）とも一致
        Ring("標準たけ z60/z24 ha*=1", new GearParams { Teeth = 60 }, 24, 0, true);
        Ring("z60/z24 ha*=0.8", new GearParams { Teeth = 60, AddendumCoeff = 0.8 }, 24, 0, false);
        Ring("z60/z24 転位 +0.3/+0.1", new GearParams { Teeth = 60, AddendumCoeff = 0.8, ProfileShift = 0.3 }, 24, 0.1, false);
        Ring("はすば m2 z72/z30 β=20", new GearParams { Module = 2, Teeth = 72, HelixAngleDeg = 20, AddendumCoeff = 0.8 }, 30, 0, false);
        Ring("歯元R大 z80/z40", new GearParams { Teeth = 80, RootRadiusCoeff = 1, AddendumCoeff = 0.8 }, 40, 0, null);
        Ring("バックラッシュ0.1 z60/z24", new GearParams { Teeth = 60, Backlash = 0.1, AddendumCoeff = 0.8 }, 24, 0, false, -0.04);
        Ring("歯数差が小さい z30/z26", new GearParams { Teeth = 30, AddendumCoeff = 0.8 }, 26, 0, true);

        Console.WriteLine("\n遊星歯車");
        // 遊星の歯数の偶奇、個数、はすばで位相が合うか（バックラッシュ0なら食い込みはほぼ0のはず）
        Planet("24/18/60 x3", new PlanetaryParams { Backlash = 0 }, true);
        Planet("21/15/51 x3 遊星奇数", new PlanetaryParams { Sun = 21, Planet = 15, Ring = 51, Backlash = 0 }, true);
        Planet("24/20/64 x4 m2 β=20", new PlanetaryParams { Sun = 24, Planet = 20, Ring = 64, Count = 4, Module = 2, HelixAngleDeg = 20, Backlash = 0 }, true);
        Planet("30/15/60 x5", new PlanetaryParams { Sun = 30, Planet = 15, Ring = 60, Count = 5 }, true);
        Planet("24/18/61 中心不一致", new PlanetaryParams { Ring = 61 }, false);
        Planet("24/19/62 組めない", new PlanetaryParams { Planet = 19, Ring = 62 }, false);
        Planet("12/30/72 x4 遊星衝突", new PlanetaryParams { Sun = 12, Planet = 30, Ring = 72, Count = 4 }, false);
        Planet("穴が大きすぎる", new PlanetaryParams { PlanetBore = 15 }, false);

        Planet("9/9/27 x3 β=20 山歯", new PlanetaryParams { Sun = 9, Planet = 9, Ring = 27, HelixAngleDeg = 20, Herringbone = true, FaceWidth = 15, Backlash = 0.25, SunBore = 0, PlanetBore = 3 }, true);
        var hb = new GearGeometry(new GearParams { Teeth = 9, HelixAngleDeg = 20, FaceWidth = 15, Herringbone = true });
        var half = new GearGeometry(new GearParams { Teeth = 9, HelixAngleDeg = 20, FaceWidth = 7.5 });
        Expect("山歯: 片側は半分の幅のはすばと同じで、中央を境に対称",
            hb.IsHerringbone && Math.Abs(hb.TwistAngle - half.TwistAngle) < 1e-12 && Math.Abs(hb.TwistAt(7.5) - half.TwistAngle) < 1e-12
            && Math.Abs(hb.TwistAt(15)) < 1e-12 && Math.Abs(hb.TwistAt(5) - hb.TwistAt(10)) < 1e-12 && Math.Abs(hb.TwistAt(5) - half.TwistAt(5)) < 1e-12);
        Expect("山歯: ねじれ角 0 なら平歯車として扱う", !new GearGeometry(new GearParams { Herringbone = true }).IsHerringbone);

        // 位相をわざと半ピッチずらすと検出できるか（チェック自体の確認）
        var ps = new PlanetarySet(new PlanetaryParams());
        var pl = ps.Place(0); pl[2].Rotation += Math.PI / 18;
        Expect("位相ずれを検出", new PlacedCheck(ps.Ring, ps.Planet, 60).Depth(pl[0], pl[2]) > 0.1);

        // 相互計算: 編集値と固定値を必ず守り、結果は常に成立する
        int solved = 0, refused = 0, broken = 0;
        foreach (PlanetaryField f in new[] { PlanetaryField.Sun, PlanetaryField.Planet, PlanetaryField.Ring, PlanetaryField.Ratio, PlanetaryField.Other })
            for (int locks = 0; locks < 16; locks++)
                foreach (int n in new[] { 3, 4, 5 })
                    foreach (int delta in new[] { -6, -1, 1, 5, 12 })
                    {
                        var q = new PlanetaryParams { Count = n, LockSun = (locks & 1) > 0, LockPlanet = (locks & 2) > 0, LockRing = (locks & 4) > 0, LockRatio = (locks & 8) > 0 };
                        if (f == PlanetaryField.Sun) q.Sun += delta; if (f == PlanetaryField.Planet) q.Planet += delta; if (f == PlanetaryField.Ring) q.Ring += delta;
                        if (f == PlanetaryField.Ratio) q.Ratio += delta * 0.1;
                        int s0 = q.Sun, p0 = q.Planet, r0 = q.Ring;
                        bool ok = PlanetarySolver.Solve(q, f);
                        if (!ok) { refused++; if (q.Sun != s0 || q.Planet != p0 || q.Ring != r0) broken++; continue; }
                        solved++;
                        if ((q.LockSun || f == PlanetaryField.Sun) && q.Sun != s0) broken++;
                        if ((q.LockPlanet || f == PlanetaryField.Planet) && q.Planet != p0) broken++;
                        if ((q.LockRing || f == PlanetaryField.Ring) && q.Ring != r0) broken++;
                        if (q.LockRatio && Math.Abs(q.ActualRatio / q.Ratio - 1) > 0.03 + 1e-9) broken++;
                        if (q.Ring != q.Sun + 2 * q.Planet || (q.Sun + q.Ring) % n != 0 || !PlanetarySolver.HasClearance(q.Sun, q.Planet, n)) broken++;
                    }
        Expect(string.Format("相互計算 {0} 通り成立 / {1} 通りは解なしと判定 / 違反 {2}", solved, refused, broken), broken == 0 && solved > 0 && refused > 0);
        foreach (double t in new[] { 3.0, 4.0, 5.0, 6.0 })
        {
            var q = new PlanetaryParams { Ratio = t }; PlanetarySolver.Solve(q, PlanetaryField.Ratio);
            var set = new PlanetarySet(q);
            Expect(string.Format("減速比 {0} → {1}/{2}/{3} 実際 {4:0.###}", t, q.Sun, q.Planet, q.Ring, q.ActualRatio), Math.Abs(q.ActualRatio / t - 1) < 0.02 && set.IsValid);
            foreach (var ci in set.Checks) if (!ci.Ok || ci.Warning) Console.WriteLine("           - " + ci.Text);
        }

        Console.WriteLine(failures == 0 ? "\nALL PASS" : "\nFAILURES: " + failures);
        return failures == 0 ? 0 : 1;
    }

    static void Expect(string name, bool ok)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + name);
        if (!ok) failures++;
    }

    static void Check(string name, GearParams p)
    {
        try { CheckCore(name, p); }
        catch (Exception ex) { Console.WriteLine("  FAIL " + name + " 例外: " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace); failures++; }
    }

    static void CheckCore(string name, GearParams p)
    {
        var g = new GearGeometry(p);
        var pts = new List<KeyValuePair<string, Vec2>>();
        int n = 300;
        for (int i = 0; i <= n; i++) pts.Add(new KeyValuePair<string, Vec2>("fillet", g.FilletPoint(g.FilletOmegaEnd * i / n)));
        for (int i = 0; i <= n; i++) pts.Add(new KeyValuePair<string, Vec2>("involute", g.InvolutePoint(g.InvoluteTStart + (g.InvoluteTEnd - g.InvoluteTStart) * i / n)));
        // 歯底円（中心線から歯元曲線の始点まで）
        double g0 = Math.Atan2(g.RootPoint.X, g.RootPoint.Y);
        for (int i = 0; i <= 20; i++) { double ang = g0 * i / 20; pts.Add(new KeyValuePair<string, Vec2>("root", new Vec2(g.Rf * Math.Sin(ang), g.Rf * Math.Cos(ang)))); }

        double worstNeg = 0, worstPos = 0; string wn = "", wp = "";
        foreach (var kv in pts)
        {
            // 歯先付近は隣の歯溝との干渉を受けないので除外不要。とがり歯のみ注意。
            double d = MinDistance(g, kv.Value);
            if (d < worstNeg) { worstNeg = d; wn = kv.Key; }
            if (d > worstPos) { worstPos = d; wp = kv.Key; }
        }
        double tol = 2e-4 * p.Module;
        bool ok = worstNeg > -tol && worstPos < tol;
        // 連続性
        double gap1 = Dist(g.FilletPoint(g.FilletOmegaEnd), g.JunctionPoint);
        ok &= gap1 < 1e-7 * p.Module;
        Console.WriteLine(string.Format("{0} {1,-22} 切下げ={2,-5} d∈[{3:+0.00e+0;-0.00e+0}({4}), {5:+0.00e+0;-0.00e+0}({6})]  接続誤差={7:0.0e+0}  xmin={8:0.###}  sa={9:0.###}",
            ok ? "  ok  " : "  FAIL", name, g.Undercut, worstNeg, wn, worstPos, wp, gap1, g.MinShiftNoUndercut, g.TipThickness));
        foreach (var w in g.Warnings) Console.WriteLine("           - " + w);
        if (!ok) failures++;
    }

    static void Planet(string name, PlanetaryParams p, bool expectValid)
    {
        var set = new PlanetarySet(p);
        string extra = "";
        bool ok = set.IsValid == expectValid;
        if (expectValid && set.Ring != null)
        {
            double d = set.MaxOverlap(200, 12);
            extra = string.Format(" 食い込み={0:+0.0e+0;-0.0e+0}", d);
            ok &= d < 1e-4 * p.Module && (p.Backlash > 0 || d > -1e-3 * p.Module);
        }
        foreach (var c in set.Checks) if (!c.Ok) extra += " [" + c.Text + "]";
        Expect(name + " 判定=" + (set.IsValid ? "有効" : "不正") + extra, ok);
    }

    // expectHit: true = 干渉するはず, false = 接触のみのはず, null = 形状チェックのみ
    static void Ring(string name, GearParams p, int z1, double x1, bool? expectHit, double expectGap = 0)
    {
        p.Internal = true;
        try
        {
            var g = new InternalGearGeometry(p);
            double a, aw; g.CenterDistance(z1, x1, out a, out aw);
            double pen = MeshCheck.MaxPenetration(g, g.MakeMate(z1, x1), a, 400, 24);
            // 歯元R: 中心から歯面・歯底円までの距離が ρ、かつ接線方向が連続
            double e1 = Math.Abs(Dist(g.FilletCenter, g.FlankEnd) - g.Rho), e2 = Math.Abs(Dist(g.FilletCenter, g.RootEnd) - g.Rho);
            Vec2 q0 = g.InvolutePoint(g.TFlank - 1e-6), q1 = g.FlankEnd;
            double dot = g.Rho < 1e-9 ? 0 : ((q1.X - q0.X) * (q1.X - g.FilletCenter.X) + (q1.Y - q0.Y) * (q1.Y - g.FilletCenter.Y)) / (Dist(q0, q1) * g.Rho);
            double ee = 0;
            foreach (int side in new[] { 1, -1 })
                for (int i = 0; i <= 50; i++)
                {
                    double t = g.TTip + (g.TFlank - g.TTip) * i / 50; Vec2 q = g.InvolutePoint(t); if (side < 0) q = q.MirrorX();
                    var ex = g.InvoluteExpr(side, 1); ee = Math.Max(ee, Math.Abs(Expr.Eval(ex[0], t) - q.X) + Math.Abs(Expr.Eval(ex[1], t) - q.Y));
                }
            bool ok = e1 < 1e-9 && e2 < 1e-9 && Math.Abs(dot) < 1e-4 && ee < 1e-9;
            if (expectHit == true) ok &= pen > 1e-3 * p.Module;
            if (expectHit == false) ok &= pen < 1e-4 * p.Module && pen > expectGap - 0.02 * p.Module;
            Expect(string.Format("{0}: a={1:0.###} αw={2:0.##}° 食い込み={3:+0.0e+0;-0.0e+0} mm  R接続={4:0.0e+0} 接線={5:0.0e+0} 式={6:0.0e+0} ρ={7:0.###} sa={8:0.###}", name, a, aw, pen, Math.Max(e1, e2), dot, ee, g.Rho, g.TipThickness), ok);
            foreach (var w in g.Warnings) Console.WriteLine("           - " + w);
        }
        catch (Exception ex) { Expect(name + " 例外: " + ex.Message, false); }
    }

    static double Dist(Vec2 a, Vec2 b) { return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)); }

    static double MinDistance(GearGeometry g, Vec2 p)
    {
        // 粗い走査 → 黄金分割で詰める
        double lo = -1.6, hi = 1.6; int N = 4000;
        double best = double.MaxValue, bestPhi = 0;
        for (int i = 0; i <= N; i++)
        {
            double phi = lo + (hi - lo) * i / N;
            double d = SignedDist(g, p, phi);
            if (d < best) { best = d; bestPhi = phi; }
        }
        double a = bestPhi - (hi - lo) / N, b = bestPhi + (hi - lo) / N;
        double gr = (Math.Sqrt(5) - 1) / 2;
        for (int k = 0; k < 80; k++)
        {
            double c = b - gr * (b - a), e = a + gr * (b - a);
            if (SignedDist(g, p, c) < SignedDist(g, p, e)) b = e; else a = c;
        }
        return Math.Min(best, SignedDist(g, p, 0.5 * (a + b)));
    }

    // 歯車がφ回転し、ラックが −rφ 移動したときの、点 p（歯車座標）と工具歯の符号付き距離
    static double SignedDist(GearGeometry g, Vec2 p, double phi)
    {
        double X = p.X * Math.Cos(phi) - p.Y * Math.Sin(phi);
        double Y = p.X * Math.Sin(phi) + p.Y * Math.Cos(phi);
        double u = X + g.R * phi, v = Y;
        // 工具歯 = コア（R中心を結ぶ領域）を ρ だけ膨らませた凸形状
        double ta = Math.Tan(g.AlphaT), ca = Math.Cos(g.AlphaT), sa = Math.Sin(g.AlphaT);
        double au = Math.Abs(u);
        double g1 = g.Vc - v;                                   // 下面
        double g2 = (au - g.Uc - (v - g.Vc) * ta) * ca;         // 歯面
        double dcore;
        if (g1 <= 0 && g2 <= 0) dcore = Math.Max(g1, g2);
        else
        {
            dcore = double.MaxValue;
            if (au <= g.Uc && v < g.Vc) dcore = Math.Min(dcore, g.Vc - v);
            double s = (au - g.Uc) * sa + (v - g.Vc) * ca;
            if (s >= 0 && g2 > 0) dcore = Math.Min(dcore, g2);
            dcore = Math.Min(dcore, Math.Sqrt((au - g.Uc) * (au - g.Uc) + (v - g.Vc) * (v - g.Vc)));
            if (g.Uc == 0) dcore = Math.Min(dcore, Math.Sqrt(u * u + (v - g.Vc) * (v - g.Vc)));
        }
        return dcore - g.Rho;
    }

    // 式文字列を簡易評価器で計算し、数値関数と比較
    static void CheckExpr(GearGeometry g)
    {
        double maxErr = 0;
        foreach (int side in new[] { 1, -1 })
        {
            var ie = g.InvoluteExpr(side, 1.0);
            var fe = g.FilletExpr(side, 1.0);
            for (int i = 0; i <= 50; i++)
            {
                double t = g.InvoluteTStart + (g.InvoluteTEnd - g.InvoluteTStart) * i / 50;
                Vec2 q = g.InvolutePoint(t); if (side < 0) q = q.MirrorX();
                maxErr = Math.Max(maxErr, Math.Abs(Expr.Eval(ie[0], t) - q.X) + Math.Abs(Expr.Eval(ie[1], t) - q.Y));
                double w = g.FilletOmegaEnd * i / 50;
                q = g.FilletPoint(w); if (side < 0) q = q.MirrorX();
                maxErr = Math.Max(maxErr, Math.Abs(Expr.Eval(fe[0], w) - q.X) + Math.Abs(Expr.Eval(fe[1], w) - q.Y));
            }
        }
        Expect(string.Format("式文字列と数値関数の一致 z={0} (最大誤差 {1:0.0e+0})", g.Z, maxErr), maxErr < 1e-9);
    }
}

// SolidWorks 方程式の書式（+ - * / 括弧 sin cos tan, 変数 t）だけを扱う評価器
static class Expr
{
    public static double Eval(string s, double t) { int i = 0; double v = Sum(s, ref i, t); if (i != s.Length) throw new Exception("parse: " + s.Substring(i)); return v; }
    static double Sum(string s, ref int i, double t)
    {
        double v = Prod(s, ref i, t);
        while (i < s.Length && (s[i] == '+' || s[i] == '-')) { char op = s[i++]; double r = Prod(s, ref i, t); v = op == '+' ? v + r : v - r; }
        return v;
    }
    static double Prod(string s, ref int i, double t)
    {
        double v = Unary(s, ref i, t);
        while (i < s.Length && (s[i] == '*' || s[i] == '/')) { char op = s[i++]; double r = Unary(s, ref i, t); v = op == '*' ? v * r : v / r; }
        return v;
    }
    static double Unary(string s, ref int i, double t)
    {
        if (s[i] == '-') { i++; return -Unary(s, ref i, t); }
        if (s[i] == '(') { i++; double v = Sum(s, ref i, t); if (s[i++] != ')') throw new Exception(")"); return v; }
        foreach (var fn in new[] { "sin", "cos", "tan" })
            if (string.CompareOrdinal(s, i, fn, 0, 3) == 0)
            {
                i += 3; double a = Unary(s, ref i, t);
                return fn == "sin" ? Math.Sin(a) : fn == "cos" ? Math.Cos(a) : Math.Tan(a);
            }
        if (s[i] == 't') { i++; return t; }
        int st = i;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'E' || s[i] == 'e')) i++;
        return double.Parse(s.Substring(st, i - st), System.Globalization.CultureInfo.InvariantCulture);
    }
}
