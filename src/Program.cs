using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FolderPierceMerge
{
    internal static class Program
    {
        public static readonly string AppName = "文件夹穿透合并";
        public static readonly string ExePath = Application.ExecutablePath;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                if (args.Length > 0)
                {
                    var command = args[0].ToLowerInvariant();
                    if (command == "--merge-clipboard" && args.Length >= 2)
                    {
                        MergeFromClipboard(args[1]);
                        return;
                    }
                    if (command == "--silent-copy-contents" && args.Length >= 3)
                    {
                        MergeRunner.RunContentsSilent(args[1], args[2], MergeMode.Copy);
                        return;
                    }
                    if (command == "--silent-copy-contents-skip" && args.Length >= 3)
                    {
                        MergeRunner.RunContentsSilent(args[1], args[2], MergeMode.Copy, FileConflictPolicy.Skip);
                        return;
                    }
                    if (command == "--silent-copy-contents-replace" && args.Length >= 3)
                    {
                        MergeRunner.RunContentsSilent(args[1], args[2], MergeMode.Copy, FileConflictPolicy.Replace);
                        return;
                    }
                    if (command == "--silent-move-contents" && args.Length >= 3)
                    {
                        MergeRunner.RunContentsSilent(args[1], args[2], MergeMode.Move);
                        return;
                    }
                    if (command == "--silent-move-contents-skip" && args.Length >= 3)
                    {
                        MergeRunner.RunContentsSilent(args[1], args[2], MergeMode.Move, FileConflictPolicy.Skip);
                        return;
                    }
                    if (command == "--silent-move-contents-replace" && args.Length >= 3)
                    {
                        MergeRunner.RunContentsSilent(args[1], args[2], MergeMode.Move, FileConflictPolicy.Replace);
                        return;
                    }
                    if (command == "--pick-target" && args.Length >= 2)
                    {
                        PickTargetAndMerge(args[1]);
                        return;
                    }
                    if (command == "--install-startup")
                    {
                        StartupManager.SetEnabled(true);
                        MessageBox.Show("已设置开机自动后台启动。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    if (command == "--uninstall-startup")
                    {
                        StartupManager.SetEnabled(false);
                        MessageBox.Show("已关闭开机自动后台启动。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    if (command == "--install-context-menu")
                    {
                        ContextMenuInstaller.Install();
                        MessageBox.Show("已安装资源管理器右键入口。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    if (command == "--uninstall-context-menu")
                    {
                        ContextMenuInstaller.Uninstall();
                        MessageBox.Show("已移除资源管理器右键入口。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                }

                bool created;
                using (var mutex = new Mutex(true, "FolderPierceMerge.Tray.Singleton", out created))
                {
                    if (!created)
                    {
                        MainForm.ShowAlreadyRunningMessage();
                        return;
                    }

                    Application.Run(new MainForm());
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void PickTargetAndMerge(string source)
        {
            if (!Directory.Exists(source) && !File.Exists(source))
            {
                MessageBox.Show("来源不存在：" + source, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "请选择要合并进去的目标文件夹";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK) return;

                MergeRunner.RunWithPrompt(new[] { source }, dialog.SelectedPath, MergeMode.Copy);
            }
        }

        private static void MergeFromClipboard(string target)
        {
            if (!Directory.Exists(target))
            {
                MessageBox.Show("目标文件夹不存在：" + target, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var sources = ClipboardFileReader.GetPathsFromClipboard();
            if (sources.Count == 0)
            {
                MessageBox.Show("剪贴板里没有可合并的文件或文件夹。请先在资源管理器里复制文件/文件夹，再使用此右键入口。", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            MergeRunner.RunWithPrompt(sources.ToArray(), target, MergeMode.Copy);
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly NotifyIcon tray;
        private readonly TextBox sourceBox;
        private readonly TextBox targetBox;
        private readonly ComboBox modeBox;
        private readonly Button runButton;
        private readonly CheckBox startupBox;
        private readonly CheckBox contextMenuBox;
        private readonly TextBox logBox;

        public MainForm()
        {
            Text = Program.AppName;
            Font = new Font("Microsoft YaHei UI", 9F);
            Width = 720;
            Height = 520;
            MinimumSize = new Size(620, 420);
            StartPosition = FormStartPosition.CenterScreen;

            sourceBox = new TextBox { Left = 24, Top = 48, Width = 530, Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
            targetBox = new TextBox { Left = 24, Top = 118, Width = 530, Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
            modeBox = new ComboBox { Left = 24, Top = 188, Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
            modeBox.Items.AddRange(new object[] { "复制后合并", "移动后合并" });
            modeBox.SelectedIndex = 0;

            runButton = new Button { Text = "开始穿透合并", Left = 202, Top = 186, Width = 140, Height = 30 };
            runButton.Click += delegate { RunMergeFromForm(); };

            startupBox = new CheckBox { Text = "开机自动后台启动", Left = 24, Top = 236, Width = 200, Checked = StartupManager.IsEnabled() };
            startupBox.CheckedChanged += delegate { StartupManager.SetEnabled(startupBox.Checked); };

            contextMenuBox = new CheckBox { Text = "安装资源管理器右键入口", Left = 244, Top = 236, Width = 230, Checked = ContextMenuInstaller.IsInstalled() };
            contextMenuBox.CheckedChanged += delegate
            {
                if (contextMenuBox.Checked) ContextMenuInstaller.Install();
                else ContextMenuInstaller.Uninstall();
            };

            logBox = new TextBox
            {
                Left = 24,
                Top = 280,
                Width = 650,
                Height = 160,
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical
            };

            var sourceButton = new Button { Text = "选择来源", Left = 568, Top = 45, Width = 106, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            sourceButton.Click += delegate { PickFolder(sourceBox); };
            var targetButton = new Button { Text = "选择目标", Left = 568, Top = 115, Width = 106, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            targetButton.Click += delegate { PickFolder(targetBox); };

            Controls.Add(new Label { Text = "来源文件夹 A", Left = 24, Top = 24, Width = 200 });
            Controls.Add(sourceBox);
            Controls.Add(sourceButton);
            Controls.Add(new Label { Text = "目标文件夹 B", Left = 24, Top = 94, Width = 200 });
            Controls.Add(targetBox);
            Controls.Add(targetButton);
            Controls.Add(new Label { Text = "合并方式", Left = 24, Top = 164, Width = 200 });
            Controls.Add(modeBox);
            Controls.Add(runButton);
            Controls.Add(startupBox);
            Controls.Add(contextMenuBox);
            Controls.Add(new Label { Text = "运行记录", Left = 24, Top = 258, Width = 200 });
            Controls.Add(logBox);

            tray = new NotifyIcon();
            tray.Text = Program.AppName;
            tray.Icon = SystemIcons.Application;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowWindow(); };
            tray.ContextMenuStrip = BuildTrayMenu();

            Resize += delegate
            {
                if (WindowState == FormWindowState.Minimized) Hide();
            };
            FormClosing += OnFormClosing;
        }

        public static void ShowAlreadyRunningMessage()
        {
            MessageBox.Show("程序已经在后台运行。请查看任务栏托盘区域。", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            AppendLog("程序已启动。可直接选择 A/B 合并，也可以安装右键入口后在资源管理器使用。");
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开主窗口", null, delegate { ShowWindow(); });
            menu.Items.Add("从剪贴板合并到目标...", null, delegate
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "请选择目标文件夹";
                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        var sources = ClipboardFileReader.GetPathsFromClipboard();
                        if (sources.Count == 0)
                        {
                            MessageBox.Show("剪贴板里没有可合并的文件或文件夹。", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        MergeRunner.RunWithPrompt(sources.ToArray(), dialog.SelectedPath, MergeMode.Copy);
                    }
                }
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("安装/更新右键入口", null, delegate
            {
                ContextMenuInstaller.Install();
                contextMenuBox.Checked = true;
                AppendLog("已安装资源管理器右键入口。");
            });
            menu.Items.Add("开机自动启动", null, delegate
            {
                bool enabled = !StartupManager.IsEnabled();
                StartupManager.SetEnabled(enabled);
                startupBox.Checked = enabled;
                AppendLog(enabled ? "已设置开机自动后台启动。" : "已关闭开机自动后台启动。");
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate
            {
                tray.Visible = false;
                Application.Exit();
            });
            return menu;
        }

        private void ShowWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void PickFolder(TextBox box)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "请选择文件夹";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() == DialogResult.OK) box.Text = dialog.SelectedPath;
            }
        }

        private void RunMergeFromForm()
        {
            var source = sourceBox.Text.Trim();
            var target = targetBox.Text.Trim();
            if (!Directory.Exists(source))
            {
                MessageBox.Show("来源文件夹不存在。", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!Directory.Exists(target))
            {
                MessageBox.Show("目标文件夹不存在。", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var mode = modeBox.SelectedIndex == 1 ? MergeMode.Move : MergeMode.Copy;
            var result = MergeRunner.RunContentsWithPrompt(source, target, mode);
            AppendLog(result);
        }

        private void AppendLog(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine);
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                tray.ShowBalloonTip(1800, Program.AppName, "程序已转入后台运行。右键托盘图标可以退出。", ToolTipIcon.Info);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tray != null) tray.Dispose();
            base.Dispose(disposing);
        }
    }

    internal enum MergeMode
    {
        Copy,
        Move
    }

    internal enum FileConflictPolicy
    {
        Rename,
        Skip,
        Replace
    }

    internal sealed class MergeStats
    {
        public int DirectoriesCreated;
        public int DirectoriesMerged;
        public int FilesCopied;
        public int FilesMoved;
        public int FilesRenamed;
        public int FilesReplaced;
        public int FilesSkippedConflicting;
        public int FilesSkippedIdentical;
        public long BytesProcessed;

        public override string ToString()
        {
            return string.Format("完成：新建文件夹 {0} 个，穿透合并文件夹 {1} 个，复制文件 {2} 个，移动文件 {3} 个，冲突改名保留 {4} 个，冲突替换 {5} 个，冲突跳过 {6} 个，相同文件跳过 {7} 个。",
                DirectoriesCreated, DirectoriesMerged, FilesCopied, FilesMoved, FilesRenamed, FilesReplaced, FilesSkippedConflicting, FilesSkippedIdentical);
        }
    }

    internal sealed class ConflictChoiceForm : Form
    {
        private readonly RadioButton renameRadio;
        private readonly RadioButton skipRadio;
        private readonly RadioButton replaceRadio;

        public FileConflictPolicy SelectedFileConflictPolicy
        {
            get
            {
                if (skipRadio.Checked) return FileConflictPolicy.Skip;
                if (replaceRadio.Checked) return FileConflictPolicy.Replace;
                return FileConflictPolicy.Rename;
            }
        }

        public ConflictChoiceForm(MergePreview preview, int sourceCount, string targetRoot)
        {
            Text = Program.AppName;
            Width = 560;
            Height = 390;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);

            var icon = new PictureBox { Left = 22, Top = 26, Width = 36, Height = 36, Image = SystemIcons.Question.ToBitmap(), SizeMode = PictureBoxSizeMode.StretchImage };
            var title = new Label { Left = 70, Top = 22, Width = 450, Height = 28, Text = "将执行穿透合并", Font = new Font(Font, FontStyle.Bold) };
            var summary = new Label
            {
                Left = 70,
                Top = 52,
                Width = 450,
                Height = 92,
                Text = string.Format("来源数量：{0}\r\n目标：{1}\r\n同名文件夹：{2} 个，将继续向下合并。\r\n同名文件：{3} 个，请选择处理方式。",
                    sourceCount, targetRoot, preview.ExistingDirectories, preview.FileNameConflicts)
            };

            var folderLabel = new Label
            {
                Left = 28,
                Top = 156,
                Width = 492,
                Height = 34,
                Text = "同名文件夹处理：穿透合并里面的内容。"
            };

            var group = new GroupBox { Left = 28, Top = 196, Width = 492, Height = 104, Text = "同名文件处理" };
            renameRadio = new RadioButton { Left = 16, Top = 24, Width = 440, Height = 22, Text = "自动命名保存两份（推荐，不覆盖任何文件）", Checked = true };
            skipRadio = new RadioButton { Left = 16, Top = 50, Width = 440, Height = 22, Text = "跳过来源文件，保留目标文件" };
            replaceRadio = new RadioButton { Left = 16, Top = 76, Width = 440, Height = 22, Text = "替换目标文件（目标同名文件会被覆盖）" };
            group.Controls.Add(renameRadio);
            group.Controls.Add(skipRadio);
            group.Controls.Add(replaceRadio);

            var note = new Label
            {
                Left = 28,
                Top = 306,
                Width = 492,
                Height = 22,
                Text = "确认后，本次所有层级只提示一次。"
            };

            var okButton = new Button { Left = 316, Top = 330, Width = 90, Height = 30, Text = "确定", DialogResult = DialogResult.OK };
            var cancelButton = new Button { Left = 420, Top = 330, Width = 90, Height = 30, Text = "取消", DialogResult = DialogResult.Cancel };
            AcceptButton = okButton;
            CancelButton = cancelButton;

            Controls.Add(icon);
            Controls.Add(title);
            Controls.Add(summary);
            Controls.Add(folderLabel);
            Controls.Add(group);
            Controls.Add(note);
            Controls.Add(okButton);
            Controls.Add(cancelButton);
        }
    }

    internal static class MergeRunner
    {
        public static string RunContentsWithPrompt(string sourceRoot, string targetRoot, MergeMode mode)
        {
            return RunWithPrompt(GetChildItems(sourceRoot), targetRoot, mode);
        }

        public static MergeStats RunContentsSilent(string sourceRoot, string targetRoot, MergeMode mode)
        {
            return RunContentsSilent(sourceRoot, targetRoot, mode, FileConflictPolicy.Rename);
        }

        public static MergeStats RunContentsSilent(string sourceRoot, string targetRoot, MergeMode mode, FileConflictPolicy fileConflictPolicy)
        {
            var stats = new MergeStats();
            foreach (var source in GetChildItems(sourceRoot))
            {
                if (Directory.Exists(source))
                {
                    var dest = Path.Combine(targetRoot, Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
                    MergeDirectory(source, dest, mode, fileConflictPolicy, stats, null);
                }
                else if (File.Exists(source))
                {
                    MergeFile(source, Path.Combine(targetRoot, Path.GetFileName(source)), mode, fileConflictPolicy, stats, null);
                }
            }
            return stats;
        }

        public static string RunWithPrompt(string[] sources, string targetRoot, MergeMode mode)
        {
            try
            {
                var preview = MergePreview.Build(sources, targetRoot);
                var message = new StringBuilder();
                message.AppendLine("将执行穿透合并：");
                message.AppendLine("来源数量：" + sources.Length);
                message.AppendLine("目标：" + targetRoot);
                message.AppendLine("同名文件夹：" + preview.ExistingDirectories + " 个，将继续向下合并。");
                message.AppendLine("同名文件：" + preview.FileNameConflicts + " 个，请选择处理方式。");
                message.AppendLine();
                message.AppendLine("确认后，本次所有层级只提示一次。");

                FileConflictPolicy fileConflictPolicy;
                using (var conflictForm = new ConflictChoiceForm(preview, sources.Length, targetRoot))
                {
                    if (conflictForm.ShowDialog() != DialogResult.OK) return "用户取消合并。";
                    fileConflictPolicy = conflictForm.SelectedFileConflictPolicy;
                }

                using (var progress = new ProgressForm())
                {
                    progress.Show();
                    progress.Refresh();

                    var stats = new MergeStats();
                    foreach (var source in sources)
                    {
                        if (Directory.Exists(source))
                        {
                            var dest = Path.Combine(targetRoot, Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
                            MergeDirectory(source, dest, mode, fileConflictPolicy, stats, progress);
                        }
                        else if (File.Exists(source))
                        {
                            MergeFile(source, Path.Combine(targetRoot, Path.GetFileName(source)), mode, fileConflictPolicy, stats, progress);
                        }
                    }

                    progress.Close();
                    var result = stats.ToString();
                    MessageBox.Show(result, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return result;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("合并失败：" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return "合并失败：" + ex.Message;
            }
        }

        private static string[] GetChildItems(string sourceRoot)
        {
            var items = new List<string>();
            items.AddRange(Directory.GetDirectories(sourceRoot));
            items.AddRange(Directory.GetFiles(sourceRoot));
            return items.ToArray();
        }

        private static void MergeDirectory(string sourceDir, string destDir, MergeMode mode, FileConflictPolicy fileConflictPolicy, MergeStats stats, ProgressForm progress)
        {
            if (progress != null) progress.SetStatus(sourceDir);

            if (IsSameOrInside(sourceDir, destDir))
                throw new InvalidOperationException("目标文件夹不能位于来源文件夹内部，否则会造成循环复制。");

            if (!Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
                stats.DirectoriesCreated++;
            }
            else
            {
                stats.DirectoriesMerged++;
            }

            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                MergeDirectory(dir, Path.Combine(destDir, Path.GetFileName(dir)), mode, fileConflictPolicy, stats, progress);
            }

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                MergeFile(file, Path.Combine(destDir, Path.GetFileName(file)), mode, fileConflictPolicy, stats, progress);
            }

            if (mode == MergeMode.Move)
            {
                TryDeleteEmptyDirectory(sourceDir);
            }
        }

        private static void MergeFile(string sourceFile, string intendedDest, MergeMode mode, FileConflictPolicy fileConflictPolicy, MergeStats stats, ProgressForm progress)
        {
            if (progress != null) progress.SetStatus(sourceFile);
            var finalDest = intendedDest;

            if (File.Exists(finalDest))
            {
                if (FilesAreIdentical(sourceFile, finalDest))
                {
                    stats.FilesSkippedIdentical++;
                    if (mode == MergeMode.Move) TryDeleteFile(sourceFile);
                    return;
                }

                if (fileConflictPolicy == FileConflictPolicy.Skip)
                {
                    stats.FilesSkippedConflicting++;
                    return;
                }

                if (fileConflictPolicy == FileConflictPolicy.Replace)
                {
                    ReplaceFile(sourceFile, finalDest, mode, stats);
                    return;
                }

                finalDest = BuildNonConflictingPath(finalDest);
                stats.FilesRenamed++;
            }

            var parent = Path.GetDirectoryName(finalDest);
            if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);

            if (mode == MergeMode.Move)
            {
                File.Move(sourceFile, finalDest);
                stats.FilesMoved++;
            }
            else
            {
                File.Copy(sourceFile, finalDest, false);
                stats.FilesCopied++;
            }

            stats.BytesProcessed += new FileInfo(finalDest).Length;
        }

        private static void ReplaceFile(string sourceFile, string destFile, MergeMode mode, MergeStats stats)
        {
            if (mode == MergeMode.Move)
            {
                File.Delete(destFile);
                File.Move(sourceFile, destFile);
                stats.FilesMoved++;
            }
            else
            {
                File.Copy(sourceFile, destFile, true);
                stats.FilesCopied++;
            }

            stats.FilesReplaced++;
            stats.BytesProcessed += new FileInfo(destFile).Length;
        }

        private static string BuildNonConflictingPath(string path)
        {
            var dir = Path.GetDirectoryName(path);
            var name = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            for (int i = 1; i < 100000; i++)
            {
                var fileName = name + " - 合并副本" + (i == 1 ? "" : " " + i) + ext;
                var candidate = string.IsNullOrEmpty(dir) ? fileName : Path.Combine(dir, fileName);
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }
            throw new IOException("无法生成不冲突的文件名：" + path);
        }

        private static bool FilesAreIdentical(string a, string b)
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;

            using (var sha = SHA256.Create())
            using (var sa = File.OpenRead(a))
            using (var sb = File.OpenRead(b))
            {
                var ha = sha.ComputeHash(sa);
                var hb = sha.ComputeHash(sb);
                if (ha.Length != hb.Length) return false;
                for (int i = 0; i < ha.Length; i++)
                {
                    if (ha[i] != hb[i]) return false;
                }
                return true;
            }
        }

        private static bool IsSameOrInside(string sourceDir, string destDir)
        {
            var source = Path.GetFullPath(sourceDir).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
            var dest = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
            return source == dest || dest.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static void TryDeleteFile(string path)
        {
            try { File.Delete(path); } catch { }
        }

        private static void TryDeleteEmptyDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length == 0) Directory.Delete(path);
            }
            catch { }
        }
    }

    internal sealed class MergePreview
    {
        public int ExistingDirectories;
        public int FileNameConflicts;

        public static MergePreview Build(string[] sources, string targetRoot)
        {
            var preview = new MergePreview();
            foreach (var source in sources)
            {
                if (Directory.Exists(source))
                {
                    var dest = Path.Combine(targetRoot, Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
                    Walk(source, dest, preview);
                }
                else if (File.Exists(source))
                {
                    if (File.Exists(Path.Combine(targetRoot, Path.GetFileName(source)))) preview.FileNameConflicts++;
                }
            }
            return preview;
        }

        private static void Walk(string sourceDir, string destDir, MergePreview preview)
        {
            if (Directory.Exists(destDir)) preview.ExistingDirectories++;
            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                Walk(dir, Path.Combine(destDir, Path.GetFileName(dir)), preview);
            }
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                if (File.Exists(Path.Combine(destDir, Path.GetFileName(file)))) preview.FileNameConflicts++;
            }
        }
    }

    internal sealed class ProgressForm : Form
    {
        private readonly Label label;

        public ProgressForm()
        {
            Text = "正在穿透合并";
            Width = 520;
            Height = 130;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            label = new Label { Left = 18, Top = 24, Width = 470, Height = 50, AutoEllipsis = true };
            Controls.Add(label);
        }

        public void SetStatus(string path)
        {
            label.Text = "处理中：" + path;
            Application.DoEvents();
        }
    }

    internal static class ClipboardFileReader
    {
        public static List<string> GetPathsFromClipboard()
        {
            var paths = new List<string>();
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var list = Clipboard.GetFileDropList();
                    foreach (string path in list)
                    {
                        if (Directory.Exists(path) || File.Exists(path)) paths.Add(path);
                    }
                }
            }
            catch { }
            return paths;
        }
    }

    internal static class StartupManager
    {
        private const string ValueName = "FolderPierceMerge";

        public static bool IsEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
            {
                var value = key == null ? null : key.GetValue(ValueName) as string;
                return !string.IsNullOrEmpty(value) && value.IndexOf(Program.ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (key == null) return;
                if (enabled) key.SetValue(ValueName, "\"" + Program.ExePath + "\" --tray");
                else key.DeleteValue(ValueName, false);
            }
        }
    }

    internal static class ContextMenuInstaller
    {
        private const string SourceKey = @"Software\Classes\Directory\shell\FolderPierceMerge.Source";
        private const string BackgroundKey = @"Software\Classes\Directory\Background\shell\FolderPierceMerge.ClipboardToHere";
        private const string FolderKey = @"Software\Classes\Directory\shell\FolderPierceMerge.ClipboardToFolder";

        public static bool IsInstalled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(SourceKey, false))
            {
                return key != null;
            }
        }

        public static void Install()
        {
            WriteCommand(SourceKey, "穿透合并此文件夹到...", "\"" + Program.ExePath + "\" --pick-target \"%1\"");
            WriteCommand(BackgroundKey, "将剪贴板内容穿透合并到这里", "\"" + Program.ExePath + "\" --merge-clipboard \"%V\"");
            WriteCommand(FolderKey, "将剪贴板内容穿透合并到此文件夹", "\"" + Program.ExePath + "\" --merge-clipboard \"%1\"");
        }

        public static void Uninstall()
        {
            Registry.CurrentUser.DeleteSubKeyTree(SourceKey, false);
            Registry.CurrentUser.DeleteSubKeyTree(BackgroundKey, false);
            Registry.CurrentUser.DeleteSubKeyTree(FolderKey, false);
        }

        private static void WriteCommand(string keyPath, string title, string command)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                key.SetValue("", title);
                key.SetValue("Icon", Program.ExePath);
                using (var cmd = key.CreateSubKey("command"))
                {
                    cmd.SetValue("", command);
                }
            }
        }
    }
}
