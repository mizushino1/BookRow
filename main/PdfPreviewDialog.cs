using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace main
{
    // Modal preview of a generated PDF. Nothing is saved until the user clicks "Save PDF".
    public class PdfPreviewDialog : Form
    {
        private readonly string tempPath;
        private readonly string suggestedName;
        private readonly WebView2 web;

        public PdfPreviewDialog(string tempPdfPath, string suggestedFileName)
        {
            tempPath = tempPdfPath;
            suggestedName = suggestedFileName;

            Text = "Report preview";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(900, 760);
            MinimumSize = new Size(600, 500);
            BackColor = Theme.Bg;
            ShowInTaskbar = false;

            web = new WebView2 { Dock = DockStyle.Fill };

            var btnSave = new RButton("Save PDF", BtnKind.Primary) { MinimumSize = new Size(120, 36), Margin = new Padding(10, 0, 0, 0) };
            var btnClose = new RButton("Close", BtnKind.Secondary) { MinimumSize = new Size(100, 36), Margin = new Padding(0) };
            btnSave.Click += delegate { Save(); };
            btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 56,
                Padding = new Padding(12, 10, 12, 10),
                BackColor = Theme.Bg
            };
            bar.Controls.Add(btnClose);   // RightToLeft: first added sits at the far right
            bar.Controls.Add(btnSave);

            Controls.Add(web);
            Controls.Add(bar);

            Load += async delegate { await InitPreview(); };
        }

        private async System.Threading.Tasks.Task InitPreview()
        {
            try
            {
                // Keep WebView2's cache out of the install folder (may be read-only).
                string data = Path.Combine(Path.GetTempPath(), "BookRowWebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, data);
                await web.EnsureCoreWebView2Async(env);
                web.CoreWebView2.Navigate(new Uri(tempPath).AbsoluteUri);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not show the preview. Make sure the Microsoft Edge WebView2 Runtime is installed.\n\n" + ex.Message, "BookRow");
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        private void Save()
        {
            try
            {
                using (var dlg = new SaveFileDialog { Filter = "PDF file (*.pdf)|*.pdf", FileName = suggestedName })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    File.Copy(tempPath, dlg.FileName, true);
                    Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "BookRow"); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && web != null) web.Dispose();   // release the file lock before the caller deletes it
            base.Dispose(disposing);
        }
    }
}