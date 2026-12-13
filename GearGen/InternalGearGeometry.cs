// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;

namespace GearGen
{
    /// <summary>
    /// 内歯車の歯溝形状。歯面はインボリュート、歯元は歯面と歯底円の両方に接する円弧。
    /// 転位係数は正で歯溝が外側へ移動（歯先円・歯底円とも大きくなり、歯は薄くなる）。
    /// </summary>
    public class InternalGearGeometry : GearShape
    {
        public double G;        // 歯溝中心から測った、基礎円上のインボリュート始点の角度
        public double Rho;      // 歯元R
        public Vec2 FilletCenter, FlankEnd, RootEnd;
        public double TTip, TFlank;
        public double CloseRadius;

        public InternalGearGeometry(GearParams p) : base(p)
        {
            double x = p.ProfileShift;
            Ra = R - (p.AddendumCoeff - x) * Mn;
            Rf = R + (p.DedendumCoeff + x) * Mn;
            double raMin = Rb + 0.01 * Mn;
            if (Ra < raMin)
            {
                Ra = raMin;
                Warnings.Add(string.Format("歯先円が基礎円より内側になるため、歯先を削って内径 {0:0.###} mm にしました。", 2 * Ra));
            }
            if (Ra >= R + 0.5 * Mn || Rf <= Ra) throw new ArgumentException("歯たけが不正です（転位係数・歯たけ係数を見直してください）。");
            if (p.RimThickness <= 0) throw new ArgumentException("外周リム厚は正の値にしてください。");

            S = Mt * Math.PI / 2.0 - 2.0 * x * Mn * Math.Tan(AlphaT) - p.Backlash / 2.0;
            double e = Math.PI * Mt - S;
            if (S <= 0 || e <= 0) throw new ArgumentException("歯厚が不正です（バックラッシュ・転位係数を見直してください）。");
            G = e / (2.0 * R) + GearGeometry.Inv(AlphaT);

            // 歯元R: 歯面の平行曲線（＝基礎円上の始点を ρ/Rb ずらしたインボリュート）上に中心がある
            if (HalfAngleAt(Rf, 0) <= 0) throw new ArgumentException("歯底で歯溝がとがってしまいます（歯元のたけ係数を小さくしてください）。");
            Rho = p.RootRadiusCoeff * Mn;
            double limit = Math.Min(0.9 * (Rf - Ra), Rf - Rb * 1.0001);
            if (Rho > limit || HalfAngleAt(Rf - Rho, Rho) < 0)
            {
                double lo = 0, hi = Math.Min(Rho, limit);
                if (HalfAngleAt(Rf - hi, hi) < 0)
                {
                    for (int i = 0; i < 100; i++)
                    {
                        double mid = 0.5 * (lo + hi);
                        if (HalfAngleAt(Rf - mid, mid) >= 0) lo = mid; else hi = mid;
                    }
                }
                else lo = hi;
                Rho = lo;
                Warnings.Add(string.Format("歯元Rが大きすぎるため {0:0.###} mm に制限しました。", Rho));
            }
            double rc = Rf - Rho, gc = HalfAngleAt(rc, Rho);
            if (gc * Rf < 1e-7) gc = 0;
            FilletCenter = Polar(rc, gc);
            RootEnd = Polar(Rf, gc);
            TFlank = Math.Sqrt(rc * rc / (Rb * Rb) - 1.0) + Rho / Rb;
            TTip = Math.Sqrt(Ra * Ra / (Rb * Rb) - 1.0);
            if (TFlank <= TTip) throw new ArgumentException("歯元Rが歯先まで達しています。歯元R係数を小さくしてください。");
            FlankEnd = InvolutePoint(TFlank);

            TipThickness = 2.0 * Ra * (Math.PI / Z - HalfAngleAt(Ra, 0));
            if (TipThickness <= 0) throw new ArgumentException("歯先がとがって歯が残りません。転位係数か歯末のたけ係数を小さくしてください。");
            if (TipThickness < 0.25 * Mn) Warnings.Add(string.Format("歯先厚が薄いです（{0:0.###} mm < 0.25m）。", TipThickness));
            CloseRadius = Ra - Math.Min(0.5 * Mn, 0.5 * Ra);
        }

        // 歯面（を歯溝側へ offset だけ平行移動した曲線）の、半径 rr での歯溝中心からの角度
        double HalfAngleAt(double rr, double offset)
        {
            double t = Math.Sqrt(Math.Max(0, rr * rr / (Rb * Rb) - 1.0));
            return G - offset / Rb - (t - Math.Atan(t));
        }

        static Vec2 Polar(double r, double gamma) { return new Vec2(r * Math.Sin(gamma), r * Math.Cos(gamma)); }

        public Vec2 InvolutePoint(double t)
        {
            double a = Math.PI / 2.0 - G + t;
            return new Vec2(Rb * (Math.Cos(a) + t * Math.Sin(a)), Rb * (Math.Sin(a) - t * Math.Cos(a)));
        }

        public string[] InvoluteExpr(int side, double scale)
        {
            string rb = GearGeometry.N(Rb * scale), a = "(" + GearGeometry.N(Math.PI / 2.0 - G) + "+t)";
            string x = rb + "*(cos" + a + "+t*sin" + a + ")";
            string y = rb + "*(sin" + a + "-t*cos" + a + ")";
            return new[] { side < 0 ? "-" + x : x, y };
        }

        public override double BlankOuterRadius { get { return Rf + P.RimThickness; } }
        public override double BlankHoleRadius { get { return Ra; } }
        public override Vec2 TipPoint { get { return InvolutePoint(TTip); } }

        public override List<ProfileCurve> GapProfile()
        {
            Vec2 tip = TipPoint, close = tip * (CloseRadius / tip.Length);
            return CloseProfile(side =>
            {
                var l = new List<ProfileCurve>();
                if (Rho > 1e-9)
                    l.Add(new ProfileCurve { Kind = CurveKind.Arc, Name = "歯元R", Center = Side(FilletCenter, side), Start = Side(FlankEnd, side), End = Side(RootEnd, side) });
                l.Add(new ProfileCurve { Kind = CurveKind.Equation, Name = "インボリュート", Expr = s => InvoluteExpr(side, s), T0 = TTip, T1 = TFlank, Start = Side(tip, side), End = Side(FlankEnd, side) });
                l.Add(new ProfileCurve { Kind = CurveKind.Line, Name = "延長線", Start = Side(tip, side), End = Side(close, side) });
                return l;
            }, RootEnd, close);
        }

        public override List<Vec2> RightProfile(int n)
        {
            var l = new List<Vec2>();
            double gc = Math.Atan2(RootEnd.X, RootEnd.Y);
            for (int i = 0; i <= n; i++) l.Add(Polar(Rf, gc * i / n));
            double a0 = Math.Atan2(RootEnd.Y - FilletCenter.Y, RootEnd.X - FilletCenter.X);
            double a1 = Math.Atan2(FlankEnd.Y - FilletCenter.Y, FlankEnd.X - FilletCenter.X);
            if (Rho > 1e-9)
                for (int i = 1; i <= n; i++)
                {
                    double a = a0 + (a1 - a0) * i / n;
                    l.Add(new Vec2(FilletCenter.X + Rho * Math.Cos(a), FilletCenter.Y + Rho * Math.Sin(a)));
                }
            for (int i = 1; i <= n; i++) l.Add(InvolutePoint(TFlank + (TTip - TFlank) * i / n));
            return l;
        }

        public override void CenterDistance(int z1, double x1, out double a, out double alphaWDeg)
        {
            if (z1 >= Z) throw new ArgumentException("相手歯数は内歯車の歯数より少なくしてください。");
            double invW = 2.0 * Math.Tan(AlphaN) * (P.ProfileShift - x1) / (Z - z1) + GearGeometry.Inv(AlphaT);
            if (invW <= 0) throw new ArgumentException("この転位係数の組み合わせでは噛み合いません（内歯車側の転位係数を大きくしてください）。");
            double aw = GearGeometry.InvInverse(invW);
            a = (Z - z1) * Mt / 2.0 * Math.Cos(AlphaT) / Math.Cos(aw);
            alphaWDeg = aw * 180.0 / Math.PI;
        }

        /// <summary>中に入る外歯車（並歯）。</summary>
        public GearGeometry MakeMate(int z1, double x1)
        {
            return new GearGeometry(new GearParams
            {
                Module = Mn, Teeth = z1, PressureAngleDeg = P.PressureAngleDeg, HelixAngleDeg = P.HelixAngleDeg,
                LeftHand = P.LeftHand, FaceWidth = P.FaceWidth, ProfileShift = x1, Backlash = P.Backlash,
            });
        }
    }

    /// <summary>内歯車と外歯車を実際に転がして、歯の食い込み量を調べる。</summary>
    public static class MeshCheck
    {
        /// <summary>最大の食い込み量 [mm]。0 付近 = 接触のみ、負 = すき間。</summary>
        public static double MaxPenetration(InternalGearGeometry ring, GearGeometry pin, double a, int samples, int steps)
        {
            var rp = new Table(ring, samples); var pp = new Table(pin, samples);
            double worst = double.NegativeInfinity;
            double pr = 2 * Math.PI / ring.Z, p1 = 2 * Math.PI / pin.Z;
            for (int s = 0; s < steps; s++)
            {
                // 内歯車は固定座標のまま歯溝を fr 回転。時計回りを正とする（角度は +Y から）。
                double fr = pr * s / steps, fp = fr * ring.Z / pin.Z;
                // 外歯車の輪郭点 → 内歯車の材料に入っていないか（噛み合い始めは外歯車の歯を内歯車の歯溝に合わせる）
                for (int k = 0; k < pin.Z; k++)
                    foreach (int side in new[] { 1, -1 })
                        for (int i = 0; i < pp.Radius.Length; i++)
                        {
                            double ang = (k + 0.5) * p1 + side * pp.Angle[i] + fp, r = pp.Radius[i];
                            double x = r * Math.Sin(ang), y = r * Math.Cos(ang) + a;
                            double rr = Math.Sqrt(x * x + y * y);
                            if (rr < ring.Ra) continue;
                            double g = Wrap(Math.Atan2(x, y) - fr, pr);
                            double d = rr >= ring.Rf ? rr - ring.Rf : Math.Min(rr * (Math.Abs(g) - rp.At(rr)), rr - ring.Ra);
                            if (d > worst) worst = d;
                        }
                // 内歯車の輪郭点 → 外歯車の材料に入っていないか
                for (int k = 0; k < ring.Z; k++)
                    foreach (int side in new[] { 1, -1 })
                        for (int i = 0; i < rp.Radius.Length; i++)
                        {
                            double ang = k * pr + side * rp.Angle[i] + fr, r = rp.Radius[i];
                            double x = r * Math.Sin(ang), y = r * Math.Cos(ang) - a;
                            double rr = Math.Sqrt(x * x + y * y);
                            if (rr > pin.Ra) continue;
                            double g = Wrap(Math.Atan2(x, y) - fp - 0.5 * p1, p1);
                            double d = rr <= pin.Rf ? pin.Rf - rr : Math.Min(rr * (Math.Abs(g) - pp.At(rr)), pin.Ra - rr);
                            if (d > worst) worst = d;
                        }
            }
            return worst;
        }

        static double Wrap(double v, double pitch) { return v - pitch * Math.Round(v / pitch); }

        // 輪郭を 半径 → 歯溝中心からの角度 の表にしたもの（半径の昇順）
        internal class Table
        {
            public readonly double[] Radius, Angle;
            readonly double[] fr, fa;
            public Table(GearShape g, int n)
            {
                Make(g, n, out Radius, out Angle);
                Make(g, 2000, out fr, out fa);
            }
            static void Make(GearShape g, int n, out double[] r, out double[] a)
            {
                var pts = g.RightProfile(n);
                r = new double[pts.Count]; a = new double[pts.Count];
                for (int i = 0; i < pts.Count; i++) { r[i] = pts[i].Length; a[i] = Math.Atan2(pts[i].X, pts[i].Y); }
                if (r[0] > r[r.Length - 1]) { Array.Reverse(r); Array.Reverse(a); }
            }
            public double At(double rr)
            {
                int lo = 0, hi = fr.Length - 1;
                if (rr <= fr[lo]) return fa[lo];
                if (rr >= fr[hi]) return fa[hi];
                while (hi - lo > 1) { int m = (lo + hi) / 2; if (fr[m] <= rr) lo = m; else hi = m; }
                double w = fr[hi] - fr[lo];
                return w < 1e-15 ? fa[hi] : fa[lo] + (fa[hi] - fa[lo]) * (rr - fr[lo]) / w;
            }
        }
    }
}
