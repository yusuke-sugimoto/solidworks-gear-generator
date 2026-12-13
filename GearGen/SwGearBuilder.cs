// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;

namespace GearGen
{
    /// <summary>
    /// SolidWorks 上に歯車を作る。
    /// 手順: ブランク押し出し → 歯溝1つ分のスケッチ → 押し出しカット（平歯車）/ ねじり付きスイープカット（はすば）
    ///       → 歯数ぶん円形パターン。
    /// </summary>
    public class SwGearBuilder
    {
        const double MM = 0.001; // SolidWorks API は m 単位

        // swconst の値（Interop の定数アセンブリを参照せずに済ませる）
        const int swDocPART = 1;
        const int swDefaultTemplatePart = 8;
        const int swInputDimValOnCreate = 10;
        const int swFullyConstrained = 3;
        const int swEndCondBlind = 0;
        const int swEndCondThroughAll = 1;
        const int swTwistControlConstantTwistAlongPath = 8;
        const int swCustomInfoText = 30;
        const int swCustomPropertyDeleteAndAdd = 1;

        readonly Action<string> log;
        SldWorks app;
        ModelDoc2 doc;
        SketchManager sm;

        /// <summary>
        /// 方程式駆動曲線の式はドキュメントの長さ単位で解釈される（実機で確認済み）。
        /// mm → ドキュメント単位 の係数を返す。
        /// </summary>
        double ExprScale()
        {
            int unit = doc.LengthUnit; // swLengthUnit_e
            switch (unit)
            {
                case 0: return 1.0;          // mm
                case 1: return 0.1;          // cm
                case 2: return 0.001;        // m
                case 3: return 1.0 / 25.4;   // inch
                case 4: return 1.0 / 304.8;  // feet
                default: throw new InvalidOperationException("この長さ単位には対応していません（単位番号 " + unit + "）。部品の単位を mm にしてください。");
            }
        }
        /// <summary>2D 方程式曲線の z 式（診断で切り替える）。</summary>
        public static string ZExpr = "";

        /// <summary>
        /// 診断: 新規部品に単純な方程式駆動曲線を順に作り、結果を log に出す。
        /// SOLIDWORKS が落ちた場合は、ログの最後の行が原因の呼び出し。
        /// </summary>
        public void Probe(int step)
        {
            app = Connect();
            doc = NewPart();
            sm = doc.SketchManager;
            Feature front, top, right;
            GetPlanes(out front, out top, out right);
            log("診断 step=" + step + " AddToDB=" + (step >= 2));
            if (step >= 2) sm.AddToDB = true;
            StartSketch(front);
            log("スケッチ開始 OK  長さ単位=" + doc.LengthUnit);
            if (step >= 3)
            {
                // 実際の歯溝プロファイル
                try
                {
                    DrawGapProfile(new GearGeometry(new GearParams()));
                    Sketch sk = sm.ActiveSketch;
                    log("領域数 = " + sk.GetSketchRegionCount());
                }
                finally
                {
                    sm.InsertSketch(true);
                    sm.AddToDB = false;
                }
                log("診断完了");
                return;
            }
            string[][] cases =
            {
                new[] { "t", "sin(t)", "" },
                new[] { "t", "sin(t)", "0" },
                new[] { "0.01*cos(t)", "0.01*sin(t)", "" },
            };
            foreach (var c in cases)
            {
                log(string.Format("CreateEquationSpline2(\"{0}\", \"{1}\", \"{2}\", \"0\", \"1\") 呼び出し…", c[0], c[1], c[2]));
                var sp = sm.CreateEquationSpline2(c[0], c[1], c[2], "0", "1", false, 0, 0, 0, false, false);
                if (sp == null) { log("  → null"); continue; }
                Vec2 a, b;
                SplineEnds(sp, out a, out b);
                log(string.Format(CultureInfo.InvariantCulture, "  → 端点 ({0:0.######},{1:0.######}) - ({2:0.######},{3:0.######}) mm", a.X, a.Y, b.X, b.Y));
            }
            sm.InsertSketch(true);
            if (step >= 2) sm.AddToDB = false;
            log("診断完了");
        }

        readonly Action<string> trace; // 診断用の詳細ログ

        public SwGearBuilder(Action<string> log, bool verbose = false)
        {
            this.log = log ?? (s => { });
            trace = verbose ? this.log : (s => { });
        }

        public static SldWorks Connect()
        {
            try { return (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
            catch (COMException)
            {
                throw new InvalidOperationException("起動中の SOLIDWORKS が見つかりません。先に SOLIDWORKS を起動してください。");
            }
        }

        /// <summary>Build で作成した部品。</summary>
        public ModelDoc2 Document { get { return doc; } }

        public void Build(GearShape g, bool newDocument, bool drawPitchCircle)
        {
            app = Connect();
            using (new SwBusy(app)) BuildCore(g, newDocument, drawPitchCircle);
        }

        void BuildCore(GearShape g, bool newDocument, bool drawPitchCircle)
        {
            doc = newDocument ? NewPart() : (ModelDoc2)app.ActiveDoc;
            if (doc == null || doc.GetType() != swDocPART)
                throw new InvalidOperationException("部品ドキュメントを開いてください（または「新規部品に作成」をオンにしてください）。");
            sm = doc.SketchManager;

            Feature front, top, right;
            GetPlanes(out front, out top, out right);

            bool oldAddToDb = sm.AddToDB;
            bool oldInputDim = app.GetUserPreferenceToggle(swInputDimValOnCreate);
            app.SetUserPreferenceToggle(swInputDimValOnCreate, false); // 寸法入力ダイアログで止まらないように（終了時に戻す）
            sm.AddToDB = true;          // スナップ・自動拘束を無効化して座標どおりに作図
            try
            {
                // 1. ブランク
                log("ブランクを作成中…");
                StartSketch(front);
                CreateDimensionedCircle(g.BlankOuterRadius);
                if (g.BlankHoleRadius > 0) CreateDimensionedCircle(g.BlankHoleRadius);
                Feature blankSketch = EndSketch("ブランクスケッチ");
                blankSketch.Select2(false, 0);
                Feature blank = doc.FeatureManager.FeatureExtrusion3(true, false, false, swEndCondBlind, 0, g.HelixWidth * MM, 0,
                    false, false, false, false, 0, 0, false, false, false, false, true, true, true, 0, 0, false);
                if (blank == null) throw new InvalidOperationException("ブランクの押し出しに失敗しました。");
                blank.Name = "歯車ブランク";

                // 2. 歯溝プロファイル
                log("歯溝プロファイルを作図中…");
                StartSketch(front);
                DrawGapProfile(g);
                Sketch gapSk = sm.ActiveSketch;
                int regions = gapSk.GetSketchRegionCount();
                Feature gapSketch = EndSketch("歯溝プロファイル");
                if (regions != 1)
                    log("  警告: 歯溝スケッチの領域数が " + regions + " です（1 が正常）。");

                // 3. 歯溝の除去
                Feature cut;
                if (Math.Abs(g.TwistAngle) < 1e-12)
                {
                    log("歯溝を押し出しカット中…");
                    gapSketch.Select2(false, 0);
                    cut = doc.FeatureManager.FeatureCut4(false, false, false, swEndCondThroughAll, swEndCondThroughAll, 0, 0,
                        false, false, false, false, 0, 0, false, false, false, false, false, false, true, false, false, false,
                        0, 0, false, false);
                }
                else
                {
                    log(string.Format(CultureInfo.InvariantCulture, "歯溝をねじり付きスイープカット中…（ねじれ {0:0.###}°）", g.TwistAngle * 180 / Math.PI));
                    Feature path = MakeAxisPath(g.HelixWidth * MM);
                    doc.ClearSelection2(true);
                    gapSketch.Select2(false, 1);
                    path.Select2(true, 4);
                    // 中心に穴がない歯車で「端面に整列」をオンにすると、ねじれが無視されて平歯になる（R2027x 実機で確認）
                    bool alignEnds = g.BlankHoleRadius > 0;
                    cut = doc.FeatureManager.InsertCutSwept5(false, alignEnds, swTwistControlConstantTwistAlongPath, false, false, 0, 0,
                        false, 0, 0, 0, 0, false, true, Math.Abs(g.TwistAngle), true, false, false, false, false, 0, 0);
                    if (cut != null && g.TwistAngle < 0) ReverseTwist(cut);
                }
                if (cut == null) throw new InvalidOperationException("歯溝の除去フィーチャーの作成に失敗しました。");
                cut.Name = "歯溝";

                // 4. 円形パターン
                log("円形パターン（" + g.Z + " 個）を作成中…");
                doc.ClearSelection2(true);
                top.Select2(false, 0);
                right.Select2(true, 0);
                if (!doc.InsertAxis2(true)) throw new InvalidOperationException("中心軸の作成に失敗しました。");
                Feature axis = (Feature)doc.FeatureByPositionReverse(0);
                axis.Name = "歯車軸";
                doc.ClearSelection2(true);
                axis.Select2(false, 1);
                cut.Select2(true, 4);
                Feature pattern = doc.FeatureManager.FeatureCircularPattern5(g.Z, 2 * Math.PI, false, "NULL",
                    false, true, false, false, false, false, 1, 0, "NULL", false);
                if (pattern == null) throw new InvalidOperationException("円形パターンの作成に失敗しました。");
                pattern.Name = "歯溝パターン";

                // 5. 山歯: 半分の幅で作った歯車を端面でミラーして、1つにつなげる
                if (g.IsHerringbone) MirrorHalf(g);

                // 6. 基準円（参照用）
                if (drawPitchCircle)
                {
                    StartSketch(front);
                    SketchSegment c = CreateDimensionedCircle(g.R);
                    c.ConstructionGeometry = true;
                    EndSketch("基準円");
                }

                WriteProperties(g);
                doc.ClearSelection2(true);
                doc.ForceRebuild3(false);
                CheckTwist(g);
                doc.ViewZoomtofit2();
                log("完了しました。");
            }
            finally
            {
                SwBusy.Quiet(() => sm.AddToDB = oldAddToDb);
                SwBusy.Quiet(() => app.SetUserPreferenceToggle(swInputDimValOnCreate, oldInputDim));
            }
        }

        /// <summary>今あるボディを、基準面と反対側の端面でミラーして結合する。</summary>
        void MirrorHalf(GearShape g)
        {
            log("端面でミラーして山歯にしています…");
            var bodies = (object[])((PartDoc)doc).GetBodies2(0, false);
            if (bodies == null || bodies.Length != 1) throw new InvalidOperationException("山歯の半分が1つのかたまりになっていません。");
            var body = (Body2)bodies[0];
            Face2 end = null;
            foreach (object o in (object[])body.GetFaces())
            {
                var f = (Face2)o;
                var surface = (Surface)f.GetSurface();
                if (!surface.IsPlane()) continue;
                var plane = (double[])surface.PlaneParams; // 法線 xyz、平面上の点 xyz（GetBox は実際より大きめになるため使わない）
                if (Math.Abs(plane[2]) > 0.999999 && Math.Abs(plane[5] - g.HelixWidth * MM) < 1e-7) { end = f; break; }
            }
            if (end == null) throw new InvalidOperationException("山歯の折り返しになる端面が見つかりません。");
            doc.ClearSelection2(true);
            SelectData face = ((SelectionMgr)doc.SelectionManager).CreateSelectData(), solid = ((SelectionMgr)doc.SelectionManager).CreateSelectData();
            face.Mark = 2; solid.Mark = 256;
            ((Entity)end).Select4(false, face);
            body.Select2(true, solid);
            Feature mirror = doc.FeatureManager.InsertMirrorFeature2(true, false, true, false, 0);
            if (mirror == null) throw new InvalidOperationException("山歯のミラーに失敗しました。");
            mirror.Name = "山歯ミラー";
            doc.ClearSelection2(true);
        }

        /// <summary>できた歯の先端が、反対側の端面で計算どおりの角度にあるかを測る。SOLIDWORKS はねじれを無視してもエラーを出さない。</summary>
        void CheckTwist(GearShape g)
        {
            if (Math.Abs(g.TwistAngle) < 1e-12) return;
            var bodies = (object[])((PartDoc)doc).GetBodies2(0, false);
            if (bodies == null || bodies.Length != 1) throw new InvalidOperationException("歯車が1つのかたまりになっていません。");
            foreach (double z in g.IsHerringbone ? new[] { g.HelixWidth, g.P.FaceWidth } : new[] { g.P.FaceWidth })
            {
                int n; double err, errReverse;
                SwInspector.TipError((Body2)bodies[0], g, z, out n, out err, out errReverse);
                if (n == 0) throw new InvalidOperationException("歯のねじれを確認できませんでした（高さ " + F(z) + " mm に歯先が見つかりません）。");
                if (err > 1e-3) throw new InvalidOperationException("歯のねじれが計算どおりになっていません（ずれ " + F(err * 180 / Math.PI) + "°）。この部品は使わないでください。");
            }
            log("  歯のねじれを確認しました。");
        }

        /// <summary>
        /// スイープのねじれを逆向きにする。InsertCutSwept5 は負のねじれ角の符号を無視するため（R2027x 実機で確認）、
        /// 作成後に「逆方向」フラグを立てる。
        /// </summary>
        void ReverseTwist(Feature sweep)
        {
            var data = (SweepFeatureData)sweep.GetDefinition();
            if (!data.AccessSelections(doc, null)) throw new InvalidOperationException("スイープの編集を開始できませんでした。");
            bool ok = false;
            try
            {
                data.D1ReverseTwistDir = !data.D1ReverseTwistDir;
                ok = sweep.ModifyDefinition(data, doc, null);
            }
            finally { if (!ok) data.ReleaseSelectionAccess(); }
            if (!ok) throw new InvalidOperationException("ねじれ方向の反転に失敗しました。");
            log("  ねじれ方向を左に反転しました。");
        }

        ModelDoc2 NewPart()
        {
            string template = app.GetUserPreferenceStringValue(swDefaultTemplatePart);
            if (string.IsNullOrEmpty(template))
                throw new InvalidOperationException("既定の部品テンプレートが設定されていません（オプション → 既定のテンプレート）。");
            var d = (ModelDoc2)app.NewDocument(template, 0, 0, 0);
            if (d == null) throw new InvalidOperationException("新規部品を作成できませんでした: " + template);
            return d;
        }

        void GetPlanes(out Feature front, out Feature top, out Feature right)
        {
            var planes = new List<Feature>();
            Feature f = (Feature)doc.FirstFeature();
            while (f != null && planes.Count < 3)
            {
                if (f.GetTypeName2() == "RefPlane") planes.Add(f);
                f = (Feature)f.GetNextFeature();
            }
            if (planes.Count < 3) throw new InvalidOperationException("基準平面が見つかりません。");
            front = planes[0]; top = planes[1]; right = planes[2];
        }

        void StartSketch(Feature plane)
        {
            doc.ClearSelection2(true);
            plane.Select2(false, 0);
            sm.InsertSketch(true);
        }

        Feature EndSketch(string name)
        {
            var sk = (Feature)sm.ActiveSketch;
            int status = sm.ActiveSketch.GetConstrainedStatus();
            if (status != swFullyConstrained) log("  注意: 「" + name + "」が完全拘束になっていません（状態 " + status + "）。");
            sm.InsertSketch(true);
            sk.Name = name;
            return sk;
        }

        Feature MakeAxisPath(double length)
        {
            doc.ClearSelection2(true);
            sm.Insert3DSketch(true);
            FixAll(new List<SketchSegment> { sm.CreateLine(0, 0, 0, 0, 0, length) });
            var sk = (Feature)sm.ActiveSketch;
            sm.Insert3DSketch(true);
            sk.Name = "ねじれパス";
            return sk;
        }

        // ---------------- 歯溝プロファイル ----------------

        void DrawGapProfile(GearShape g)
        {
            var segs = new List<SketchSegment>();
            foreach (var c in g.GapProfile())
            {
                trace("  " + c.Name);
                SketchSegment seg;
                if (c.Kind == CurveKind.Equation)
                    seg = EquationCurve(c.Expr, c.T0, c.T1, c.Start, c.End);
                else if (c.Kind == CurveKind.Line)
                    seg = sm.CreateLine(c.Start.X * MM, c.Start.Y * MM, 0, c.End.X * MM, c.End.Y * MM, 0);
                else
                {
                    double cross = (c.Start.X - c.Center.X) * (c.End.Y - c.Center.Y) - (c.Start.Y - c.Center.Y) * (c.End.X - c.Center.X);
                    seg = sm.CreateArc(c.Center.X * MM, c.Center.Y * MM, 0, c.Start.X * MM, c.Start.Y * MM, 0, c.End.X * MM, c.End.Y * MM, 0, (short)(cross > 0 ? 1 : -1));
                }
                if (seg == null) throw new InvalidOperationException("歯溝スケッチの「" + c.Name + "」を作図できませんでした。");
                segs.Add(seg);
            }

            MergeEndpoints(segs);
            FixAll(segs);
        }

        /// <summary>中心を原点に一致させ、直径寸法を付けた円（完全拘束）。半径は mm。</summary>
        SketchSegment CreateDimensionedCircle(double radius)
        {
            SketchSegment c = sm.CreateCircleByRadius(0, 0, 0, radius * MM);
            if (c == null) throw new InvalidOperationException("円を作図できませんでした。");
            var center = (SketchPoint)((SketchArc)c).GetCenterPoint2();
            doc.ClearSelection2(true);
            center.Select4(false, null);
            // 名前を使わず種類と座標で原点を選ぶ（日本語版・英語版どちらでも動く）
            if (doc.Extension.SelectByID2("", "EXTSKETCHPOINT", 0, 0, 0, true, 0, null, 0))
                doc.SketchAddConstraints("sgCOINCIDENT");
            else
            {
                log("  原点を選択できないため、円の中心を固定します。");
                doc.SketchAddConstraints("sgFIXED");
            }
            doc.ClearSelection2(true);
            c.Select4(false, null);
            double k = radius * MM * 1.2;
            if (doc.AddDimension2(k, k, 0) == null) log("  警告: 直径寸法を付けられませんでした。");
            doc.ClearSelection2(true);
            return c;
        }

        /// <summary>計算で決まった形状なので、線と端点をすべて固定拘束する。</summary>
        void FixAll(List<SketchSegment> segs)
        {
            // まとめて選択すると一部にしか効かないため、1要素ずつ固定する
            foreach (var s in segs)
            {
                doc.ClearSelection2(true);
                s.Select4(false, null);
                doc.SketchAddConstraints("sgFIXED");
            }
            foreach (var s in segs)
            {
                foreach (var p in Ends(s)) FixPoint(p);
                var arc = s as SketchArc;
                if (arc != null) FixPoint((SketchPoint)arc.GetCenterPoint2());
            }
            doc.ClearSelection2(true);
            int status = sm.ActiveSketch.GetConstrainedStatus();
            if (status != swFullyConstrained)
                foreach (var s in segs) log("    残り自由度の確認: 種類 " + s.GetType() + " 状態 " + s.Status);
        }

        void FixPoint(SketchPoint p)
        {
            if (p.Status == swFullyConstrained) return;
            doc.ClearSelection2(true);
            p.Select4(false, null);
            doc.SketchAddConstraints("sgFIXED");
        }

        SketchSegment EquationCurve(Func<double, string[]> expr, double t0, double t1, Vec2 expectA, Vec2 expectB)
        {
            double s = ExprScale();
            string[] e = expr(s);
            trace(string.Format("  方程式曲線 作成: 係数={0} t=[{1}, {2}] x長={3} y長={4}", s, N(t0), N(t1), e[0].Length, e[1].Length));
            trace("    x = " + e[0]);
            trace("    y = " + e[1]);
            var spline = sm.CreateEquationSpline2(e[0], e[1], ZExpr, N(t0), N(t1), false, 0, 0, 0, false, false);
            if (spline == null) throw new InvalidOperationException("方程式駆動曲線を作成できませんでした。");
            Vec2 a, b;
            SplineEnds(spline, out a, out b);
            double err = Math.Min(Dist(a, expectA) + Dist(b, expectB), Dist(a, expectB) + Dist(b, expectA));
            trace(string.Format(CultureInfo.InvariantCulture, "    → 端点誤差 {0:0.0e+0} mm", err));
            if (err > 1e-5 * Math.Max(1.0, expectA.Length))
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "方程式駆動曲線の端点が期待と違います。期待 ({0:0.####},{1:0.####})-({2:0.####},{3:0.####}) 実際 ({4:0.####},{5:0.####})-({6:0.####},{7:0.####}) mm",
                    expectA.X, expectA.Y, expectB.X, expectB.Y, a.X, a.Y, b.X, b.Y));
            return (SketchSegment)spline;
        }

        static void SplineEnds(SketchSpline sp, out Vec2 a, out Vec2 b)
        {
            var pts = (object[])sp.GetPoints2();
            var p0 = (SketchPoint)pts[0];
            var p1 = (SketchPoint)pts[pts.Length - 1];
            a = new Vec2(p0.X / MM, p0.Y / MM);
            b = new Vec2(p1.X / MM, p1.Y / MM);
        }

        static IEnumerable<SketchPoint> Ends(SketchSegment seg)
        {
            var line = seg as SketchLine;
            if (line != null) { yield return (SketchPoint)line.GetStartPoint2(); yield return (SketchPoint)line.GetEndPoint2(); yield break; }
            var arc = seg as SketchArc;
            if (arc != null) { yield return (SketchPoint)arc.GetStartPoint2(); yield return (SketchPoint)arc.GetEndPoint2(); yield break; }
            var sp = seg as SketchSpline;
            if (sp != null)
            {
                var pts = (object[])sp.GetPoints2();
                yield return (SketchPoint)pts[0];
                yield return (SketchPoint)pts[pts.Length - 1];
            }
        }

        static SketchPoint End(SketchSegment seg, int index)
        {
            int k = 0;
            foreach (var p in Ends(seg)) if (k++ == index) return p;
            throw new InvalidOperationException("スケッチの端点を取得できませんでした。");
        }

        /// <summary>同じ位置にある端点どうしを「点をマージ」で結合し、閉じた輪郭にする。</summary>
        void MergeEndpoints(List<SketchSegment> segs)
        {
            // 結合すると片方の点が消えるため、先に座標だけで組を決め、点そのものは結合の直前に取り直す
            var ends = new List<Tuple<SketchSegment, int, double, double>>();
            foreach (var s in segs)
            {
                int k = 0;
                foreach (var p in Ends(s)) ends.Add(Tuple.Create(s, k++, p.X, p.Y));
            }
            var used = new bool[ends.Count];
            int merged = 0;
            for (int i = 0; i < ends.Count; i++)
            {
                if (used[i]) continue;
                for (int j = i + 1; j < ends.Count; j++)
                {
                    if (used[j] || Math.Sqrt(Sq(ends[i].Item3 - ends[j].Item3) + Sq(ends[i].Item4 - ends[j].Item4)) > 1e-8) continue;
                    used[i] = used[j] = true;
                    SketchPoint a = End(ends[i].Item1, ends[i].Item2), b = End(ends[j].Item1, ends[j].Item2);
                    doc.ClearSelection2(true);
                    a.Select4(false, null);
                    b.Select4(true, null);
                    doc.SketchAddConstraints("sgMERGEPOINTS");
                    merged++;
                    break; // 輪郭の角は必ず2点
                }
            }
            doc.ClearSelection2(true);
            trace("  端点を " + merged + " か所結合しました。");
        }

        void WriteProperties(GearShape g)
        {
            var cpm = doc.Extension.get_CustomPropertyManager("");
            Action<string, string> add = (k, v) => cpm.Add3(k, swCustomInfoText, v, swCustomPropertyDeleteAndAdd);
            add("歯車_種類", g.P.Internal ? "内歯車" : "外歯車");
            add("歯車_モジュール", F(g.Mn));
            add("歯車_歯数", g.Z.ToString(CultureInfo.InvariantCulture));
            add("歯車_圧力角", F(g.P.PressureAngleDeg));
            add("歯車_ねじれ角", F(g.P.HelixAngleDeg) + (g.P.HelixAngleDeg > 0 ? (g.P.LeftHand ? " 左" : " 右") : "") + (g.IsHerringbone ? "（山歯・手前側）" : ""));
            add("歯車_転位係数", F(g.P.ProfileShift));
            add("歯車_バックラッシュ", F(g.P.Backlash));
            add("歯車_基準円直径", F(2 * g.R));
            add("歯車_歯先円直径", F(2 * g.Ra));
            add("歯車_歯底円直径", F(2 * g.Rf));
        }

        static string F(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }
        static string N(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }
        static double Sq(double v) { return v * v; }
        static double Dist(Vec2 a, Vec2 b) { return Math.Sqrt(Sq(a.X - b.X) + Sq(a.Y - b.Y)); }
    }
}
