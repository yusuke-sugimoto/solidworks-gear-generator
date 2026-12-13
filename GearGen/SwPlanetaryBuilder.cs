// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SolidWorks.Interop.sldworks;

namespace GearGen
{
    /// <summary>遊星歯車セットを、部品ファイル3つ＋アセンブリとして新しいフォルダーに出力する。</summary>
    public class SwPlanetaryBuilder
    {
        const double MM = 0.001;
        const int swDefaultTemplateAssembly = 9, swSaveAsOptions_Silent = 1;
        readonly Action<string> log;
        public SwPlanetaryBuilder(Action<string> log) { this.log = log; }

        public static string DefaultFolder
        {
            get { return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), "SolidWorks", "gears"); }
        }

        /// <returns>アセンブリのパス。</returns>
        public string Build(PlanetarySet set, string baseFolder)
        {
            foreach (var c in set.Checks) if (!c.Ok) throw new InvalidOperationException("歯車の組み合わせが不正なため中止しました。\r\n" + c.Text);
            SldWorks app = SwGearBuilder.Connect();
            using (new SwBusy(app)) return BuildCore(app, set, baseFolder);
        }

        string BuildCore(SldWorks app, PlanetarySet set, string baseFolder)
        {
            string template = app.GetUserPreferenceStringValue(swDefaultTemplateAssembly);
            if (string.IsNullOrEmpty(template)) throw new InvalidOperationException("既定のアセンブリテンプレートが設定されていません（オプション → 既定のテンプレート）。");

            // SOLIDWORKS は同名ファイルを同時に開けないため、ファイル名にも時刻を付ける
            var p = set.P;
            string id = DateTime.Now.ToString("yyMMdd_HHmmss");
            string folder = Path.Combine(baseFolder, string.Format(CultureInfo.InvariantCulture, "planetary_m{0}_S{1}-P{2}x{3}-R{4}_{5}", p.Module, p.Sun, p.Planet, p.Count, p.Ring, id));
            if (Directory.Exists(folder)) throw new InvalidOperationException("出力フォルダーが既にあります: " + folder);
            Directory.CreateDirectory(folder);
            log("保存先: " + folder);

            var files = new Dictionary<GearShape, string>();
            files[set.Ring] = MakePart(set.Ring, Path.Combine(folder, "ring_z" + p.Ring + "_" + id + ".SLDPRT"), "うち歯車");
            files[set.Sun] = MakePart(set.Sun, Path.Combine(folder, "sun_z" + p.Sun + "_" + id + ".SLDPRT"), "太陽歯車");
            files[set.Planet] = MakePart(set.Planet, Path.Combine(folder, "planet_z" + p.Planet + "_" + id + ".SLDPRT"), "遊星歯車");

            log("アセンブリに配置中…");
            var doc = (ModelDoc2)app.NewDocument(template, 0, 0, 0);
            if (doc == null) throw new InvalidOperationException("アセンブリを作成できませんでした。");
            var asm = (AssemblyDoc)doc;
            var math = (MathUtility)app.GetMathUtility();
            foreach (var pl in set.Place(0))
            {
                Component2 comp = asm.AddComponent5(files[pl.Gear], 0, "", false, "", pl.Position.X * MM, pl.Position.Y * MM, 0);
                if (comp == null) throw new InvalidOperationException(pl.Role + "をアセンブリに追加できませんでした。");
                PlaceComponent(doc, asm, math, comp, pl);
            }
            doc.ForceRebuild3(false);
            doc.ClearSelection2(true);
            doc.ShowNamedView2("", 7);
            doc.ViewZoomtofit2();
            string asmPath = Path.Combine(folder, "planetary_set_" + id + ".SLDASM");
            foreach (string f in files.Values) app.CloseDoc(Path.GetFileName(f)); // 保存済み。アセンブリ側では開いたまま
            CheckInterference(asm);
            Save(doc, asmPath); // 干渉チェックで「変更あり」になるため最後に保存する
            log("完了しました。");
            return asmPath;
        }

        string MakePart(GearShape g, string path, string role)
        {
            log(role + "（z" + g.Z + "）を作成中…");
            var b = new SwGearBuilder(s => log("  " + s));
            b.Build(g, true, true);
            Save(b.Document, path);
            return path;
        }

        void Save(ModelDoc2 doc, string path)
        {
            int err = 0, warn = 0;
            bool ok = doc.Extension.SaveAs3(path, 0, swSaveAsOptions_Silent, null, null, ref err, ref warn);
            if (!ok || !File.Exists(path)) throw new InvalidOperationException("保存できませんでした（エラー " + err + "）: " + path);
            log("  保存: " + Path.GetFileName(path));
        }

        void PlaceComponent(ModelDoc2 doc, AssemblyDoc asm, MathUtility math, Component2 comp, Placement pl)
        {
            if (comp.IsFixed()) { doc.ClearSelection2(true); comp.Select4(false, null, false); asm.UnfixComponent(); }
            double c = Math.Cos(pl.Rotation), s = Math.Sin(pl.Rotation);
            var want = new double[] { c, s, 0, -s, c, 0, 0, 0, 1, pl.Position.X * MM, pl.Position.Y * MM, 0, 1, 0, 0, 0 };
            comp.Transform2 = (MathTransform)math.CreateTransform(want);
            doc.ClearSelection2(true);
            comp.Select4(false, null, false);
            asm.FixComponent();
            doc.ClearSelection2(true);
            var got = (double[])comp.Transform2.ArrayData;
            double err = 0;
            for (int i = 0; i < 12; i++) err = Math.Max(err, Math.Abs(got[i] - want[i]));
            if (err > 1e-8 || !comp.IsFixed()) throw new InvalidOperationException(pl.Role + "を正しい位置に固定できませんでした。");
            log("  " + pl.Role + " を配置して固定");
        }

        /// <summary>SOLIDWORKS の干渉認識で完成したアセンブリを確認する。</summary>
        void CheckInterference(AssemblyDoc asm)
        {
            var mgr = asm.InterferenceDetectionManager;
            try
            {
                mgr.TreatCoincidenceAsInterference = false;
                int n = mgr.GetInterferenceCount();
                double vol = 0;
                if (n > 0) foreach (object o in (object[])mgr.GetInterferences()) vol += ((Interference)o).Volume * 1e9;
                log(n == 0 ? "SOLIDWORKS の干渉チェック: 干渉なし"
                           : string.Format(CultureInfo.InvariantCulture, "⚠ SOLIDWORKS の干渉チェック: {0} か所、合計 {1:0.######} mm3", n, vol));
            }
            finally { mgr.Done(); }
        }
    }
}
