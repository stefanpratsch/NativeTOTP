// SPDX-License-Identifier: MIT
/*
MIT License

Copyright (c) 2026 NativeTotp contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
*/
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using KeePass.App.Configuration;
using KeePass.Plugins;
using KeePass.UI;
using KeePass.Util;
using KeePassLib;

[assembly: AssemblyCopyright("Copyright (c) 2026 NativeTotp contributors")]
[assembly: AssemblyTitle("NativeTotp")]
[assembly: AssemblyProduct("KeePass Plugin")]
[assembly: AssemblyDescription("Display TOTP codes, a countdown, and locally generated QR codes.")]
[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]

namespace NativeTotp
{
    public sealed class NativeTotpExt : Plugin
    {
        private ColumnProviderPool pool;
        private TotpColumn column;
        private Timer timer;
        private ListView list;
        private long previous = -1;

        public override bool Initialize(IPluginHost host)
        {
            // Register the column before the main window finishes loading.
            if (host == null || host.ColumnProviderPool == null) return false;
            pool = host.ColumnProviderPool;
            column = new TotpColumn();
            pool.Add(column);
            if (host.MainWindow == null) return true;
            timer = new Timer();
            // Poll for a second boundary and refresh the list once per second.
            timer.Interval = 100;
            timer.Tick += Tick;
            timer.Start();
            return true;
        }

        public override void Terminate()
        {
            if (timer != null)
            {
                timer.Stop();
                timer.Tick -= Tick;
                timer.Dispose();
                timer = null;
            }
            if (pool != null && column != null) pool.Remove(column);
            pool = null;
            column = null;
            list = null;
        }

        public override ToolStripMenuItem GetMenuItem(PluginMenuType type)
        {
            if (type != PluginMenuType.Entry) return null;
            ToolStripMenuItem menu = new ToolStripMenuItem("TOTP");
            ToolStripMenuItem show = new ToolStripMenuItem("Show QR Code");
            menu.DropDownItems.Add(show);
            menu.DropDownOpening += delegate {
                show.Enabled = TransferWindow.CanShow();
            };
            show.Click += delegate { TransferWindow.ShowSelected(); };
            return menu;
        }

        private void Tick(object sender, EventArgs e)
        {
            long now = Totp.Now();
            if (now == previous) return;
            previous = now;
            KeePass.Forms.MainForm main = KeePass.Program.MainForm;
            if (main == null || main.IsDisposed || main.IsFileLocked(null) ||
                main.WindowState == FormWindowState.Minimized ||
                !main.DocumentManager.ActiveDatabase.IsOpen) return;

            List<AceColumn> columns = KeePass.Program.Config.MainWindow.EntryListColumns;
            int index = TotpColumn.Index(columns);
            if (index < 0) return;
            if (list == null || list.IsDisposed)
            {
                Control[] matches = main.Controls.Find("m_lvEntries", true);
                if (matches.Length != 1 || !(matches[0] is ListView)) return;
                list = (ListView)matches[0];
            }
            if (!list.IsHandleCreated || !list.Visible || list.Columns.Count != columns.Count ||
                list.Columns[index].Width <= 0) return;
            // Dragging a column leaves the subitem indices unchanged.
            for (int i = 0; i < list.Items.Count; ++i)
                TotpColumn.UpdateRow(list.Items[i], index, now);
        }
    }

    internal sealed class TotpColumn : ColumnProvider
    {
        internal const string Title = "TOTP (Time Left)";
        private readonly string[] names = { Title };
        public override string[] ColumnNames { get { return names; } }

        internal static int Index(List<AceColumn> columns)
        {
            for (int i = 0; i < columns.Count; ++i)
            {
                AceColumn c = columns[i];
                if (c.Type == AceColumnType.PluginExt && c.CustomName == Title)
                    return c.HideWithAsterisks ? -1 : i;
            }
            return -1;
        }

        internal static void UpdateRow(ListViewItem row, int index, long now)
        {
            PwListItem item = row.Tag as PwListItem;
            if (item == null || index < 0 || index >= row.SubItems.Count) return;
            string value = Totp.Render(item.Entry, now, true);
            if (row.SubItems[index].Text != value) row.SubItems[index].Text = value;
        }

        public override string GetCellData(string name, PwEntry entry)
        {
            return name == Title ? Totp.Render(entry, Totp.Now(), true) : "";
        }

        // Override the default action to exclude the countdown and preserve the access time.
        public override bool SupportsCellAction(string name) { return name == Title; }

        public override void PerformCellAction(string name, PwEntry entry)
        {
            KeePass.Forms.MainForm main = KeePass.Program.MainForm;
            if (name != Title || main == null || main.IsDisposed || main.IsFileLocked(null) ||
                !main.DocumentManager.ActiveDatabase.IsOpen ||
                Index(KeePass.Program.Config.MainWindow.EntryListColumns) < 0) return;
            string code = Totp.Render(entry, Totp.Now(), false);
            // Disable placeholder expansion and pass no entry or database to Copy.
            if (code.Length > 0 && ClipboardUtil.Copy(code, false, true, null, null, main.Handle))
                main.StartClipboardCountdown();
        }
    }
}
