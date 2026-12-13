// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace GearGen
{
    /// <summary>遊星歯車セットの画面。歯数と減速比を相互に計算し、固定した値は変えない。</summary>
    public class PlanetaryPanel : UserControl
    {
        readonly NumericUpDown nSun, nPlanet, nRing, nRatio, nCount, nTol, nModule, nPressure, nHelix, nWidth, nBacklash, nSunBore, nPlanetBore, nRim;
        readonly CheckBox kSun, kPlanet, kRing, kRatio, kHerringbone;
        readonly TextBox folder, logBox;
        readonly RichTextBox result;
        readonly Button btnBuild;
        bool updating;
        string solveError;

        public PlanetaryPanel()
        {
            Dock = DockStyle.Fill;
            var d = new PlanetaryParams();
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(8) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            nSun = LockNum(grid, "太陽歯車の歯数", PlanetarySolver.MinTeeth, PlanetarySolver.MaxSmall, d.Sun, 0, 1, PlanetaryField.Sun, out kSun);
            nPlanet = LockNum(grid, "遊星歯車の歯数", PlanetarySolver.MinTeeth, PlanetarySolver.MaxSmall, d.Planet, 0, 1, PlanetaryField.Planet, out kPlanet);
            nRing = LockNum(grid, "うち歯車の歯数", 18, PlanetarySolver.MaxRing, d.Ring, 0, 1, PlanetaryField.Ring, out kRing);
            nRatio = LockNum(grid, "減速比（うち歯車を固定）", 2.1m, 30, (decimal)d.Ratio, 3, 0.1m, PlanetaryField.Ratio, out kRatio);
            nTol = MainForm.Num(grid, "減速比の許容誤差 [%]（固定時）", 0, 20, 3, 1, 0.5m);
            nCount = MainForm.Num(grid, "遊星歯車の個数", 2, 8, d.Count, 0, 1);
            nModule = MainForm.Num(grid, "モジュール m", 0.05m, 50, 1, 3, 0.25m);
            nPressure = MainForm.Num(grid, "圧力角 α [°]", 5, 40, 20, 2, 0.5m);
            nHelix = MainForm.Num(grid, "ねじれ角 β [°]（0=平歯車）", 0, 45, 0, 2, 1);
            kHerringbone = new CheckBox { Text = "山歯（中央で折り返す）", AutoSize = true, Enabled = false };
            MainForm.Row(grid, "", kHerringbone);
            nWidth = MainForm.Num(grid, "歯幅 b [mm]（山歯は全体）", 0.1m, 10000, 10, 3, 1);
            nBacklash = MainForm.Num(grid, "バックラッシュ j [mm]", 0, 10, 0.15m, 3, 0.01m);
            nSunBore = MainForm.Num(grid, "太陽の軸穴径 [mm]（0=なし）", 0, 10000, 5, 3, 1);
            nPlanetBore = MainForm.Num(grid, "遊星の軸穴径 [mm]（0=なし）", 0, 10000, 5, 3, 1);
            nRim = MainForm.Num(grid, "うち歯車のリム厚 [mm]", 0.1m, 1000, 5, 3, 1);

            var fp = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            folder = new TextBox { Width = 190, Text = SwPlanetaryBuilder.DefaultFolder };
            var browse = new Button { Text = "参照…", AutoSize = true };
            browse.Click += (s, e) => { using (var f = new FolderBrowserDialog { SelectedPath = folder.Text }) if (f.ShowDialog(this) == DialogResult.OK) folder.Text = f.SelectedPath; };
            fp.Controls.Add(folder); fp.Controls.Add(browse);
            MainForm.Row(grid, "保存先（中に新しいフォルダーを作成）", fp);

            btnBuild = new Button { Text = "検証してアセンブリを作成", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
            btnBuild.Click += (s, e) => Build();
            MainForm.Row(grid, "", btnBuild);

            result = new RichTextBox { ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = SystemColors.Window };
            logBox = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
            var right = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            right.Panel1.Controls.Add(MainForm.Group("検証結果", result));
            right.Panel2.Controls.Add(MainForm.Group("ログ", logBox));
            var split = new SplitContainer { Dock = DockStyle.Fill };
            split.Panel1.Controls.Add(grid);
            split.Panel2.Controls.Add(right);
            Controls.Add(split);
            Load += (s, e) => { split.SplitterDistance = Math.Max(100, Math.Min(split.Width - 300, grid.PreferredSize.Width + 30)); right.SplitterDistance = (int)(right.Height * 0.68); };

            nCount.ValueChanged += (s, e) => Solve(PlanetaryField.Other);
            nTol.ValueChanged += (s, e) => Solve(PlanetaryField.Other);
            foreach (var n in new[] { nModule, nPressure, nHelix, nWidth, nBacklash, nSunBore, nPlanetBore, nRim }) n.ValueChanged += (s, e) => ShowResult();
            nHelix.ValueChanged += (s, e) => kHerringbone.Enabled = nHelix.Value > 0;
            kHerringbone.CheckedChanged += (s, e) => ShowResult();
            ShowResult();
        }

        NumericUpDown LockNum(TableLayoutPanel grid, string label, decimal min, decimal max, decimal val, int dec, decimal inc, PlanetaryField field, out CheckBox box)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, Value = val, DecimalPlaces = dec, Increment = inc, Width = 100 };
            var k = new CheckBox { Text = "固定", AutoSize = true, Margin = new Padding(8, 5, 3, 3) };
            k.CheckedChanged += (s, e) => { n.Enabled = !k.Checked; Solve(PlanetaryField.Other); };
            n.ValueChanged += (s, e) => Solve(field);
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            p.Controls.Add(n); p.Controls.Add(k);
            MainForm.Row(grid, label, p);
            box = k;
            return n;
        }

        PlanetaryParams Read()
        {
            return new PlanetaryParams
            {
                Sun = (int)nSun.Value, Planet = (int)nPlanet.Value, Ring = (int)nRing.Value, Ratio = (double)nRatio.Value, Count = (int)nCount.Value,
                LockSun = kSun.Checked, LockPlanet = kPlanet.Checked, LockRing = kRing.Checked, LockRatio = kRatio.Checked, RatioTolerance = (double)nTol.Value / 100,
                Module = (double)nModule.Value, PressureAngleDeg = (double)nPressure.Value, HelixAngleDeg = (double)nHelix.Value, Herringbone = kHerringbone.Checked && nHelix.Value > 0, FaceWidth = (double)nWidth.Value,
                Backlash = (double)nBacklash.Value, SunBore = (double)nSunBore.Value, PlanetBore = (double)nPlanetBore.Value, RimThickness = (double)nRim.Value,
            };
        }

        void Solve(PlanetaryField edited)
        {
            if (updating || btnBuild == null) return;
            var p = Read();
            updating = true;
            try
            {
                if (PlanetarySolver.Solve(p, edited))
                {
                    solveError = null;
                    nSun.Value = p.Sun; nPlanet.Value = p.Planet; nRing.Value = p.Ring;
                    if (!p.LockRatio) nRatio.Value = Math.Max(nRatio.Minimum, Math.Min(nRatio.Maximum, (decimal)Math.Round(p.ActualRatio, 3)));
                }
                else solveError = "この値と「固定」の組み合わせでは、成り立つ歯数がありません。固定を1つ外すか、値を変えてください。";
            }
            finally { updating = false; }
            ShowResult();
        }

        PlanetarySet ShowResult()
        {
            if (updating) return null;
            var set = new PlanetarySet(Read());
            var p = set.P;
            bool ok = solveError == null && set.IsValid;
            result.Clear();
            Line(ok ? "作成できます" : "作成できません", ok ? Color.Green : Color.Firebrick, true);
            if (solveError != null) Line(solveError, Color.Firebrick, false);
            Line("", Color.Black, false);
            foreach (var c in set.Checks)
                Line((c.Ok ? (c.Warning ? "⚠ " : "✓ ") : "✕ ") + c.Text, c.Ok ? (c.Warning ? Color.DarkOrange : Color.Black) : Color.Firebrick, false);
            if (set.Ring != null)
            {
                Line("", Color.Black, false);
                Line(string.Format(CultureInfo.InvariantCulture, "実際の減速比  {0:0.####}", p.ActualRatio), Color.Black, true);
                Line(string.Format(CultureInfo.InvariantCulture, "中心距離（太陽―遊星）  {0:0.###} mm", set.CenterDistance), Color.Black, false);
                Line(string.Format(CultureInfo.InvariantCulture, "外径  {0:0.###} mm", 2 * set.Ring.BlankOuterRadius), Color.Black, false);
            }
            result.SelectionStart = 0;
            btnBuild.Enabled = ok;
            return ok ? set : null;
        }

        void Line(string s, Color c, bool bold)
        {
            result.SelectionStart = result.TextLength;
            result.SelectionColor = c;
            result.SelectionFont = new Font(Font, bold ? FontStyle.Bold : FontStyle.Regular);
            result.AppendText(s + "\n");
        }

        void Log(string s)
        {
            logBox.AppendText(DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine);
            logBox.Update();
        }

        void Build()
        {
            var set = ShowResult(); // 出力直前にもう一度検証する
            if (set == null) return;
            Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                if (!Path.IsPathRooted(folder.Text)) throw new InvalidOperationException("保存先を C:\\ から始まる形で指定してください。");
                new SwPlanetaryBuilder(Log).Build(set, folder.Text);
            }
            catch (Exception ex)
            {
                Log("エラー: " + SwBusy.Message(ex));
                MessageBox.Show(this, SwBusy.Message(ex), "遊星歯車セット", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { Cursor = Cursors.Default; Enabled = true; }
        }
    }
}
