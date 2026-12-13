// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;
using System.Globalization;

namespace GearGen
{
    /// <summary>歯車の入力パラメータ（長さは mm、角度は度）。</summary>
    public class GearParams
    {
        public double Module = 1.0;            // 歯直角モジュール mn
        public int Teeth = 20;                 // 歯数 z
        public double PressureAngleDeg = 20.0; // 歯直角圧力角 αn
        public double HelixAngleDeg = 0.0;     // ねじれ角 β（0 = 平歯車）
        public bool LeftHand = false;          // 左ねじれ（山歯では手前 = 基準面側の半分）
        public bool Herringbone = false;       // 山歯（歯幅の中央で折り返す。歯幅 b は全体）
        public double FaceWidth = 10.0;        // 歯幅 b
        public double ProfileShift = 0.0;      // 転位係数 x（歯直角）
        public double Backlash = 0.0;          // 円周方向バックラッシュ（基準円上、この歯車の歯厚を j/2 減らす）
        public double AddendumCoeff = 1.0;     // 歯末のたけ係数 ha*
        public double DedendumCoeff = 1.25;    // 歯元のたけ係数 hf*
        public double RootRadiusCoeff = 0.38;  // 工具歯先R係数 ρ*（歯元R）
        public double BoreDiameter = 0.0;      // 軸穴径（0 = なし、外歯車のみ）
        public bool Internal = false;          // 内歯車
        public double RimThickness = 5.0;      // 外周リム厚（歯底円から外周まで、内歯車のみ）
    }

    /// <summary>
    /// ラック工具創成に基づく歯溝形状。
    /// 座標系: 歯車中心が原点、歯溝の中心線が +Y 軸。長さは mm。
    /// 歯溝の右側 = 右隣の歯の左歯面。左側は X を反転した鏡像。
    /// </summary>
    public class GearGeometry : GearShape
    {
        public double E;      // 基準円上の歯溝幅
        public double Psi;    // 基準円上の歯厚半角
        public double K;      // 歯溝中心から測った、基礎円上のインボリュート始点の角度

        // ラック工具（歯溝を創成する工具歯）
        public double Rho;          // 使用する工具歯先R（クランプ後）
        public double RhoRequested; // 要求された工具歯先R
        public double Uc, Vc;       // 歯先R中心（ラック座標: u = 接線方向, v = 中心からの高さ）
        public double OmegaMax;     // 歯先R上の接触範囲 [0, π/2 - αt]

        // 曲線の範囲
        public double FilletOmegaEnd;   // 歯元曲線（トロコイド）の終端パラメータ
        public double InvoluteTStart;   // インボリュートのロール角の始点
        public double InvoluteTEnd;     // インボリュートのロール角の終点（歯先円）
        public bool Undercut;
        public bool PointedTip;
        public double MinShiftNoUndercut;
        public double OuterClose;       // 切り取り形状を閉じる外側半径


        public GearGeometry(GearParams p) : base(p)
        {
            Ra = R + (p.AddendumCoeff + p.ProfileShift) * Mn;
            Rf = R - (p.DedendumCoeff - p.ProfileShift) * Mn;
            if (Rf <= 0) throw new ArgumentException("歯底円が中心を越えています。歯数・転位係数を見直してください。");
            if (p.BoreDiameter > 0 && p.BoreDiameter / 2.0 >= Rf - 0.5 * Mn)
                throw new ArgumentException(string.Format("軸穴径が大きすぎます（歯底円径 {0:0.###} mm に対して余裕が必要）。", 2 * Rf));

            S = Mt * Math.PI / 2.0 + 2.0 * p.ProfileShift * Mn * Math.Tan(AlphaT) - p.Backlash / 2.0;
            E = Math.PI * Mt - S;
            if (S <= 0 || E <= 0) throw new ArgumentException("歯厚が不正です（バックラッシュ・転位係数を見直してください）。");
            Psi = S / (2.0 * R);
            K = Math.PI / Z - Psi - Inv(AlphaT);

            // --- ラック工具の歯先R ---
            RhoRequested = p.RootRadiusCoeff * Mn;
            double flankAtTipHalf = E / 2.0 - (R - Rf) * Math.Tan(AlphaT); // 歯先線上の工具歯半幅（R なし）
            double rhoMax = flankAtTipHalf * Math.Cos(AlphaT) / (1.0 - Math.Sin(AlphaT));
            if (flankAtTipHalf <= 0)
                throw new ArgumentException("工具歯先がとがってしまいます（歯元のたけ係数が大きすぎるか、歯溝が狭すぎます）。");
            Rho = RhoRequested;
            if (Rho > rhoMax)
            {
                Rho = rhoMax;
                Warnings.Add(string.Format("歯元R係数が大きすぎるため ρ = {0:0.###} mm (係数 {1:0.###}) に制限しました。", Rho, Rho / Mn));
            }
            Vc = Rf + Rho;
            Uc = E / 2.0 - (R - Vc) * Math.Tan(AlphaT) - Rho / Math.Cos(AlphaT);
            if (Uc < 1e-9) Uc = 0.0;
            OmegaMax = Math.PI / 2.0 - AlphaT;

            // --- 切り下げ判定と曲線範囲 ---
            InvoluteTEnd = Math.Sqrt(Ra * Ra / (Rb * Rb) - 1.0);
            ComputeJunction();

            // --- 歯先 ---
            double alphaA = Math.Acos(Rb / Ra);
            double psiA = Psi + Inv(AlphaT) - Inv(alphaA);
            TipThickness = 2.0 * Ra * psiA;
            PointedTip = TipThickness <= 0;
            if (PointedTip)
                Warnings.Add("歯先がとがっています（歯先円まで歯厚が残りません）。転位係数を下げるか歯末のたけ係数を小さくしてください。");
            else if (TipThickness < 0.25 * Mn)
                Warnings.Add(string.Format("歯先厚が薄いです（{0:0.###} mm < 0.25m）。", TipThickness));

            MinShiftNoUndercut = p.DedendumCoeff - (Rho * (1.0 - Math.Sin(AlphaT)) + R * Math.Sin(AlphaT) * Math.Sin(AlphaT)) / Mn;
            if (Undercut)
                Warnings.Add(string.Format("切り下げが発生します（工具どおりの形状で作成します）。回避に必要な転位係数 x ≥ {0:0.###}", MinShiftNoUndercut));

            OuterClose = Ra + Math.Max(0.5 * Mn, 0.5);
        }

        void ComputeJunction()
        {
            // f(ω) = 歯元曲線の角度 − インボリュート（基礎円以下は半径線）の角度。歯溝側で負。
            // 切り下げ時、トロコイドは一度歯の内側（f > 0）へ潜り込み、基礎円の外側で
            // インボリュートと交差して歯溝側（f < 0）へ戻る。その「+ → −」の交点が接続点。
            const int N = 4000;
            int hit = -1;
            bool wentInside = false;
            double prevF = JunctionFunc(0);
            for (int i = 1; i <= N; i++)
            {
                double w = OmegaMax * i / N;
                double f = JunctionFunc(w);
                if (f > 1e-10 && i < N) wentInside = true;
                if (wentInside && prevF > 0 && f <= 0 && FilletPoint(w).Length > Rb) { hit = i; break; }
                prevF = f;
            }
            if (wentInside && hit < 0)
                throw new InvalidOperationException("切り下げ形状の交点が見つかりません（極端な諸元です）。");
            double prevW = hit > 0 ? OmegaMax * (hit - 1) / N : 0;

            if (hit < 0)
            {
                Undercut = false;
                FilletOmegaEnd = OmegaMax;
                Vec2 pe = FilletPoint(OmegaMax);
                double re = pe.Length;
                InvoluteTStart = re > Rb ? Math.Sqrt(re * re / (Rb * Rb) - 1.0) : 0.0;
                if (re < Rb * (1 - 1e-9))
                {
                    // 起こらないはずだが念のため
                    Warnings.Add("歯元曲線の終端が基礎円より内側です。");
                }
                return;
            }

            Undercut = true;
            double lo = prevW, hi = OmegaMax * hit / N;
            for (int k = 0; k < 100; k++)
            {
                double mid = 0.5 * (lo + hi);
                if (JunctionFunc(mid) > 0) lo = mid; else hi = mid;
            }
            FilletOmegaEnd = 0.5 * (lo + hi);
            double rr = FilletPoint(FilletOmegaEnd).Length;
            if (rr < Rb)
                throw new InvalidOperationException("切り下げの交点が基礎円より内側になりました（極端な諸元です）。");
            InvoluteTStart = Math.Sqrt(rr * rr / (Rb * Rb) - 1.0);
        }

        double JunctionFunc(double w)
        {
            Vec2 q = FilletPoint(w);
            double rr = q.Length;
            double gF = Math.Atan2(q.X, q.Y);
            double gI = K;
            if (rr > Rb)
            {
                double t = Math.Sqrt(rr * rr / (Rb * Rb) - 1.0);
                gI = K + t - Math.Atan(t);
            }
            return gF - gI;
        }

        // ---------------- 曲線（右側） ----------------

        /// <summary>インボリュート上の点。t = ロール角 [rad]。</summary>
        public Vec2 InvolutePoint(double t)
        {
            double a = Math.PI / 2.0 - K - t;
            return new Vec2(Rb * (Math.Cos(a) - t * Math.Sin(a)), Rb * (Math.Sin(a) + t * Math.Cos(a)));
        }

        /// <summary>工具歯先Rが創成する歯元曲線上の点。ω = 歯先R上の法線角 [rad]。</summary>
        public Vec2 FilletPoint(double w)
        {
            double pv = Vc - Rho * Math.Cos(w);
            double x = (R - pv) * Math.Tan(w);
            double phi = (Uc + Rho * Math.Sin(w) - x) / R;
            return new Vec2(x * Math.Cos(phi) + pv * Math.Sin(phi), -x * Math.Sin(phi) + pv * Math.Cos(phi));
        }

        public Vec2 RootPoint { get { return FilletPoint(0); } }
        public Vec2 JunctionPoint { get { return InvolutePoint(InvoluteTStart); } }
        public override Vec2 TipPoint { get { return InvolutePoint(InvoluteTEnd); } }
        public Vec2 OuterPoint
        {
            get { Vec2 t = TipPoint; return t * (OuterClose / t.Length); }
        }

        // ---------------- SolidWorks 方程式駆動曲線の式 ----------------

        /// <summary>インボリュートの式（x, y）。side = +1 右 / −1 左。scale = mm から出力単位への係数。</summary>
        public string[] InvoluteExpr(int side, double scale)
        {
            string rb = N(Rb * scale);
            string a = "(" + N(Math.PI / 2.0 - K) + "-t)";
            string x = rb + "*(cos" + a + "-t*sin" + a + ")";
            string y = rb + "*(sin" + a + "+t*cos" + a + ")";
            if (side < 0) x = "-" + x;
            return new[] { x, y };
        }

        /// <summary>歯元曲線（トロコイド）の式（x, y）。パラメータ t = ω。</summary>
        public string[] FilletExpr(int side, double scale)
        {
            string pv = "(" + N(Vc * scale) + "-" + N(Rho * scale) + "*cos(t))";
            string xx = "((" + N(R * scale) + "-" + pv + ")*tan(t))";
            string phi = "((" + N(Uc * scale) + "+" + N(Rho * scale) + "*sin(t)-" + xx + ")/" + N(R * scale) + ")";
            string x = "(" + xx + "*cos" + phi + "+" + pv + "*sin" + phi + ")";
            string y = "(" + pv + "*cos" + phi + "-" + xx + "*sin" + phi + ")";
            if (side < 0) x = "-" + x;
            return new[] { x, y };
        }

        public override double BlankOuterRadius { get { return Ra; } }
        public override double BlankHoleRadius { get { return P.BoreDiameter / 2.0; } }

        public override List<ProfileCurve> GapProfile()
        {
            Vec2 root = RootPoint, junc = JunctionPoint, tip = TipPoint, outer = OuterPoint;
            return CloseProfile(side => new List<ProfileCurve>
            {
                // 歯元曲線（ラック工具の歯先Rの創成曲線。切り下げもここに含まれる）
                new ProfileCurve { Kind = CurveKind.Equation, Name = "歯元曲線", Expr = s => FilletExpr(side, s), T0 = 0, T1 = FilletOmegaEnd, Start = Side(root, side), End = Side(junc, side) },
                new ProfileCurve { Kind = CurveKind.Equation, Name = "インボリュート", Expr = s => InvoluteExpr(side, s), T0 = InvoluteTStart, T1 = InvoluteTEnd, Start = Side(junc, side), End = Side(tip, side) },
                new ProfileCurve { Kind = CurveKind.Line, Name = "延長線", Start = Side(tip, side), End = Side(outer, side) },
            }, root, outer);
        }

        public override List<Vec2> RightProfile(int n)
        {
            var l = new List<Vec2>();
            double g0 = Math.Atan2(RootPoint.X, RootPoint.Y);
            for (int i = 0; i <= n; i++) l.Add(new Vec2(Rf * Math.Sin(g0 * i / n), Rf * Math.Cos(g0 * i / n)));
            for (int i = 1; i <= n; i++) l.Add(FilletPoint(FilletOmegaEnd * i / n));
            for (int i = 1; i <= n; i++) l.Add(InvolutePoint(InvoluteTStart + (InvoluteTEnd - InvoluteTStart) * i / n));
            return l;
        }

        // ---------------- 噛み合い ----------------

        /// <summary>相手歯車（歯数 z2, 転位 x2）との中心距離 [mm] と正面噛み合い圧力角 [deg]。</summary>
        public override void CenterDistance(int z2, double x2, out double a, out double alphaWDeg)
        {
            double invW = 2.0 * Math.Tan(AlphaN) * (P.ProfileShift + x2) / (Z + z2) + Inv(AlphaT);
            double aw = InvInverse(invW);
            a = (Z + z2) * Mt / 2.0 * Math.Cos(AlphaT) / Math.Cos(aw);
            alphaWDeg = aw * 180.0 / Math.PI;
        }

        // ---------------- ユーティリティ ----------------

        public static double Inv(double a) { return Math.Tan(a) - a; }

        public static double InvInverse(double v)
        {
            if (v <= 0) return 0;
            double a = Math.Pow(3.0 * v, 1.0 / 3.0); // 初期値
            for (int i = 0; i < 50; i++)
            {
                double f = Math.Tan(a) - a - v;
                double df = Math.Tan(a) * Math.Tan(a);
                if (df < 1e-15) break;
                double na = a - f / df;
                if (Math.Abs(na - a) < 1e-15) { a = na; break; }
                a = na;
            }
            return a;
        }

        public static string N(double v)
        {
            string s = v.ToString("0.###############", CultureInfo.InvariantCulture);
            return v < 0 ? "(" + s + ")" : s;
        }
    }

    public struct Vec2
    {
        public double X, Y;
        public Vec2(double x, double y) { X = x; Y = y; }
        public double Length { get { return Math.Sqrt(X * X + Y * Y); } }
        public static Vec2 operator *(Vec2 a, double k) { return new Vec2(a.X * k, a.Y * k); }
        public Vec2 MirrorX() { return new Vec2(-X, Y); }
    }
}
