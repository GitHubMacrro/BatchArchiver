using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ArchiveTool.Core
{
    public class TaskEventArgs : EventArgs
    {
        public ArchiveTask Task { get; }
        public TaskEventArgs(ArchiveTask task) { Task = task; }
    }

    public class TaskProgressEventArgs : EventArgs
    {
        public ArchiveTask Task { get; }
        public int Percent { get; }
        public string OutputLine { get; }
        public TaskProgressEventArgs(ArchiveTask task, int percent, string outputLine)
        {
            Task = task;
            Percent = percent;
            OutputLine = outputLine;
        }
    }

    public class BatchSummary
    {
        public int Total { get; set; }
        public int Succeeded { get; set; }
        public int Failed { get; set; }
        public int Skipped { get; set; }
        public int Canceled { get; set; }
        public TimeSpan Elapsed { get; set; }
    }

    public class BatchProcessor
    {
        private readonly string _sevenZipPath;
        private readonly List<ArchiveTask> _tasks = new List<ArchiveTask>();
        private readonly object _targetLock = new object();
        private readonly HashSet<string> _reservedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<ArchiveTask> Tasks => _tasks;

        public string DefaultOutputDir { get; set; }
        public string DefaultPassword { get; set; }
        public OverwriteMode DefaultOverwriteMode { get; set; } = OverwriteMode.Overwrite;

        public int MaxDegreeOfParallelism { get; set; } = Math.Max(1, Environment.ProcessorCount / 2);

        public event EventHandler<TaskEventArgs> TaskStarted;
        public event EventHandler<TaskEventArgs> TaskFinished;
        public event EventHandler<TaskProgressEventArgs> TaskProgress;
        public event EventHandler<TaskEventArgs> TaskFailed;
        public event EventHandler<BatchSummary> BatchCompleted;

        public BatchProcessor(string sevenZipPath)
        {
            _sevenZipPath = sevenZipPath;
        }

        public void AddTask(ArchiveTask task)
        {
            _tasks.Add(task);
        }

        public void Clear()
        {
            _tasks.Clear();
        }

        public void RemoveTask(ArchiveTask task)
        {
            _tasks.Remove(task);
        }

        public List<ArchiveTask> GetFailedTasks()
        {
            return _tasks.Where(t => t.State == TaskState.Failed).ToList();
        }

        public void ResetFailedTasks()
        {
            foreach (var t in _tasks.Where(t => t.State == TaskState.Failed))
            {
                t.State = TaskState.Pending;
                t.Message = null;
            }
        }

        public void ResetAllToPending()
        {
            foreach (var t in _tasks)
            {
                if (t.State == TaskState.Canceled || t.State == TaskState.Failed)
                {
                    t.State = TaskState.Pending;
                    t.Message = null;
                    t.StartedAt = null;
                    t.FinishedAt = null;
                }
            }
        }

        public async Task<BatchSummary> RunAsync(CancellationToken cancellationToken)
        {
            var startedAt = DateTime.Now;
            int succeeded = 0, failed = 0, skipped = 0, canceled = 0;
            var countLock = new object();
            var semaphore = new SemaphoreSlim(MaxDegreeOfParallelism);

            lock (_targetLock)
            {
                _reservedPaths.Clear();
            }

            var pending = _tasks.Where(t => t.State == TaskState.Pending).ToList();

            var tasks = new List<Task>();
            foreach (var task in pending)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    task.State = TaskState.Canceled;
                    lock (countLock) canceled++;
                    continue;
                }

                tasks.Add(RunSingleTaskAsync(task, cancellationToken, semaphore, countLock,
                    () => succeeded++, () => failed++, () => skipped++, () => canceled++));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);

            var summary = new BatchSummary
            {
                Total = _tasks.Count,
                Succeeded = succeeded,
                Failed = failed,
                Skipped = skipped,
                Canceled = canceled,
                Elapsed = DateTime.Now - startedAt
            };
            AppLog.Info(string.Format("[汇总] 成功 {0} / 失败 {1} / 跳过 {2} / 取消 {3}，耗时 {4:hh\\:mm\\:ss}",
                succeeded, failed, skipped, canceled, summary.Elapsed));
            BatchCompleted?.Invoke(this, summary);
            return summary;
        }

        private async Task RunSingleTaskAsync(ArchiveTask task, CancellationToken cancellationToken,
            SemaphoreSlim semaphore, object countLock,
            Action onSuccess, Action onFail, Action onSkip, Action onCancel)
        {
            try
            {
                await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                task.State = TaskState.Canceled;
                task.Message = "已取消";
                lock (countLock) onCancel();
                return;
            }

            try
            {
                task.State = TaskState.Running;
                task.StartedAt = DateTime.Now;
                task.Message = null;
                task.LastErrorText = null;
                task.IsPeeled = false;
                task.Result = null;
                AppLog.Info("[开始] " + task.Operation + " | " + task.Source);
                TaskStarted?.Invoke(this, new TaskEventArgs(task));

                try
                {
                    await ExecuteTaskAsync(task, cancellationToken).ConfigureAwait(false);

                    if (task.State == TaskState.Canceled)
                    {
                        lock (countLock) onCancel();
                    }
                    else if (task.State == TaskState.Skipped)
                    {
                        lock (countLock) onSkip();
                    }
                    else
                    {
                        task.State = TaskState.Success;
                        lock (countLock) onSuccess();
                    }
                }
                catch (OperationCanceledException)
                {
                    task.State = TaskState.Canceled;
                    task.Message = "已取消";
                    AppLog.Warn("[取消] " + task.Source);
                    CleanupCanceledArtifacts(task);
                    lock (countLock) onCancel();
                }
                catch (Exception ex)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        task.State = TaskState.Canceled;
                        task.Message = "已取消";
                        AppLog.Warn("[取消] " + task.Source + " -> " + ex.Message);
                        CleanupCanceledArtifacts(task);
                        lock (countLock) onCancel();
                    }
                    else
                    {
                        task.State = TaskState.Failed;
                        task.Message = ex.Message;
                        AppLog.Error("[失败] " + task.Source + " -> " + ex);
                        lock (countLock) onFail();
                        TaskFailed?.Invoke(this, new TaskEventArgs(task));
                    }
                }
                finally
                {
                    task.FinishedAt = DateTime.Now;
                    AppLog.Info("[结束] " + task.Operation + " | " + task.Source + " | 状态=" + task.State);
                    TaskFinished?.Invoke(this, new TaskEventArgs(task));
                }
            }
            finally
            {
                semaphore.Release();
            }
        }

        private async Task ExecuteTaskAsync(ArchiveTask task, CancellationToken cancellationToken)
        {
            if (task.Operation == ArchiveOperation.Extract)
            {
                await ExecuteExtractAsync(task, cancellationToken).ConfigureAwait(false);
            }
            else if (task.Operation == ArchiveOperation.Convert)
            {
                await ExecuteConvertAsync(task, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await ExecuteCompressAsync(task, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task ExecuteConvertAsync(ArchiveTask task, CancellationToken cancellationToken)
        {
            string archive = task.Source;
            if (!File.Exists(archive))
                throw new FileNotFoundException("压缩包不存在: " + archive);

            string targetArchive = task.Target;
            if (string.IsNullOrEmpty(targetArchive))
            {
                string ext = task.Format == ArchiveFormat.Zip ? ".zip" : ".7z";
                targetArchive = Path.Combine(
                    string.IsNullOrEmpty(DefaultOutputDir) ? Path.GetDirectoryName(archive) : DefaultOutputDir,
                    Path.GetFileNameWithoutExtension(archive) + ext);
                lock (_targetLock)
                {
                    string candidate = targetArchive;
                    int i = 2;
                    while (_reservedPaths.Contains(candidate) || File.Exists(candidate))
                    {
                        candidate = Path.Combine(
                            string.IsNullOrEmpty(DefaultOutputDir) ? Path.GetDirectoryName(archive) : DefaultOutputDir,
                            Path.GetFileNameWithoutExtension(archive) + "_" + i + ext);
                        i++;
                    }
                    _reservedPaths.Add(candidate);
                    targetArchive = candidate;
                }
            }
            task.Target = targetArchive;

            string tempDir = Path.Combine(Path.GetTempPath(), "ArchiveTool_Convert_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            AppLog.Info("  转换开始: " + archive + " -> " + targetArchive + "（临时目录 " + tempDir + "）");

            try
            {
                string password = task.Password ?? DefaultPassword;
                var extractArgs = SevenZipArgsBuilder.BuildExtractArgs(archive, tempDir, password, task.OverwriteMode);
                var extractRunner = CreateRunner(task);
                int ex = await extractRunner.RunAsync(extractArgs, cancellationToken).ConfigureAwait(false);
                if (ex != 0)
                {
                    throw new InvalidOperationException(TranslateExtractError(task, archive, ex));
                }

                var inner = new ArchiveTask
                {
                    Operation = ArchiveOperation.Compress,
                    Source = tempDir + Path.DirectorySeparatorChar + "*",
                    Target = targetArchive,
                    Format = task.Format,
                    Password = password,
                    CompressionLevel = task.CompressionLevel,
                    Recursive = true
                };
                var compressArgs = SevenZipArgsBuilder.BuildCompressArgs(inner, targetArchive);
                var compressRunner = CreateRunner(task);
                int cx = await compressRunner.RunAsync(compressArgs, cancellationToken).ConfigureAwait(false);
                if (cx != 0)
                {
                    throw new InvalidOperationException(TranslateCompressError(task, cx));
                }
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                }
                catch (Exception ex)
                {
                    AppLog.Warn("  清理转换临时目录失败: " + ex.Message);
                }
            }
        }

        private async Task ExecuteExtractAsync(ArchiveTask task, CancellationToken cancellationToken)
        {
            string archive = task.Source;
            if (!File.Exists(archive))
                throw new FileNotFoundException("压缩包不存在: " + archive);

            CheckDiskSpace(task, archive);

            string extractDir = ResolveAndReserveExtractDir(task, archive);
            task.Target = extractDir;
            if (!Directory.Exists(extractDir)) Directory.CreateDirectory(extractDir);

            string password = task.Password ?? DefaultPassword;
            var args = SevenZipArgsBuilder.BuildExtractArgs(archive, extractDir, password, task.OverwriteMode);
            AppLog.Info("  7z 命令: " + SevenZipArgsBuilder.ToDisplayString(args));

            var runner = CreateRunner(task);
            int exitCode = await runner.RunAsync(args, cancellationToken).ConfigureAwait(false);
            if (exitCode != 0)
            {
                throw new InvalidOperationException(TranslateExtractError(task, archive, exitCode));
            }
        }

        private void CheckDiskSpace(ArchiveTask task, string archive)
        {
            try
            {
                string targetDir = task.Target;
                if (string.IsNullOrEmpty(targetDir))
                {
                    targetDir = ResolveExtractBaseDir(task);
                }
                string root = Path.GetPathRoot(targetDir);
                if (string.IsNullOrEmpty(root)) return;

                var entries = ArchiveInspector.ListEntries(_sevenZipPath, archive);
                long needed = ArchiveInspector.GetTotalFileSize(entries);
                long free = GetFreeSpace(root);

                if (free > 0 && needed > free)
                {
                    throw new InvalidOperationException(string.Format(
                        "磁盘空间不足：解压需要约 {0:N0} MB，{1} 盘剩余 {2:N0} MB。",
                        needed / 1024 / 1024, root, free / 1024 / 1024));
                }
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch
            {
                // 预检失败不阻塞解压（探测失败由后续 7z 处理）
            }
        }

        private static long GetFreeSpace(string root)
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady && string.Equals(drive.RootDirectory.FullName, root, StringComparison.OrdinalIgnoreCase))
                {
                    return drive.AvailableFreeSpace;
                }
            }
            return -1;
        }

        private string TranslateExtractError(ArchiveTask task, string archive, int exitCode)
        {
            string errorText = GetLastErrorText(task);
            bool hasPw = !string.IsNullOrEmpty(task.Password ?? DefaultPassword);
            bool pwLike = errorText.IndexOf("wrong password", StringComparison.OrdinalIgnoreCase) >= 0
                       || errorText.IndexOf("cannot open encrypted", StringComparison.OrdinalIgnoreCase) >= 0
                       || errorText.IndexOf("encrypted", StringComparison.OrdinalIgnoreCase) >= 0 && hasPw;

            if (exitCode == 2)
            {
                if (pwLike || hasPw) return "解压失败：密码不正确（或压缩包已损坏）。请检查密码。";
                return "解压失败：压缩包已损坏或不完整。";
            }
            if (exitCode == 7) return "解压失败：参数有误（内部错误）。";
            if (exitCode == 8) return "解压失败：内存不足。";
            if (exitCode == 255) return "解压已取消。";
            return "解压失败，7z 退出码 " + exitCode + "。" + (string.IsNullOrEmpty(errorText) ? "" : " 详情: " + errorText);
        }

        private string ResolveAndReserveExtractDir(ArchiveTask task, string archive)
        {
            // 1) 显式目标：锁内检测冲突，冲突则报错（不擅自改名）
            if (!string.IsNullOrEmpty(task.Target))
            {
                lock (_targetLock)
                {
                    if (_reservedPaths.Contains(task.Target))
                    {
                        throw new InvalidOperationException("目标路径冲突，已被其他任务使用: " + task.Target);
                    }
                    _reservedPaths.Add(task.Target);
                    return task.Target;
                }
            }

            // 2) 自动解析基础目录（锁内改名 + 登记）
            string baseDir = ResolveExtractBaseDir(task);
            string outputDir;
            lock (_targetLock)
            {
                outputDir = ReserveUniquePath(baseDir);
            }

            // 3) 剥壳探测（锁外，慢）：包内单层顶层目录名 == 输出目录名时解到父目录
            //    真实写入路径是 outputDir（父目录\顶层名），已被步骤2登记，父目录本身可共享
            string peeled = TryPeelTopLevel(task, archive, outputDir);
            if (string.IsNullOrEmpty(peeled) || string.Equals(peeled, outputDir, StringComparison.OrdinalIgnoreCase))
            {
                task.IsPeeled = false;
                return outputDir;
            }

            task.IsPeeled = true;
            return peeled;
        }

        private string ResolveExtractBaseDir(ArchiveTask task)
        {
            string defaultDir = DefaultOutputDir;
            if (!string.IsNullOrEmpty(defaultDir))
            {
                string folderName = Path.GetFileNameWithoutExtension(task.Source);
                return Path.Combine(defaultDir, folderName);
            }
            return Path.Combine(Path.GetDirectoryName(task.Source), Path.GetFileNameWithoutExtension(task.Source));
        }

        private string ReserveUniquePath(string basePath)
        {
            string candidate = basePath;
            int i = 2;
            while (_reservedPaths.Contains(candidate))
            {
                candidate = basePath + "_" + i;
                i++;
            }
            _reservedPaths.Add(candidate);
            return candidate;
        }

        private string TryPeelTopLevel(ArchiveTask task, string archive, string outputDir)
        {
            string outputFolderName = Path.GetFileName(outputDir);
            if (string.IsNullOrEmpty(outputFolderName)) return null;

            try
            {
                var entries = ArchiveInspector.ListEntries(_sevenZipPath, archive);
                string topLevel = ArchiveInspector.GetSingleTopLevelFolder(entries);
                if (!string.IsNullOrEmpty(topLevel) &&
                    string.Equals(topLevel, outputFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    AppLog.Info("  检测到包内单层顶层目录 \"" + topLevel + "\"，解压到父目录避免嵌套");
                    return Path.GetDirectoryName(outputDir);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("  解压前探测失败，按原目录解压: " + ex.Message);
            }

            return null;
        }

        private SevenZipRunner CreateRunner(ArchiveTask task)
        {
            var runner = new SevenZipRunner(_sevenZipPath);
            runner.Progress += (s, e) => TaskProgress?.Invoke(this,
                new TaskProgressEventArgs(task, e.Percent, e.OutputLine));
            runner.ErrorLine += (s, line) =>
            {
                if (string.IsNullOrEmpty(task.LastErrorText)) task.LastErrorText = line;
                else task.LastErrorText += Environment.NewLine + line;
            };
            runner.SummaryReady += (s, result) => task.Result = result;
            return runner;
        }

        private string ResolveExtractActualDir(ArchiveTask task, string archive, string outputDir)
        {
            string outputFolderName = Path.GetFileName(outputDir);
            if (string.IsNullOrEmpty(outputFolderName)) return outputDir;

            try
            {
                var entries = ArchiveInspector.ListEntries(_sevenZipPath, archive);
                string topLevel = ArchiveInspector.GetSingleTopLevelFolder(entries);
                if (!string.IsNullOrEmpty(topLevel) &&
                    string.Equals(topLevel, outputFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    AppLog.Info("  检测到包内单层顶层目录 \"" + topLevel + "\"，解压到父目录避免嵌套");
                    return Path.GetDirectoryName(outputDir);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("  解压前探测失败，按原目录解压: " + ex.Message);
            }

            return outputDir;
        }

        private async Task ExecuteCompressAsync(ArchiveTask task, CancellationToken cancellationToken)
        {
            string source = task.Source;
            if (!Directory.Exists(source) && !File.Exists(source))
                throw new FileNotFoundException("源路径不存在: " + source);

            string archivePath = ResolveCompressTarget(task);
            task.Target = archivePath;
            string dir = Path.GetDirectoryName(archivePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(archivePath))
            {
                File.Delete(archivePath);
                AppLog.Info("  已删除旧归档，避免追加: " + archivePath);
            }

            string password = task.Password ?? DefaultPassword;
            task.Password = password;

            var args = SevenZipArgsBuilder.BuildCompressArgs(task, archivePath);
            AppLog.Info("  7z 命令: " + SevenZipArgsBuilder.ToDisplayString(args));

            var runner = CreateRunner(task);
            int exitCode = await runner.RunAsync(args, cancellationToken).ConfigureAwait(false);
            if (exitCode != 0)
            {
                throw new InvalidOperationException(TranslateCompressError(task, exitCode));
            }
        }

        private string TranslateCompressError(ArchiveTask task, int exitCode)
        {
            string errorText = GetLastErrorText(task);
            if (exitCode == 2) return "压缩失败：无法写入输出文件（可能磁盘已满、目录无权限或文件被占用）。";
            if (exitCode == 7) return "压缩失败：参数有误（内部错误）。";
            if (exitCode == 8) return "压缩失败：内存不足。";
            if (exitCode == 255) return "压缩已取消。";
            return "压缩失败，7z 退出码 " + exitCode + "。" + (string.IsNullOrEmpty(errorText) ? "" : " 详情: " + errorText);
        }

        private string GetLastErrorText(ArchiveTask task)
        {
            string text = task.LastErrorText;
            if (string.IsNullOrEmpty(text)) return "";
            string trimmed = text.Trim();
            if (trimmed.Length > 200) trimmed = trimmed.Substring(0, 200);
            return trimmed.Replace("\r", " ").Replace("\n", " ");
        }

        private void CleanupCanceledArtifacts(ArchiveTask task)
        {
            if (string.IsNullOrEmpty(task.Target)) return;

            try
            {
                if (task.Operation == ArchiveOperation.Extract)
                {
                    if (task.IsPeeled)
                    {
                        // 剥壳解压到共享父目录：只删本次包解出的顶层子目录（=源包名），不碰其他
                        string topFolder = Path.GetFileNameWithoutExtension(task.Source);
                        string child = Path.Combine(task.Target, topFolder);
                        if (Directory.Exists(child))
                        {
                            Directory.Delete(child, true);
                            AppLog.Info("  已清理取消解压的半成品目录: " + child);
                        }
                    }
                    else if (Directory.Exists(task.Target))
                    {
                        Directory.Delete(task.Target, true);
                        AppLog.Info("  已清理取消解压的半成品目录: " + task.Target);
                    }
                }
                else
                {
                    if (File.Exists(task.Target))
                    {
                        File.Delete(task.Target);
                        AppLog.Info("  已清理取消压缩的半成品归档: " + task.Target);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("  清理取消产物失败: " + ex.Message);
            }
        }

        private string ResolveCompressTarget(ArchiveTask task)
        {
            lock (_targetLock)
            {
                if (!string.IsNullOrEmpty(task.Target))
                {
                    if (_reservedPaths.Contains(task.Target))
                    {
                        throw new InvalidOperationException("目标路径冲突，已被其他任务使用: " + task.Target);
                    }
                    _reservedPaths.Add(task.Target);
                    return task.Target;
                }
            }

            string ext = task.Format == ArchiveFormat.Zip ? ".zip" : ".7z";
            string defaultDir = DefaultOutputDir;
            string sourceName = Directory.Exists(task.Source)
                ? Path.GetFileName(task.Source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                : Path.GetFileNameWithoutExtension(task.Source);

            if (string.IsNullOrEmpty(sourceName))
            {
                sourceName = "archive";
            }

            string baseDir = string.IsNullOrEmpty(defaultDir) ? Path.GetDirectoryName(task.Source) : defaultDir;
            lock (_targetLock)
            {
                string candidate = Path.Combine(baseDir, sourceName + ext);
                int i = 2;
                while (_reservedPaths.Contains(candidate) || File.Exists(candidate))
                {
                    candidate = Path.Combine(baseDir, sourceName + "_" + i + ext);
                    i++;
                }
                _reservedPaths.Add(candidate);
                return candidate;
            }
        }
    }
}
