// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;

namespace GearGen
{
    public enum CurveKind { Equation, Line, Arc }

    /// <summary>歯溝の輪郭を構成する1要素（長さは mm）。</summary>
    public class ProfileCurve
    {
        public CurveKind Kind;
        public string Name;
        public Vec2 Start, End, Center;
        public Func<double, string[]> Expr; // 単位係数 → x, y の式
        public double T0, T1;
    }

    /// <summary>外歯車・内歯車の共通部分。歯溝の中心線は +Y 軸。</summary>
    public abstract class GearShape
    {
        public readonly GearParams P;
        public double Mn, Mt, AlphaN, AlphaT, Beta;
        public int Z;
        public double R;            // 基準円半径
        public double Rb;           // 基礎円半径
        public double Ra;           // 歯先円半径（内歯車では内側）
        public double Rf;           // 歯底円半径（内歯車では外側）
        public double S;            // 基準円上の円弧歯厚（正面、バックラッシュ込み）
        public double TipThickness; // 歯先円上の円弧歯厚
        public double TwistAngle;   // 幅 HelixWidth でのねじれ角 [rad]（+ = 右ねじれ）

        /// <summary>山歯として作るか（ねじれ角 0 では平歯車と同じなので false）。</summary>
        public bool IsHerringbone { get { return P.Herringbone && Beta > 0; } }
        /// <summary>同じ向きにねじれ続ける幅 [mm]。山歯では歯幅の半分。</summary>
        public double HelixWidth { get { return IsHerringbone ? P.FaceWidth / 2.0 : P.FaceWidth; } }
        /// <summary>基準面から高さ z [mm] の断面のねじれ [rad]。</summary>
        public double TwistAt(double z)
        {
            return TwistAngle * (IsHerringbone && z > HelixWidth ? P.FaceWidth - z : z) / HelixWidth;
        }
        public readonly List<string> Warnings = new List<string>();

        protected GearShape(GearParams p)
        {
            P = p;
            if (p.Module <= 0) throw new ArgumentException("モジュールは正の値にしてください。");
            if (p.Teeth < 3) throw new ArgumentException("歯数は 3 以上にしてください。");
            if (p.PressureAngleDeg < 5 || p.PressureAngleDeg > 40) throw new ArgumentException("圧力角は 5～40° にしてください。");
            if (p.HelixAngleDeg < 0 || p.HelixAngleDeg > 60) throw new ArgumentException("ねじれ角は 0～60° にしてください。");
            if (p.FaceWidth <= 0) throw new ArgumentException("歯幅は正の値にしてください。");
            if (p.Backlash < 0) throw new ArgumentException("バックラッシュは 0 以上にしてください。");
            if (p.RootRadiusCoeff < 0) throw new ArgumentException("歯元R係数は 0 以上にしてください。");
            if (p.DedendumCoeff <= 0 || p.AddendumCoeff <= 0) throw new ArgumentException("歯たけ係数は正の値にしてください。");

            Z = p.Teeth;
            Mn = p.Module;
            AlphaN = p.PressureAngleDeg * Math.PI / 180.0;
            Beta = p.HelixAngleDeg * Math.PI / 180.0;
            Mt = Mn / Math.Cos(Beta);
            AlphaT = Math.Atan(Math.Tan(AlphaN) / Math.Cos(Beta));
            R = Z * Mt / 2.0;
            Rb = R * Math.Cos(AlphaT);
            TwistAngle = (p.LeftHand ? -1.0 : 1.0) * HelixWidth * Math.Tan(Beta) / R;
        }

        public static GearShape Create(GearParams p)
        {
            return p.Internal ? (GearShape)new InternalGearGeometry(p) : new GearGeometry(p);
        }

        /// <summary>ブランクの外半径 / 穴半径（0 = 穴なし）。</summary>
        public abstract double BlankOuterRadius { get; }
        public abstract double BlankHoleRadius { get; }
        public abstract Vec2 TipPoint { get; }
        /// <summary>歯溝1つ分の閉じた輪郭。</summary>
        public abstract List<ProfileCurve> GapProfile();
        /// <summary>歯底中央 (0, Rf) から歯先の角までの右側の輪郭（折れ線）。</summary>
        public abstract List<Vec2> RightProfile(int n);
        /// <summary>相手歯車との中心距離 [mm] と正面噛み合い圧力角 [deg]。</summary>
        public abstract void CenterDistance(int mateTeeth, double mateShift, out double a, out double alphaWDeg);

        /// <summary>歯車の断面積 [mm2]（歯形の数値積分）。</summary>
        public double SectionArea()
        {
            double sum = 0;
            var pts = RightProfile(20000);
            for (int i = 1; i < pts.Count; i++) sum += 0.5 * (pts[i].X * pts[i - 1].Y - pts[i].Y * pts[i - 1].X);
            double tipSector = 0.5 * Ra * Ra * Math.Atan2(TipPoint.X, TipPoint.Y);
            double gap = 2 * Math.Abs(tipSector - sum);
            return Math.PI * (BlankOuterRadius * BlankOuterRadius - BlankHoleRadius * BlankHoleRadius) - Z * gap;
        }

        /// <summary>片側の輪郭要素と、その鏡像・歯底円弧・閉じ円弧をまとめて閉輪郭にする。</summary>
        protected static List<ProfileCurve> CloseProfile(Func<int, List<ProfileCurve>> half, Vec2 rootEnd, Vec2 closeEnd)
        {
            var list = new List<ProfileCurve>();
            list.AddRange(half(1));
            list.AddRange(half(-1));
            var o = new Vec2(0, 0);
            if (rootEnd.X > 1e-9)
                list.Add(new ProfileCurve { Kind = CurveKind.Arc, Name = "歯底円", Center = o, Start = rootEnd, End = rootEnd.MirrorX() });
            list.Add(new ProfileCurve { Kind = CurveKind.Arc, Name = "閉じ円弧", Center = o, Start = closeEnd, End = closeEnd.MirrorX() });
            return list;
        }

        protected static Vec2 Side(Vec2 v, int side) { return side > 0 ? v : v.MirrorX(); }
    }
}
