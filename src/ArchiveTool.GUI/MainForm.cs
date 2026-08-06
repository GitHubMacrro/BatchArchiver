using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ArchiveTool.Core;

namespace ArchiveTool.GUI
{
    public partial class MainForm : Form
    {
        private readonly BatchProcessor _processor;
        private CancellationTokenSource _cts;
        private bool _isRunning;

        public MainForm()
        {
            InitializeComponent();

            LoadSavedSettings();
            cmbFormat.SelectedIndex = 0;
            cmbOverwrite.SelectedIndex = 0;
            cmbParallel.SelectedIndex = 0;
            ApplyLoadedSettings();
            this.SizeChanged += (_, e) =>
            {
                btnBrowseOutput.Left = grpOptions.Width - btnBrowseOutput.Width - 5;
            };

            string sevenZip = null;
            try
            {
                sevenZip = SevenZipLocator.FindExecutable(null);
            }
            catch (FileNotFoundException ex)
            {
                Log(ex.Message);
            }
            _processor = new BatchProcessor(sevenZip ?? "7z.exe");
            WireEvents();
            LoadSavedTasks();
        }

        private GuiSettings _savedSettings;

        private void LoadSavedSettings()
        {
            _savedSettings = SettingsStore.LoadSettings();
        }

        private void ApplyLoadedSettings()
        {
            if (_savedSettings == null) return;
            if (_savedSettings.FormatIndex >= 0 && _savedSettings.FormatIndex < cmbFormat.Items.Count)
                cmbFormat.SelectedIndex = _savedSettings.FormatIndex;
            if (_savedSettings.OverwriteIndex >= 0 && _savedSettings.OverwriteIndex < cmbOverwrite.Items.Count)
                cmbOverwrite.SelectedIndex = _savedSettings.OverwriteIndex;
            if (_savedSettings.ParallelIndex >= 0 && _savedSettings.ParallelIndex < cmbParallel.Items.Count)
                cmbParallel.SelectedIndex = _savedSettings.ParallelIndex;
            chkRecursive.Checked = _savedSettings.Recursive;
            txtFilter.Text = _savedSettings.Filter ?? "";
            txtOutputDir.Text = _savedSettings.OutputDir ?? "";
            txtPassword.Text = _savedSettings.Password ?? "";
        }

        private void LoadSavedTasks()
        {
            var tasks = SettingsStore.LoadTasks();
            if (tasks.Count == 0) return;

            foreach (var t in tasks)
            {
                _processor.AddTask(t);
                AddListViewItem(t, t.Source, t.Operation, t.Format);
            }
            RefreshTaskRows();
            Log("已从上次会话恢复 " + tasks.Count + " 个任务。");
        }

        private void SaveNow()
        {
            try
            {
                var settings = new GuiSettings
                {
                    FormatIndex = cmbFormat.SelectedIndex,
                    Password = txtPassword.Text,
                    OverwriteIndex = cmbOverwrite.SelectedIndex,
                    ParallelIndex = cmbParallel.SelectedIndex,
                    Recursive = chkRecursive.Checked,
                    Filter = txtFilter.Text,
                    OutputDir = txtOutputDir.Text
                };
                SettingsStore.SaveSettings(settings);
                SettingsStore.SaveTasks(new List<ArchiveTool.Core.ArchiveTask>(_processor.Tasks));
            }
            catch { }
        }

        private void WireEvents()
        {
            _processor.TaskStarted += (s, e) => InvokeIfNeeded(() =>
            {
                Log("开始: " + e.Task.Source);
                var item = FindItem(e.Task.Id);
                if (item != null) item.SubItems[5].Text = "处理中...";
            });
            _processor.TaskFinished += (s, e) => InvokeIfNeeded(() =>
            {
                UpdateTaskRow(e.Task);
                var item = FindItem(e.Task.Id);
                if (item == null) return;
                switch (e.Task.State)
                {
                    case TaskState.Success: item.SubItems[5].Text = FormatResultText(e.Task); break;
                    case TaskState.Failed: item.SubItems[5].Text = "失败"; break;
                    case TaskState.Skipped: item.SubItems[5].Text = "跳过"; break;
                    case TaskState.Canceled: item.SubItems[5].Text = "已取消"; break;
                    default: item.SubItems[5].Text = ""; break;
                }
                UpdateOverallProgress();
            });
            _processor.TaskProgress += (s, e) => InvokeIfNeeded(() => UpdateProgress(e.Task, e.Percent));
            _processor.TaskFailed += (s, e) => InvokeIfNeeded(() => Log("[失败] " + e.Task.Source + " -> " + e.Task.Message));
            _processor.BatchCompleted += (s, summary) => InvokeIfNeeded(() =>
            {
                Log(string.Format("完成: 成功 {0} / 失败 {1} / 跳过 {2} / 取消 {3}，耗时 {4:hh\\:mm\\:ss}",
                    summary.Succeeded, summary.Failed, summary.Skipped, summary.Canceled, summary.Elapsed));
                progressBar.Value = 0;
                SetRunning(false);

                // 跑完提醒：响铃 + 有失败时弹窗
                System.Media.SystemSounds.Exclamation.Play();
                if (summary.Failed > 0)
                {
                    MessageBox.Show(this,
                        string.Format("处理完成：成功 {0} 个，失败 {1} 个。\n可在日志或重试失败项中查看详情。",
                            summary.Succeeded, summary.Failed),
                        "处理完成", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            });
        }

        private void InvokeIfNeeded(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            Log(@"就绪。可拖入文件/文件夹，或点击""添加压缩包""/""添加文件夹""。");
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isRunning)
            {
                var r = MessageBox.Show(this, "任务还在处理中，关闭将取消并保存当前进度。确定关闭吗？",
                    "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _cts?.Cancel();
            }
            SaveNow();
        }

        private void btnAddArchive_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Multiselect = true, Filter = "压缩包|*.7z;*.zip;*.rar;*.tar;*.gz;*.bz2;*.xz|所有文件|*.*" })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (var f in dlg.FileNames) AddArchive(f);
                }
                SaveNow();
            }
        }

        private void btnAddFolder_Click(object sender, EventArgs e)
        {
            var picker = new FolderPicker
            {
                Title = "选择要压缩的文件夹（可多选）",
                Multiselect = true
            };
            if (picker.ShowDialog(this))
            {
                foreach (var path in picker.SelectedPaths)
                {
                    AddFolder(path);
                }
                Log("已添加 " + picker.SelectedPaths.Length + " 个文件夹");
                SaveNow();
            }
        }

        private void btnRemove_Click(object sender, EventArgs e)
        {
            if (lstTasks.SelectedItems.Count == 0) return;
            foreach (ListViewItem item in lstTasks.SelectedItems.Cast<ListViewItem>().ToList())
            {
                var task = _processor.Tasks.FirstOrDefault(t => t.Id == (item.Tag as string));
                if (task != null) _processor.RemoveTask(task);
                lstTasks.Items.Remove(item);
            }
            SaveNow();
        }

        private void btnClear_Click(object sender, EventArgs e)
        {
            lstTasks.Items.Clear();
            _processor.Clear();
            SaveNow();
        }

        private async void btnStart_Click(object sender, EventArgs e)
        {
            if (lstTasks.Items.Count == 0)
            {
                MessageBox.Show(this, "列表为空，请先添加任务。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _cts = new CancellationTokenSource();
            _processor.ResetAllToPending();
            SyncTaskOptions();
            RefreshTaskRows();
            progressBar.Value = 0;
            SetRunning(true);

            try
            {
                await _processor.RunAsync(_cts.Token);
            }
            catch (Exception ex)
            {
                Log("[异常] " + ex.Message);
                SetRunning(false);
            }
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            _cts?.Cancel();
            Log("正在取消...");
        }

        private void btnRetryFailed_Click(object sender, EventArgs e)
        {
            var failed = _processor.GetFailedTasks();
            if (failed.Count == 0)
            {
                MessageBox.Show(this, "没有失败项。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _processor.ResetFailedTasks();
            Log("已将 " + failed.Count + " 个失败项重置为待处理。");
            RefreshTaskRows();
        }

        private void btnAbout_Click(object sender, EventArgs e)
        {
            using (var about = new AboutForm())
            {
                about.ShowDialog(this);
            }
        }

        private void btnOpenOutput_Click(object sender, EventArgs e)
        {
            string dir = null;

            if (lstTasks.SelectedItems.Count > 0)
            {
                var item = lstTasks.SelectedItems[0];
                var task = _processor.Tasks.FirstOrDefault(t => t.Id == (item.Tag as string));
                if (task != null && !string.IsNullOrEmpty(task.Target))
                {
                    dir = task.Target;
                }
            }

            if (string.IsNullOrEmpty(dir))
            {
                dir = _processor.DefaultOutputDir;
            }

            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                MessageBox.Show(this, "输出目录不存在或为空，请先处理任务或设置输出目录。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                Log("打开输出目录失败: " + ex.Message);
            }
        }

        private void btnBrowseOutput_Click(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog { Description = "选择输出目录（留空则自动）" })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    txtOutputDir.Text = dlg.SelectedPath;
                }
            }
        }

        private void lstTasks_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void lstTasks_DragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            foreach (var path in files)
            {
                if (Directory.Exists(path)) AddFolder(path);
                else AddArchive(path);
            }
        }

        private void AddArchive(string archivePath)
        {
            var task = new ArchiveTask
            {
                Operation = ArchiveOperation.Extract,
                Source = archivePath
            };
            _processor.AddTask(task);
            AddListViewItem(task, archivePath, ArchiveOperation.Extract, ArchiveFormat.SevenZip);
        }

        private void AddFolder(string folderPath)
        {
            var task = new ArchiveTask
            {
                Operation = ArchiveOperation.Compress,
                Source = folderPath
            };
            _processor.AddTask(task);
            AddListViewItem(task, folderPath, ArchiveOperation.Compress, ArchiveFormat.SevenZip);
        }

        private void AddListViewItem(ArchiveTask task, string source, ArchiveOperation op, ArchiveFormat format)
        {
            var item = new ListViewItem("待处理");
            item.SubItems.Add(OperationName(op));
            item.SubItems.Add(source);
            item.SubItems.Add("");
            item.SubItems.Add(format == ArchiveFormat.Zip ? "zip" : "7z");
            item.SubItems.Add("");
            item.Tag = task.Id;
            lstTasks.Items.Add(item);
        }

        private void SyncTaskOptions()
        {
            ArchiveFormat format = cmbFormat.SelectedIndex == 1 ? ArchiveFormat.Zip : ArchiveFormat.SevenZip;
            string password = txtPassword.Text;
            OverwriteMode overwrite;
            switch (cmbOverwrite.SelectedIndex)
            {
                case 1: overwrite = OverwriteMode.Skip; break;
                case 2: overwrite = OverwriteMode.Rename; break;
                default: overwrite = OverwriteMode.Overwrite; break;
            }

            _processor.DefaultOutputDir = txtOutputDir.Text.Trim();
            ApplyParallelSetting();

            foreach (var task in _processor.Tasks)
            {
                if (task.Operation == ArchiveOperation.Compress)
                {
                    task.Format = format;
                }
                if (string.IsNullOrEmpty(task.Target))
                {
                    task.Target = null;
                }
                task.Password = password;
                task.OverwriteMode = overwrite;
                task.Recursive = chkRecursive.Checked;
                task.FileFilter = txtFilter.Text.Trim();
            }
        }

        private void ApplyParallelSetting()
        {
            int idx = cmbParallel.SelectedIndex;
            switch (idx)
            {
                case 1: _processor.MaxDegreeOfParallelism = 1; break;
                case 2: _processor.MaxDegreeOfParallelism = 2; break;
                case 3: _processor.MaxDegreeOfParallelism = 3; break;
                case 4: _processor.MaxDegreeOfParallelism = 4; break;
                case 5: _processor.MaxDegreeOfParallelism = 6; break;
                case 6: _processor.MaxDegreeOfParallelism = 8; break;
                default: _processor.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2); break;
            }
        }

        private void UpdateTaskRow(ArchiveTask task)
        {
            var item = FindItem(task.Id);
            if (item == null) return;
            string state;
            System.Drawing.Color color = System.Drawing.SystemColors.WindowText;
            switch (task.State)
            {
                case TaskState.Running: state = "处理中"; color = System.Drawing.Color.DarkOrange; break;
                case TaskState.Success: state = "成功"; color = System.Drawing.Color.Green; break;
                case TaskState.Failed: state = "失败"; color = System.Drawing.Color.Red; break;
                case TaskState.Skipped: state = "跳过"; color = System.Drawing.Color.Gray; break;
                case TaskState.Canceled: state = "已取消"; color = System.Drawing.Color.Gray; break;
                default: state = "待处理"; break;
            }
            item.SubItems[0].Text = state;
            foreach (System.Windows.Forms.ListViewItem.ListViewSubItem sub in item.SubItems)
            {
                sub.ForeColor = color;
            }
            item.SubItems[3].Text = task.Target ?? "";
            item.SubItems[1].Text = OperationName(task.Operation);
            item.SubItems[4].Text = task.Format == ArchiveFormat.Zip ? "zip" : "7z";
        }

        private static string OperationName(ArchiveOperation op)
        {
            switch (op)
            {
                case ArchiveOperation.Extract: return "解压";
                case ArchiveOperation.Convert: return "转换";
                default: return "压缩";
            }
        }

        private void UpdateProgress(ArchiveTask task, int percent)
        {
            var item = FindItem(task.Id);
            if (item == null) return;
            item.SubItems[5].Text = percent >= 0 ? percent + "%" : "处理中...";
        }

        private static string FormatResultText(ArchiveTask task)
        {
            var r = task.Result;
            if (r == null || !r.HasSummary) return "完成";

            if (task.Operation == ArchiveOperation.Extract)
            {
                return r.Files > 0 ? "解出 " + r.Files + " 文件" : "完成";
            }

            if (r.Compressed > 0 && r.Size > 0)
            {
                if (r.Compressed >= r.Size)
                {
                    return "完成 (" + FormatBytes(r.Size) + ")";
                }
                int ratio = (int)Math.Round(r.CompressionRatio);
                return string.Format("压缩 {0}% ({1}→{2})", ratio,
                    FormatBytes(r.Size), FormatBytes(r.Compressed));
            }

            if (r.Files > 0) return "打包 " + r.Files + " 文件";
            return "完成";
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1024 * 1024) return (bytes / 1024.0 / 1024.0).ToString("0.0") + "M";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("0") + "K";
            return bytes + "B";
        }

        private void UpdateOverallProgress()
        {
            int total = _processor.Tasks.Count;
            if (total == 0)
            {
                progressBar.Value = 0;
                lblOverall.Text = "0/0";
                return;
            }
            int done = _processor.Tasks.Count(t =>
                t.State == TaskState.Success || t.State == TaskState.Failed ||
                t.State == TaskState.Skipped || t.State == TaskState.Canceled);
            int pct = (int)Math.Round(done * 100.0 / total);
            progressBar.Maximum = 100;
            progressBar.Value = pct;
            lblOverall.Text = string.Format("{0}/{1}", done, total);
        }

        private void RefreshTaskRows()
        {
            foreach (var task in _processor.Tasks)
            {
                UpdateTaskRow(task);
            }
        }

        private ListViewItem FindItem(string id)
        {
            foreach (ListViewItem item in lstTasks.Items)
            {
                if (string.Equals(item.Tag as string, id, StringComparison.Ordinal))
                    return item;
            }
            return null;
        }

        private void Log(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine;
            txtLog.AppendText(line);
        }

        private void SetRunning(bool running)
        {
            _isRunning = running;
            btnStart.Enabled = !running;
            btnCancel.Enabled = running;
            btnRetryFailed.Enabled = !running;
            btnAddArchive.Enabled = !running;
            btnAddFolder.Enabled = !running;
            btnClear.Enabled = !running;
            btnRemove.Enabled = !running;
            grpOptions.Enabled = !running;
        }

        private void lstTasks_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (_isRunning) return;
            if (lstTasks.SelectedItems.Count == 0) return;
            var item = lstTasks.SelectedItems[0];
            var task = _processor.Tasks.FirstOrDefault(t => t.Id == (item.Tag as string));
            if (task == null) return;

            using (var dlg = new EditTaskForm(task, _isRunning))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    UpdateTaskRow(task);
                    Log("已编辑任务: " + task.Source);
                }
            }
        }
    }
}
