// SPDX-License-Identifier: GPL-3.0-or-later
// SOLIDWORKS との組み合わせに関する追加の許可: LICENSE-EXCEPTION.md
using System;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;

namespace GearGen
{
    /// <summary>
    /// 作業中、SOLIDWORKS に「コマンド実行中」と伝える。
    /// 別プロセスから API を連続で呼ぶと、呼び出しの合間に SOLIDWORKS のアイドル処理（ツールバー更新）が割り込み、
    /// スケッチ編集中だとまれに落ちる（R2027x のジャーナルで 2 回とも同じ場所を確認: CAmApp::OnIdle → uiModelDoc_c::conditionalBlockCmd）。
    /// </summary>
    public sealed class SwBusy : IDisposable
    {
        readonly SldWorks app; readonly bool old;
        public SwBusy(SldWorks app) { this.app = app; old = app.CommandInProgress; app.CommandInProgress = true; }
        public void Dispose() { Quiet(() => app.CommandInProgress = old); }

        /// <summary>後始末用。SOLIDWORKS が既に終了していても、元のエラーを隠さない。</summary>
        public static void Quiet(Action a) { try { a(); } catch (COMException) { } }

        /// <summary>SOLIDWORKS が終了して接続が切れたエラーか。</summary>
        public static bool IsDisconnected(Exception ex)
        {
            var c = ex as COMException;
            return c != null && (c.ErrorCode == unchecked((int)0x800706BA) || c.ErrorCode == unchecked((int)0x800706BE) || c.ErrorCode == unchecked((int)0x80010108));
        }

        public static string Message(Exception ex)
        {
            return IsDisconnected(ex) ? "作成中に SOLIDWORKS が終了しました。SOLIDWORKS を起動し直してからもう一度お試しください。" : ex.Message;
        }
    }
}
