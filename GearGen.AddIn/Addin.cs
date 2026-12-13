// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swpublished;

[assembly: ComVisible(false)]

namespace GearGen.AddIn
{
    /// <summary>
    /// SOLIDWORKS の「ツール」メニューとリボンに、GearGen.exe を開くボタンを追加するだけのアドイン。
    /// 歯車の作成は GearGen.exe が行う。GUID を変えたら installer/setup の ps1 も変えること。
    /// </summary>
    [ComVisible(true), Guid("B8E0A3C5-6F0D-4B7E-9C52-3D1F7A64E9B2"), ProgId("GearGen.AddIn"), ClassInterface(ClassInterfaceType.AutoDispatch)]
    public class Addin : ISwAddin
    {
        const int GroupId = 0x4752, CmdId = 1;
        const int swMenuItem = 1, swToolbarItem = 2, swTextBelow = 2, swDocPART = 1, swDocASSEMBLY = 2;
        const string Name = "歯車ジェネレーター";
        ISldWorks app;
        ICommandManager manager;

        public bool ConnectToSW(object ThisSW, int Cookie)
        {
            try
            {
                app = (ISldWorks)ThisSW;
                app.SetAddinCallbackInfo2(0, this, Cookie);
                manager = app.GetCommandManager(Cookie);
                AddCommands();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(Name + "のボタンを追加できませんでした。\r\n" + ex.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        public bool DisconnectFromSW()
        {
            try { if (manager != null) manager.RemoveCommandGroup2(GroupId, true); } catch (COMException) { }
            manager = null;
            app = null;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return true;
        }

        static string Folder { get { return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); } }

        void AddCommands()
        {
            // 以前のバージョンとボタン構成が違うときは、SOLIDWORKS が覚えている配置を使わない
            object saved;
            bool known = manager.GetGroupDataFromRegistry(GroupId, out saved);
            var ids = saved as int[];
            bool ignore = known && (ids == null || ids.Length != 1 || ids[0] != CmdId);

            int err = 0;
            ICommandGroup g = manager.CreateCommandGroup2(GroupId, Name, "歯車・遊星歯車セットを作成", "歯車・遊星歯車セットを作成", -1, ignore, ref err);
            if (g == null) throw new InvalidOperationException("コマンドグループを作成できませんでした（エラー " + err + "）。");
            var icons = new[] { 20, 32, 40, 64, 96, 128 }.Select(n => Path.Combine(Folder, "icons", "gear" + n + ".png")).ToArray();
            if (icons.All(File.Exists)) { g.IconList = icons; g.MainIconList = icons; }
            int index = g.AddCommandItem2(Name, -1, "歯車ジェネレーターの画面を開く", Name, 0, "OpenGearGen", "CanOpen", CmdId, swMenuItem | swToolbarItem);
            g.HasMenu = true;
            g.HasToolbar = true;
            if (!g.Activate()) throw new InvalidOperationException("コマンドグループを有効にできませんでした。");

            foreach (int type in new[] { swDocPART, swDocASSEMBLY })
            {
                ICommandTab tab = manager.GetCommandTab(type, "歯車");
                if (tab != null && ignore) { manager.RemoveCommandTab((CommandTab)tab); tab = null; }
                if (tab != null) continue;
                tab = manager.AddCommandTab(type, "歯車");
                if (tab == null) continue;
                ICommandTabBox box = tab.AddCommandTabBox();
                box.AddCommands(new[] { g.get_CommandID(index) }, new[] { swTextBelow });
            }
        }

        // ここから下は SOLIDWORKS が名前で呼び出す
        public int CanOpen() { return 1; }

        public void OpenGearGen()
        {
            try
            {
                string exe = Path.Combine(Folder, "GearGen.exe");
                foreach (var p in Process.GetProcessesByName("GearGen"))
                    if (p.SessionId == Process.GetCurrentProcess().SessionId && p.MainWindowHandle != IntPtr.Zero)
                    {
                        if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);
                        SetForegroundWindow(p.MainWindowHandle);
                        return;
                    }
                if (!File.Exists(exe)) throw new FileNotFoundException("GearGen.exe が見つかりません。インストールし直してください。\r\n" + exe);
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Folder });
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    }
}
