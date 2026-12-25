// SPDX-License-Identifier: MIT
using System;
using System.Drawing;
using System.Windows.Forms;
using KeePass.App;
using KeePass.Forms;
using KeePass.UI;
using KeePassLib;

namespace NativeTotp
{
    internal sealed class TransferWindow : Form, IGwmWindow
    {
        private readonly Timer timer = new Timer();
        private readonly Label remaining = new Label();
        private readonly Panel canvas = new Panel();
        private readonly bool[,] symbol;
        private readonly MainForm main;
        private readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        private bool showing;

        public bool CanCloseWithoutDataLoss { get { return true; } }

        private static bool Open(MainForm form)
        {
            return form != null && !form.IsDisposed && !form.IsFileLocked(null) &&
                form.DocumentManager.ActiveDatabase.IsOpen && AppPolicy.Current.UnhidePasswords &&
                AppPolicy.Current.Export;
        }

        private static PwEntry Selected()
        {
            MainForm form = KeePass.Program.MainForm;
            if (!Open(form) || form.GetSelectedEntriesCount() != 1) return null;
            return form.GetSelectedEntry(true);
        }

        internal static bool CanShow() { return Totp.HasSecret(Selected()); }

        internal static void ShowSelected()
        {
            PwEntry entry = Selected();
            if (entry == null) return;
            MainForm form = KeePass.Program.MainForm;
            bool[,] matrix = Totp.Transfer(entry);
            if (matrix == null)
            {
                MessageBox.Show(form, "The TOTP settings are incomplete, invalid, or too large for a QR code.",
                    "NativeTotp", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                using (TransferWindow window = new TransferWindow(form,matrix))
                {
                    if (!Open(form)) return;
                    GlobalWindowManager.AddWindow(window,window);
                    try { window.ShowDialog(form); }
                    finally { GlobalWindowManager.RemoveWindow(window); }
                }
            }
            finally { Array.Clear(matrix,0,matrix.Length); }
        }

        private TransferWindow(MainForm owner, bool[,] matrix)
        {
            main = owner;
            symbol = matrix;
            Text = "TOTP \u2013 QR Code";
            ShowInTaskbar = false;
            ShowIcon = false;
            MinimizeBox = false;
            MaximizeBox = true;
            StartPosition = FormStartPosition.CenterParent;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            int unit = Math.Max(16,Font.Height);
            Rectangle screen = Screen.FromControl(owner).WorkingArea;
            int w = Math.Min(30*unit,screen.Width-48);
            int h = Math.Min(w+9*unit,screen.Height-80);
            ClientSize = new Size(w,h);
            MinimumSize = new Size(Math.Min(350,w),Math.Min(420,h));

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(unit);
            layout.ColumnCount = 1;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label note = new Label();
            note.Text = "Scan with your authenticator app.\r\n" +
                "This QR code contains your TOTP secret. Keep it private.";
            note.AutoSize = true;
            note.Dock = DockStyle.Fill;
            note.Margin = new Padding(0,0,0,unit);
            layout.Controls.Add(note,0,0);

            canvas.Dock = DockStyle.Fill;
            canvas.Margin = Padding.Empty;
            canvas.BackColor = Color.White;
            canvas.Paint += delegate(object sender, PaintEventArgs e) {
                if (showing) QrSymbol.Paint(e.Graphics,canvas.ClientRectangle,symbol);
            };
            canvas.Resize += delegate { canvas.Invalidate(); };
            layout.Controls.Add(canvas,0,1);

            TableLayoutPanel footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.AutoSize = true;
            footer.Margin = new Padding(0,unit,0,0);
            footer.ColumnCount = 2;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            remaining.Anchor = AnchorStyles.Left;
            remaining.AutoSize = true;
            remaining.Text = "Closes in 60 s";
            footer.Controls.Add(remaining,0,0);
            Button done = new Button();
            done.Text = "Close";
            done.AutoSize = true;
            done.Padding = new Padding(unit/2,2,unit/2,2);
            done.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(done,1,0);
            CancelButton = done;
            layout.Controls.Add(footer,0,2);
            Controls.Add(layout);

            timer.Interval = 250;
            timer.Tick += delegate {
                int left = 60-(int)clock.Elapsed.TotalSeconds;
                if (left <= 0 || !Open(main)) Dismiss();
                else remaining.Text = "Closes in " + left.ToString() + " s";
            };
            Shown += delegate {
                if (!Open(main)) { Dismiss(); return; }
                showing = true;
                clock.Start();
                canvas.Invalidate();
                timer.Start();
            };
            Deactivate += delegate { if (showing) Dismiss(); };
        }

        private void Dismiss()
        {
            showing = false;
            timer.Stop();
            canvas.Refresh();
            DialogResult = DialogResult.Cancel;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { showing = false; timer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
