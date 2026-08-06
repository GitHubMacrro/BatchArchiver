using System;
using System.IO;
using System.Windows.Forms;
using ArchiveTool.Core;

namespace ArchiveTool.GUI
{
    public partial class EditTaskForm : Form
    {
        private readonly ArchiveTask _task;
        private readonly bool _running;

        public EditTaskForm(ArchiveTask task, bool running)
        {
            _task = task;
            _running = running;
            InitializeComponent();
            LoadTask();
        }

        private void LoadTask()
        {
            cmbOperation.Items.AddRange(new object[] { "解压", "压缩", "转换格式" });
            cmbOperation.SelectedIndex = (int)_task.Operation;
            txtSource.Text = _task.Source;
            txtTarget.Text = _task.Target ?? "";
            AutoDetectOperation();
            if (_running)
            {
                cmbOperation.Enabled = false;
                txtSource.Enabled = false;
                btnBrowseSource.Enabled = false;
            }
        }

        private void AutoDetectOperation()
        {
            if (cmbOperation.Items.Count == 0) return;
            if (cmbOperation.SelectedIndex == 2) return; // 转换格式，保持用户选择
            string src = txtSource.Text.Trim();
            if (Directory.Exists(src))
            {
                cmbOperation.SelectedIndex = 1;
            }
            else if (File.Exists(src))
            {
                string ext = Path.GetExtension(src).ToLowerInvariant();
                if (ext == ".7z" || ext == ".zip" || ext == ".rar" || ext == ".tar" ||
                    ext == ".gz" || ext == ".bz2" || ext == ".xz")
                {
                    cmbOperation.SelectedIndex = 0;
                }
            }
        }

        private void txtSource_TextChanged(object sender, EventArgs e)
        {
            AutoDetectOperation();
        }

        private void btnBrowseSource_Click(object sender, EventArgs e)
        {
            if (Directory.Exists(txtSource.Text.Trim()))
            {
                using (var dlg = new FolderBrowserDialog { Description = "选择源文件夹" })
                {
                    dlg.SelectedPath = txtSource.Text.Trim();
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        txtSource.Text = dlg.SelectedPath;
                        AutoDetectOperation();
                    }
                }
            }
            else
            {
                using (var dlg = new OpenFileDialog { Filter = "压缩包|*.7z;*.zip;*.rar;*.tar;*.gz;*.bz2;*.xz|所有文件|*.*" })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        txtSource.Text = dlg.FileName;
                        AutoDetectOperation();
                    }
                }
            }
        }

        private void btnBrowseTarget_Click(object sender, EventArgs e)
        {
            if (cmbOperation.SelectedIndex == 0)
            {
                using (var dlg = new FolderBrowserDialog { Description = "选择解压输出目录（留空则自动）" })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        txtTarget.Text = dlg.SelectedPath;
                    }
                }
            }
            else
            {
                using (var dlg = new SaveFileDialog
                {
                    Filter = "7z 格式|*.7z|zip 格式|*.zip",
                    FileName = Path.GetFileNameWithoutExtension(txtSource.Text.Trim()) + ".7z"
                })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        txtTarget.Text = dlg.FileName;
                    }
                }
            }
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            string source = txtSource.Text.Trim();
            if (string.IsNullOrEmpty(source))
            {
                MessageBox.Show(this, "源路径不能为空。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!Directory.Exists(source) && !File.Exists(source))
            {
                MessageBox.Show(this, "源路径不存在，请检查。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _task.Source = source;
            _task.Operation = (ArchiveOperation)cmbOperation.SelectedIndex;
            string target = txtTarget.Text.Trim();
            _task.Target = string.IsNullOrEmpty(target) ? null : target;
            _task.State = ArchiveTool.Core.TaskState.Pending;

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
