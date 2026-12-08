// Monster Fusion single-file launcher (C# 5, built with the .NET Framework csc.exe that ships with Windows).
// The game zip is appended to the end of this exe:  [stub exe][zip][8-byte zip offset][8-byte magic "MFPAYLD1"].
// First run: extract to %LOCALAPPDATA%\MonsterFusion\<build id>\ with a progress window, then start the game.
// Later runs: start the game directly. Old build folders are removed after a new one is extracted.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Monster Fusion")]
[assembly: System.Reflection.AssemblyProduct("Monster Fusion")]

namespace MonsterFusionLauncher
{
    static class Program
    {
        const string Magic = "MFPAYLD1";
        const string GameExe = "MonsterFusion.exe";

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                string self = Process.GetCurrentProcess().MainModule.FileName;
                long zipOffset, zipLength;
                if (!FindPayload(self, out zipOffset, out zipLength))
                {
                    Fail("게임 데이터를 찾을 수 없어요. 파일이 손상되었을 수 있어요 — 다시 받아 주세요.");
                    return 1;
                }
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonsterFusion");
                string buildId = "b" + zipLength.ToString("x");
                string dir = Path.Combine(root, buildId);
                string done = Path.Combine(dir, ".installed");

                if (!File.Exists(done))
                {
                    if (!Extract(self, zipOffset, zipLength, dir, done)) return 1;
                    CleanupOld(root, buildId);
                }
                if (args.Length > 0 && args[0] == "--extract-only") return File.Exists(Path.Combine(dir, GameExe)) ? 0 : 2;
                var psi = new ProcessStartInfo(Path.Combine(dir, GameExe));
                psi.WorkingDirectory = dir;
                psi.UseShellExecute = false;
                Process.Start(psi);
                return 0;
            }
            catch (Exception e)
            {
                Fail("실행하지 못했어요:\n" + e.Message);
                return 1;
            }
        }

        static bool FindPayload(string path, out long offset, out long length)
        {
            offset = length = 0;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length < 16) return false;
                fs.Seek(-16, SeekOrigin.End);
                var buf = new byte[16];
                fs.Read(buf, 0, 16);
                if (Encoding.ASCII.GetString(buf, 8, 8) != Magic) return false;
                offset = BitConverter.ToInt64(buf, 0);
                length = fs.Length - 16 - offset;
                return offset > 0 && length > 0;
            }
        }

        static bool Extract(string self, long offset, long length, string dir, string done)
        {
            var form = new Form();
            form.Text = "Monster Fusion";
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = form.MinimizeBox = false;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.ClientSize = new Size(420, 110);
            form.BackColor = Color.FromArgb(18, 26, 21);
            try { form.Icon = Icon.ExtractAssociatedIcon(self); } catch { }
            var label = new Label();
            label.Text = "처음 실행 준비 중이에요… (한 번만 해요)";
            label.ForeColor = Color.FromArgb(232, 239, 233);
            label.Font = new Font("Malgun Gothic", 10f);
            label.SetBounds(20, 18, 380, 24);
            var bar = new ProgressBar();
            bar.SetBounds(20, 52, 380, 22);
            bar.Maximum = 1000;
            var pct = new Label();
            pct.ForeColor = Color.FromArgb(143, 163, 149);
            pct.SetBounds(20, 80, 380, 20);
            form.Controls.Add(label); form.Controls.Add(bar); form.Controls.Add(pct);

            Exception error = null;
            bool ok = false;
            var worker = new Thread(delegate ()
            {
                try
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    Directory.CreateDirectory(dir);
                    using (var fs = new FileStream(self, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var sub = new SubStream(fs, offset, length))
                    using (var zip = new ZipArchive(sub, ZipArchiveMode.Read))
                    {
                        long total = 0, doneBytes = 0;
                        foreach (var en in zip.Entries) total += en.Length;
                        var copyBuf = new byte[1 << 20];
                        string full = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
                        foreach (var en in zip.Entries)
                        {
                            string target = Path.GetFullPath(Path.Combine(dir, en.FullName));
                            if (!target.StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue;
                            if (en.FullName.EndsWith("/") || en.FullName.EndsWith("\\")) { Directory.CreateDirectory(target); continue; }
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            using (var src = en.Open())
                            using (var dst = new FileStream(target, FileMode.Create, FileAccess.Write))
                            {
                                int n;
                                while ((n = src.Read(copyBuf, 0, copyBuf.Length)) > 0)
                                {
                                    dst.Write(copyBuf, 0, n);
                                    doneBytes += n;
                                    int p = total > 0 ? (int)(doneBytes * 1000 / total) : 0;
                                    form.BeginInvoke((MethodInvoker)delegate { bar.Value = Math.Min(1000, p); pct.Text = (p / 10) + "%"; });
                                }
                            }
                        }
                    }
                    File.WriteAllText(done, DateTime.Now.ToString("o"));
                    ok = true;
                }
                catch (Exception e) { error = e; }
                form.BeginInvoke((MethodInvoker)delegate { form.Close(); });
            });
            worker.IsBackground = true;
            form.Shown += delegate { worker.Start(); };
            Application.EnableVisualStyles();
            Application.Run(form);
            worker.Join();
            if (!ok)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                if (error != null) Fail("게임 파일을 풀지 못했어요 (디스크 공간이 1.3GB 이상 필요해요):\n" + error.Message);
                return false;
            }
            return true;
        }

        static void CleanupOld(string root, string keep)
        {
            try
            {
                foreach (var d in Directory.GetDirectories(root))
                    if (!string.Equals(Path.GetFileName(d), keep, StringComparison.OrdinalIgnoreCase))
                        try { Directory.Delete(d, true); } catch { }
            }
            catch { }
        }

        static void Fail(string msg)
        {
            MessageBox.Show(msg, "Monster Fusion", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>Read-only seekable window [offset, offset+length) of another stream.</summary>
    class SubStream : Stream
    {
        readonly Stream s; readonly long start, len; long pos;
        public SubStream(Stream s, long start, long len) { this.s = s; this.start = start; this.len = len; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return len; } }
        public override long Position { get { return pos; } set { pos = value; } }
        public override int Read(byte[] buffer, int offset, int count)
        {
            long left = len - pos;
            if (left <= 0) return 0;
            if (count > left) count = (int)left;
            s.Position = start + pos;
            int n = s.Read(buffer, offset, count);
            pos += n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            if (origin == SeekOrigin.Begin) pos = offset;
            else if (origin == SeekOrigin.Current) pos += offset;
            else pos = len + offset;
            return pos;
        }
        public override void Flush() { }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }
}
