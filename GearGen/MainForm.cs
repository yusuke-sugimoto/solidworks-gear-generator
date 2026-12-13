// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace GearGen
{
    public class MainForm : Form
    {
        readonly NumericUpDown nModule, nTeeth, nPressure, nHelix, nWidth, nShift, nBacklash, nHa, nHf, nRho, nBore, nRim, nMateZ, nMateX;
        readonly ComboBox cHand, cType;
        readonly CheckBox chkNewDoc, chkPitch, chkHerringbone;
        readonly TextBox info, logBox;
        readonly Button btnBuild, btnMinShift;

        public MainForm()
        {
            Text = "歯車ジェネレーター for SOLIDWORKS";
            Font = new Font("Yu Gothic UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(760, 600);
            Size = new Size(940, 740);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(8) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            cType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            cType.Items.AddRange(new object[] { "外歯車", "内歯車" });
            cType.SelectedIndex = 0;
            Row(grid, "種類", cType);

            nModule = Num(grid, "モジュール m", 0.05m, 50m, 1m, 3, 0.25m);
            nTeeth = Num(grid, "歯数 z", 3, 1000, 20, 0, 1);
            nPressure = Num(grid, "圧力角 α [°]", 5, 40, 20, 2, 0.5m);
            nHelix = Num(grid, "ねじれ角 β [°]（0=平歯車）", 0, 60, 0, 2, 1);
            cHand = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            cHand.Items.AddRange(new object[] { "右ねじれ", "左ねじれ" });
            cHand.SelectedIndex = 0;
            Row(grid, "ねじれ方向", cHand);
            chkHerringbone = new CheckBox { Text = "山歯（中央で折り返す）", AutoSize = true };
            Row(grid, "", chkHerringbone);
            nWidth = Num(grid, "歯幅 b [mm]（山歯は全体）", 0.1m, 10000, 10, 3, 1);

            var shiftPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            nShift = new NumericUpDown { Minimum = -2, Maximum = 3, DecimalPlaces = 3, Increment = 0.05m, Width = 100 };
            btnMinShift = new Button { Text = "切り下げ回避の最小値", AutoSize = true };
            btnMinShift.Click += (s, e) => SetMinShift();
            shiftPanel.Controls.Add(nShift);
            shiftPanel.Controls.Add(btnMinShift);
            Row(grid, "転位係数 x", shiftPanel);

            nBacklash = Num(grid, "バックラッシュ j [mm]", 0, 10, 0, 3, 0.01m);
            nHa = Num(grid, "歯末のたけ係数 ha*", 0.1m, 2, 1, 3, 0.05m);
            nHf = Num(grid, "歯元のたけ係数 hf*", 0.1m, 3, 1.25m, 3, 0.05m);
            nRho = Num(grid, "歯元R係数 ρ*（工具歯先R）", 0, 1, 0.38m, 3, 0.02m);
            nBore = Num(grid, "軸穴径 [mm]（0=なし）", 0, 10000, 0, 3, 1);
            nRim = Num(grid, "外周リム厚 [mm]（内歯車）", 0.1m, 1000, 5, 3, 1);
            nMateZ = Num(grid, "相手歯数（計算用）", 3, 1000, 40, 0, 1);
            nMateX = Num(grid, "相手の転位係数", -2, 3, 0, 3, 0.05m);

            chkNewDoc = new CheckBox { Text = "新規部品に作成", Checked = true, AutoSize = true };
            chkPitch = new CheckBox { Text = "基準円の参照スケッチを作成", Checked = true, AutoSize = true };
            Row(grid, "", chkNewDoc);
            Row(grid, "", chkPitch);

            btnBuild = new Button { Text = "SOLIDWORKS に作成", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
            btnBuild.Click += (s, e) => Build();
            Row(grid, "", btnBuild);

            info = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, Font = new Font("BIZ UDGothic", 9f) };
            logBox = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };

            var right = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            right.Panel1.Controls.Add(Group("計算結果", info));
            right.Panel2.Controls.Add(Group("ログ", logBox));

            var split = new SplitContainer { Dock = DockStyle.Fill };
            split.Panel1.Controls.Add(grid);
            split.Panel2.Controls.Add(right);
            var tabs = new TabControl { Dock = DockStyle.Fill };
            var single = new TabPage("歯車1枚"); single.Controls.Add(split);
            var planetary = new TabPage("遊星歯車セット"); planetary.Controls.Add(new PlanetaryPanel());
            tabs.TabPages.Add(single);
            tabs.TabPages.Add(planetary);
            Controls.Add(tabs);
            Load += (s, e) => { split.SplitterDistance = Math.Min(split.Width - 300, grid.PreferredSize.Width + 30); right.SplitterDistance = (int)(right.Height * 0.68); };

            foreach (Control c in new Control[] { nModule, nTeeth, nPressure, nHelix, nWidth, nShift, nBacklash, nHa, nHf, nRho, nBore, nRim, nMateZ, nMateX })
                ((NumericUpDown)c).ValueChanged += (s, e) => UpdateInfo();
            cHand.SelectedIndexChanged += (s, e) => UpdateInfo();
            chkHerringbone.CheckedChanged += (s, e) => UpdateInfo();
            cType.SelectedIndexChanged += (s, e) => TypeChanged();
            UpdateInfo();
        }

        internal static Control Group(string title, Control inner)
        {
            var g = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(6) };
            g.Controls.Add(inner);
            return g;
        }

        internal static void Row(TableLayoutPanel grid, string label, Control c)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 3, 3) });
            c.Margin = new Padding(3, 3, 3, 3);
            grid.Controls.Add(c);
        }

        internal static NumericUpDown Num(TableLayoutPanel grid, string label, decimal min, decimal max, decimal val, int dec, decimal inc)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, Value = val, DecimalPlaces = dec, Increment = inc, Width = 100 };
            Row(grid, label, n);
            return n;
        }

        GearParams ReadParams()
        {
            return new GearParams
            {
                Module = (double)nModule.Value,
                Teeth = (int)nTeeth.Value,
                PressureAngleDeg = (double)nPressure.Value,
                HelixAngleDeg = (double)nHelix.Value,
                LeftHand = cHand.SelectedIndex == 1,
                Herringbone = chkHerringbone.Checked && nHelix.Value > 0,
                FaceWidth = (double)nWidth.Value,
                ProfileShift = (double)nShift.Value,
                Backlash = (double)nBacklash.Value,
                AddendumCoeff = (double)nHa.Value,
                DedendumCoeff = (double)nHf.Value,
                RootRadiusCoeff = (double)nRho.Value,
                BoreDiameter = (double)nBore.Value,
                Internal = cType.SelectedIndex == 1,
                RimThickness = (double)nRim.Value,
            };
        }

        bool updating;

        void TypeChanged()
        {
            updating = true;
            if (cType.SelectedIndex == 1)
            {
                // 内歯車は歯先を低くしないと相手の歯元に当たりやすい
                if (nHa.Value == 1m) nHa.Value = 0.8m;
                if (nTeeth.Value <= nMateZ.Value) { nTeeth.Value = 60; nMateZ.Value = 24; }
            }
            else if (nHa.Value == 0.8m) nHa.Value = 1m;
            updating = false;
            UpdateInfo();
        }

        void SetMinShift()
        {
            try
            {
                var p = ReadParams();
                p.ProfileShift = 0;
                var g = new GearGeometry(p);
                decimal x = (decimal)Math.Ceiling(Math.Max(0, g.MinShiftNoUndercut) * 1000) / 1000m;
                nShift.Value = Math.Min(nShift.Maximum, x);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        }

        void UpdateInfo()
        {
            if (updating) return;
            bool ring = cType.SelectedIndex == 1;
            nBore.Enabled = btnMinShift.Enabled = !ring;
            nRim.Enabled = ring;
            cHand.Enabled = chkHerringbone.Enabled = nHelix.Value > 0;
            try
            {
                var g = GearShape.Create(ReadParams());
                var sb = new StringBuilder();
                Action<string, double, string> L = (k, v, u) => sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-14}{1,12:0.####} {2}", k, v, u));
                L("基準円直径 d", 2 * g.R, "mm");
                L("歯先円直径 da", 2 * g.Ra, ring ? "mm（内径）" : "mm");
                L("歯底円直径 df", 2 * g.Rf, "mm");
                L("基礎円直径 db", 2 * g.Rb, "mm");
                if (ring) L("外径", 2 * g.BlankOuterRadius, "mm");
                if (g.Beta > 0)
                {
                    L("正面モジュール", g.Mt, "");
                    L("正面圧力角", g.AlphaT * 180 / Math.PI, "°");
                    L("リード", Math.PI * 2 * g.R / Math.Tan(g.Beta), "mm");
                    L(g.IsHerringbone ? "片側のねじれ" : "歯幅でのねじれ", Math.Abs(g.TwistAngle) * 180 / Math.PI, "°");
                }
                L("円弧歯厚 s", g.S, "mm");
                L("歯先厚 sa", g.TipThickness, "mm");
                var ext = g as GearGeometry;
                var inn = g as InternalGearGeometry;
                if (ext != null)
                {
                    L("工具歯先R ρ", ext.Rho, "mm");
                    L("最小転位係数", ext.MinShiftNoUndercut, "（切り下げ回避）");
                }
                else L("歯元R", inn.Rho, "mm");

                sb.AppendLine();
                int mz = (int)nMateZ.Value;
                double mx = (double)nMateX.Value;
                try
                {
                    double a, aw;
                    g.CenterDistance(mz, mx, out a, out aw);
                    sb.AppendLine("相手（外歯車 z" + mz + "）と組んだとき");
                    L("中心距離 a", a, "mm");
                    L("噛み合い圧力角", aw, "°");
                    if (inn != null)
                    {
                        double pen = MeshCheck.MaxPenetration(inn, inn.MakeMate(mz, mx), a, 60, 12);
                        if (pen > 1e-4 * g.Mn)
                            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "⚠ 干渉あり: 歯が最大 {0:0.###} mm ぶつかります。\r\n   歯末のたけ係数を下げる、転位係数を上げる、歯数差を大きくする、のいずれかを試してください。", pen));
                        else sb.AppendLine("干渉: なし");
                    }
                    if (g.Beta > 0) sb.AppendLine((ring ? "相手のねじれ方向: 同じ向き" : "相手のねじれ方向: 逆向き") + (g.IsHerringbone ? "（相手も山歯にする）" : ""));
                }
                catch (ArgumentException ex) { sb.AppendLine("相手との計算: " + ex.Message); }

                sb.AppendLine();
                if (ext != null) sb.AppendLine(ext.Undercut ? "切り下げ: あり（工具創成どおりの形状）" : "切り下げ: なし");
                foreach (var w in g.Warnings) sb.AppendLine("⚠ " + w);
                info.Text = sb.ToString();
                btnBuild.Enabled = true;
            }
            catch (Exception ex)
            {
                info.Text = "入力エラー: " + ex.Message;
                btnBuild.Enabled = false;
            }
        }

        void Log(string s)
        {
            logBox.AppendText(DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine);
            logBox.Update();
        }

        void Build()
        {
            btnBuild.Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                var g = GearShape.Create(ReadParams());
                new SwGearBuilder(Log).Build(g, chkNewDoc.Checked, chkPitch.Checked);
            }
            catch (Exception ex)
            {
                Log("エラー: " + SwBusy.Message(ex));
                MessageBox.Show(this, SwBusy.Message(ex), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                Cursor = Cursors.Default;
                btnBuild.Enabled = true;
            }
        }
    }
}
