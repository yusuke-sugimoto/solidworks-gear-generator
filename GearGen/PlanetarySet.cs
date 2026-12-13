// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;
using System.Globalization;

namespace GearGen
{
    public enum PlanetaryField { Sun, Planet, Ring, Ratio, Other }

    public class PlanetaryParams
    {
        public int Sun = 24, Planet = 18, Ring = 60, Count = 3;
        public double Ratio = 3.5;              // 目標減速比（うち歯車固定・太陽入力・キャリア出力）
        public bool LockSun, LockPlanet, LockRing, LockRatio;
        public double RatioTolerance = 0.03;    // 減速比を固定したときに許す誤差
        public double Module = 1, PressureAngleDeg = 20, HelixAngleDeg = 0, FaceWidth = 10, Backlash = 0.15;
        public bool Herringbone = false;        // 山歯（歯幅は全体）
        public double SunBore = 5, PlanetBore = 5, RimThickness = 5;

        public double ActualRatio { get { return 1.0 + (double)Ring / Sun; } }
    }

    public class CheckItem
    {
        public bool Ok, Warning; public string Text;
        public CheckItem(bool ok, string text, bool warning = false) { Ok = ok; Text = text; Warning = warning; }
    }

    /// <summary>部品の配置。角度は反時計回り [rad]。</summary>
    public class Placement
    {
        public string Role; public GearShape Gear; public Vec2 Position; public double Rotation;
    }

    public static class PlanetarySolver
    {
        public const int MinTeeth = 6, MaxSmall = 200, MaxRing = 500;

        /// <summary>
        /// 変更した項目と「固定」した項目を守り、成立する歯数のうち現在の値に最も近いものを選ぶ。
        /// 見つからなければ false（値は変更しない）。
        /// </summary>
        public static bool Solve(PlanetaryParams p, PlanetaryField edited)
        {
            bool fs = p.LockSun || edited == PlanetaryField.Sun, fp = p.LockPlanet || edited == PlanetaryField.Planet, fr = p.LockRing || edited == PlanetaryField.Ring;
            bool ratioMain = p.LockRatio || edited == PlanetaryField.Ratio;
            double target = p.Ratio, wr = ratioMain ? 100 : 10, best = double.MaxValue;
            int bs = 0, bp = 0;
            for (int s = fs ? p.Sun : MinTeeth; s <= (fs ? p.Sun : MaxSmall); s++)
                for (int q = fp ? p.Planet : MinTeeth; q <= (fp ? p.Planet : MaxSmall); q++)
                {
                    int r = s + 2 * q;
                    if (r > MaxRing || (fr && r != p.Ring)) continue;
                    if (!CanAssemble(s, r, p.Count) || !HasClearance(s, q, p.Count)) continue;
                    double err = Math.Abs(1.0 + (double)r / s - target) / target;
                    if (p.LockRatio && err > p.RatioTolerance + 1e-12) continue;
                    double cost = wr * err + Rel(r, p.Ring) + 0.3 * Rel(s, p.Sun) + 0.3 * Rel(q, p.Planet);
                    if (cost < best - 1e-12) { best = cost; bs = s; bp = q; }
                }
            if (bs == 0) return false;
            p.Sun = bs; p.Planet = bp; p.Ring = bs + 2 * bp;
            return true;
        }

        static double Rel(int v, int from) { return Math.Abs(v - from) / (double)from; }

        /// <summary>等間隔に置いた遊星歯車が全部同時に噛み合う条件。</summary>
        public static bool CanAssemble(int s, int r, int n) { return (s + r) % n == 0; }

        /// <summary>隣り合う遊星歯車の歯先どうしに 0.3m 以上のすき間があるか。</summary>
        public static bool HasClearance(int s, int q, int n) { return (s + q) * Math.Sin(Math.PI / n) - (q + 2) >= 0.3; }
    }

    /// <summary>歯数が決まった遊星歯車セット。形状・配置・検証。うち歯車の歯溝が +Y を向く姿勢を基準にする。</summary>
    public class PlanetarySet
    {
        public readonly PlanetaryParams P;
        public GearGeometry Sun, Planet;
        public InternalGearGeometry Ring;
        public double CenterDistance;
        public readonly List<CheckItem> Checks = new List<CheckItem>();

        public bool IsValid { get { foreach (var c in Checks) if (!c.Ok) return false; return true; } }

        public PlanetarySet(PlanetaryParams p)
        {
            P = p;
            int s = p.Sun, q = p.Planet, r = p.Ring, n = p.Count;
            bool coax = r == s + 2 * q;
            Add(coax, coax ? string.Format("中心が揃う: {0} + {1}×2 = {2}", s, q, r)
                           : string.Format("中心が揃わない: 太陽 + 遊星×2 = {0} が、うち歯車 {1} と等しくない", s + 2 * q, r));
            bool asm = PlanetarySolver.CanAssemble(s, r, n);
            Add(asm, string.Format(asm ? "等間隔に組める: ({0}+{1}) ÷ {2} が割り切れる" : "等間隔に組めない: ({0}+{1}) ÷ {2} が割り切れない", s, r, n));
            bool gap = PlanetarySolver.HasClearance(s, q, n);
            Add(gap, gap ? "遊星どうしがぶつからない" : "遊星どうしがぶつかる（個数を減らすか、太陽歯車の歯数を増やす）");
            if (p.LockRatio)
            {
                double err = p.ActualRatio / p.Ratio - 1;
                bool ok = Math.Abs(err) <= p.RatioTolerance + 1e-12;
                Add(ok, string.Format(CultureInfo.InvariantCulture, "減速比 {0:0.###}（固定した {1:0.###} との差 {2:+0.0%;-0.0%}、許容 ±{3:0.#%}）", p.ActualRatio, p.Ratio, err, p.RatioTolerance));
            }

            try
            {
                Sun = new GearGeometry(Make(s, false, p.SunBore));
                Planet = new GearGeometry(Make(q, true, p.PlanetBore));
                var rp = Make(r, true, 0);
                rp.Internal = true; rp.AddendumCoeff = 0.8; rp.RimThickness = p.RimThickness;
                Ring = new InternalGearGeometry(rp);
                CenterDistance = Sun.R + Planet.R;
                Add(true, "3種類とも歯形を作れる");
                Warn("太陽", Sun); Warn("遊星", Planet); Warn("うち歯車", Ring);
            }
            catch (ArgumentException ex) { Add(false, "歯形を作れない: " + ex.Message); return; }
            catch (InvalidOperationException ex) { Add(false, "歯形を作れない: " + ex.Message); return; }

            if (coax && asm && gap)
            {
                double d = MaxOverlap(60, 6), lim = 1e-4 * p.Module;
                Add(d <= lim, d <= lim ? "回しても歯がぶつからない" : string.Format(CultureInfo.InvariantCulture, "回すと歯が最大 {0:0.###} mm ぶつかる", d));
            }
        }

        void Add(bool ok, string text) { Checks.Add(new CheckItem(ok, text)); }
        void Warn(string name, GearShape g) { foreach (var w in g.Warnings) Checks.Add(new CheckItem(true, name + ": " + w, true)); }

        GearParams Make(int z, bool left, double bore)
        {
            return new GearParams
            {
                Teeth = z, Module = P.Module, PressureAngleDeg = P.PressureAngleDeg, HelixAngleDeg = P.HelixAngleDeg,
                LeftHand = left, Herringbone = P.Herringbone, FaceWidth = P.FaceWidth, Backlash = P.Backlash, BoreDiameter = bore,
            };
        }

        /// <summary>キャリアを carrier [rad] 回したときの全部品の配置（うち歯車は固定）。</summary>
        public List<Placement> Place(double carrier)
        {
            int s = P.Sun, q = P.Planet, r = P.Ring;
            var l = new List<Placement> { new Placement { Role = "うち歯車", Gear = Ring } };
            // 遊星の内側（−Y）に来るのが歯溝（歯数が奇数）か歯（偶数）かに合わせて太陽歯車を回す
            double sun0 = q % 2 == 1 ? Math.PI / s : 0;
            l.Add(new Placement { Role = "太陽歯車", Gear = Sun, Rotation = sun0 + carrier * (1.0 + (double)r / s) });
            for (int j = 0; j < P.Count; j++)
            {
                double d = carrier + 2 * Math.PI * j / P.Count;
                l.Add(new Placement
                {
                    Role = "遊星歯車" + (j + 1), Gear = Planet,
                    Position = new Vec2(-CenterDistance * Math.Sin(d), CenterDistance * Math.Cos(d)),
                    Rotation = Math.PI / q + d * (1.0 - (double)r / q),
                });
            }
            return l;
        }

        /// <summary>全部品を実際の位置で回し、歯の最大の食い込み量を返す。</summary>
        public double MaxOverlap(int samples, int steps)
        {
            var sp = new PlacedCheck(Sun, Planet, samples); var rp = new PlacedCheck(Ring, Planet, samples);
            double worst = double.NegativeInfinity;
            for (int k = 0; k < steps; k++)
            {
                var l = Place(2 * Math.PI / P.Ring * k / steps);
                for (int j = 2; j < l.Count; j++)
                {
                    worst = Math.Max(worst, sp.Depth(l[1], l[j]));
                    worst = Math.Max(worst, rp.Depth(l[0], l[j]));
                }
            }
            return worst;
        }
    }

    /// <summary>任意の位置・角度に置いた2枚の歯車の食い込み量。</summary>
    public class PlacedCheck
    {
        readonly GearShape a, b; readonly MeshCheck.Table ta, tb;
        public PlacedCheck(GearShape a, GearShape b, int samples)
        {
            this.a = a; this.b = b; ta = new MeshCheck.Table(a, samples); tb = new MeshCheck.Table(b, samples);
        }

        public double Depth(Placement pa, Placement pb)
        {
            return Math.Max(OneWay(a, ta, pa, b, tb, pb), OneWay(b, tb, pb, a, ta, pa));
        }

        static double OneWay(GearShape f, MeshCheck.Table tf, Placement pf, GearShape g, MeshCheck.Table tg, Placement pg)
        {
            double worst = double.NegativeInfinity, pitchF = 2 * Math.PI / f.Z, pitchG = 2 * Math.PI / g.Z;
            for (int k = 0; k < f.Z; k++)
                foreach (int side in new[] { 1, -1 })
                    for (int i = 0; i < tf.Radius.Length; i++)
                    {
                        double ang = k * pitchF + side * tf.Angle[i] - pf.Rotation; // +Y から時計回り
                        double x = tf.Radius[i] * Math.Sin(ang) + pf.Position.X - pg.Position.X, y = tf.Radius[i] * Math.Cos(ang) + pf.Position.Y - pg.Position.Y;
                        double rr = Math.Sqrt(x * x + y * y);
                        bool ring = g is InternalGearGeometry;
                        if (ring ? rr < g.Ra : rr > g.Ra) continue;
                        double d;
                        if (ring ? rr >= g.Rf : rr <= g.Rf) d = Math.Abs(rr - g.Rf);
                        else
                        {
                            double t = Math.Atan2(x, y) + pg.Rotation; t -= pitchG * Math.Round(t / pitchG);
                            d = Math.Min(rr * (Math.Abs(t) - tg.At(rr)), Math.Abs(rr - g.Ra));
                        }
                        if (d > worst) worst = d;
                    }
            return worst;
        }
    }
}
