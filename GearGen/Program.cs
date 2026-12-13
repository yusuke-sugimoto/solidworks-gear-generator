// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace GearGen
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--build" || args[0] == "--inspect")) return Headless(args);
            if (args.Length > 2 && args[0] == "--probe")
            {
                // GearGen.exe --probe <log> <step>
                string path = args[1];
                Action<string> plog = s => File.AppendAllText(path, s + Environment.NewLine);
                try { new SwGearBuilder(plog, true).Probe(int.Parse(args[2])); return 0; }
                catch (Exception ex) { plog("エラー: " + ex); return 1; }
            }
            if (args.Length > 2 && args[0] == "--stress")
            {
                // GearGen.exe --stress <log> <回数>  歯車を作っては（保存せずに）閉じる耐久テスト。閉じるのは自分が作った部品だけ
                Action<string> l = s => File.AppendAllText(args[1], s + Environment.NewLine);
                int done = 0;
                try
                {
                    var app = SwGearBuilder.Connect();
                    for (; done < int.Parse(args[2]); done++)
                    {
                        var q = new GearParams { Teeth = 18 + done % 3 * 6, BoreDiameter = 5, HelixAngleDeg = done % 4 == 3 ? 20 : 0, LeftHand = done % 8 == 7 };
                        if (done % 5 == 4) { q.Internal = true; q.Teeth = 60; q.AddendumCoeff = 0.8; }
                        var w = System.Diagnostics.Stopwatch.StartNew();
                        var b = new SwGearBuilder(s => { if (s.Contains("注意") || s.Contains("警告")) l(s); });
                        b.Build(GearShape.Create(q), true, true);
                        string title = b.Document.GetTitle();
                        l((done + 1) + ": " + title + " z" + q.Teeth + (q.Internal ? " 内" : "") + " β" + q.HelixAngleDeg + "  " + w.Elapsed.TotalSeconds.ToString("0.0") + " s");
                        app.CloseDoc(title);
                    }
                    l("耐久テスト完了 " + done + " 回");
                    return 0;
                }
                catch (Exception ex) { l("失敗（成功 " + done + " 回）: " + SwBusy.Message(ex) + Environment.NewLine + ex); return 1; }
            }
            if (args.Length > 1 && args[0] == "--planetary")
            {
                // GearGen.exe --planetary <log> <保存先> [S P R 個数 ねじれ角]
                Action<string> l = s => File.AppendAllText(args[1], s + Environment.NewLine);
                try
                {
                    var q = new PlanetaryParams();
                    if (args.Length > 6) { q.Sun = int.Parse(args[3]); q.Planet = int.Parse(args[4]); q.Ring = int.Parse(args[5]); q.Count = int.Parse(args[6]); }
                    if (args.Length > 7) q.HelixAngleDeg = double.Parse(args[7], CultureInfo.InvariantCulture);
                    l("ASM=" + new SwPlanetaryBuilder(l).Build(new PlanetarySet(q), args.Length > 2 ? args[2] : SwPlanetaryBuilder.DefaultFolder));
                    return 0;
                }
                catch (Exception ex) { l("エラー: " + ex); return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        // 例: GearGen.exe --build log=C:\tmp\log.txt m=1 z=20 beta=20 b=10 x=0 j=0.05 bore=5 left=0
        static int Headless(string[] args)
        {
            string logPath = null, bmp = null;
            var p = new GearParams();
            for (int i = 1; i < args.Length; i++)
            {
                int eq = args[i].IndexOf('=');
                if (eq < 0) continue;
                string k = args[i].Substring(0, eq).ToLowerInvariant(), v = args[i].Substring(eq + 1);
                Func<double> d = () => double.Parse(v, CultureInfo.InvariantCulture);
                switch (k)
                {
                    case "log": logPath = v; break;
                    case "bmp": bmp = v; break;
                    case "m": p.Module = d(); break;
                    case "z": p.Teeth = int.Parse(v, CultureInfo.InvariantCulture); break;
                    case "alpha": p.PressureAngleDeg = d(); break;
                    case "beta": p.HelixAngleDeg = d(); break;
                    case "left": p.LeftHand = v == "1"; break;
                    case "herringbone": p.Herringbone = v == "1"; break;
                    case "b": p.FaceWidth = d(); break;
                    case "x": p.ProfileShift = d(); break;
                    case "j": p.Backlash = d(); break;
                    case "ha": p.AddendumCoeff = d(); break;
                    case "hf": p.DedendumCoeff = d(); break;
                    case "rho": p.RootRadiusCoeff = d(); break;
                    case "internal": p.Internal = v == "1"; break;
                    case "rim": p.RimThickness = d(); break;
                    case "bore": p.BoreDiameter = d(); break;
                }
            }
            Action<string> log = s => { if (logPath != null) File.AppendAllText(logPath, s + Environment.NewLine); };
            try
            {
                var g = GearShape.Create(p);
                if (args[0] == "--inspect") return SwInspector.Run(g, bmp, log) ? 0 : 2;
                foreach (var w in g.Warnings) log("警告: " + w);
                new SwGearBuilder(log, true).Build(g, true, true);
                return 0;
            }
            catch (Exception ex)
            {
                log("エラー: " + ex);
                return 1;
            }
        }
    }
}
