using System;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ArchiveTool.Core
{
    public class SevenZipProgressEventArgs : EventArgs
    {
        public int Percent { get; }
        public string OutputLine { get; }
        public SevenZipProgressEventArgs(int percent, string outputLine)
        {
            Percent = percent;
            OutputLine = outputLine;
        }
    }

    public class SevenZipResult
    {
        public long Size { get; set; }
        public long Compressed { get; set; }
        public int Files { get; set; }
        public int Folders { get; set; }

        public bool HasSummary { get; set; }

        public double CompressionRatio
        {
            get
            {
                if (Size <= 0) return 0;
                return (1.0 - (double)Compressed / Size) * 100.0;
            }
        }
    }

    public class SevenZipRunner
    {
        private static readonly Regex PercentRegex = new Regex(
            @"(\d{1,3})\s*%", RegexOptions.Compiled);
        private static readonly Regex SizeRegex = new Regex(
            @"^\s*Size:\s+(\d+)\s*$", RegexOptions.Compiled);
        private static readonly Regex CompressedRegex = new Regex(
            @"^\s*Compressed:\s+(\d+)\s*$", RegexOptions.Compiled);
        private static readonly Regex FilesRegex = new Regex(
            @"^\s*Files:\s+(\d+)\s*$", RegexOptions.Compiled);
        private static readonly Regex FoldersRegex = new Regex(
            @"^\s*Folders:\s+(\d+)\s*$", RegexOptions.Compiled);
        private static readonly Regex ArchiveSizeRegex = new Regex(
            @"^\s*Archive size:\s+(\d+)", RegexOptions.Compiled);
        private static readonly Regex FilesReadRegex = new Regex(
            @"^\s*Files read from disk:\s+(\d+)", RegexOptions.Compiled);
        private static readonly Regex ScanBytesRegex = new Regex(
            @"(\d+)\s+bytes", RegexOptions.Compiled);

        private readonly SevenZipResult _result = new SevenZipResult();

        public string SevenZipPath { get; }

        public SevenZipRunner(string sevenZipPath)
        {
            SevenZipPath = sevenZipPath;
        }

        public event EventHandler<SevenZipProgressEventArgs> Progress;

        public event EventHandler<string> ErrorLine;

        public event EventHandler<int> Completed; // exit code

        public event EventHandler<SevenZipResult> SummaryReady;

        public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
        {
            _result.HasSummary = false;
            _result.Size = 0;
            _result.Compressed = 0;
            _result.Files = 0;
            _result.Folders = 0;

            var psi = new ProcessStartInfo
            {
                FileName = SevenZipPath,
                Arguments = string.Join(" ", args),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.GetEncoding(0),
                StandardErrorEncoding = Encoding.GetEncoding(0),
                CreateNoWindow = true
            };

            using (var process = new Process { StartInfo = psi })
            {
                process.Start();

                var outputTask = ReadOutputAsync(process.StandardOutput, s => OnStdLine(s));
                var errorTask = ReadOutputAsync(process.StandardError, s => OnErrorLine(s));

                using (cancellationToken.Register(() =>
                {
                    try { if (!process.HasExited) process.Kill(); } catch { }
                }))
                {
                    await Task.WhenAll(process.WaitForExitAsyncWrapper(), outputTask, errorTask).ConfigureAwait(false);
                }

                OnCompleted(process.ExitCode);
                SummaryReady?.Invoke(this, _result);
                return process.ExitCode;
            }
        }

        private async Task ReadOutputAsync(System.IO.StreamReader reader, Action<string> onLine)
        {
            string line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                onLine(line);
            }
        }

        private void OnStdLine(string line)
        {
            int percent = -1;
            var m = PercentRegex.Match(line);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int parsed))
            {
                percent = parsed;
            }

            ParseSummaryLine(line);

            Progress?.Invoke(this, new SevenZipProgressEventArgs(percent, line));
        }

        private void ParseSummaryLine(string line)
        {
            Match m;
            m = SizeRegex.Match(line);
            if (m.Success)
            {
                _result.Size = long.Parse(m.Groups[1].Value);
                _result.HasSummary = true;
                return;
            }
            m = CompressedRegex.Match(line);
            if (m.Success)
            {
                _result.Compressed = long.Parse(m.Groups[1].Value);
                _result.HasSummary = true;
                return;
            }
            m = FilesRegex.Match(line);
            if (m.Success)
            {
                _result.Files = int.Parse(m.Groups[1].Value);
                return;
            }
            m = FoldersRegex.Match(line);
            if (m.Success)
            {
                _result.Folders = int.Parse(m.Groups[1].Value);
                return;
            }
            m = ArchiveSizeRegex.Match(line);
            if (m.Success)
            {
                _result.Compressed = long.Parse(m.Groups[1].Value);
                _result.HasSummary = true;
                return;
            }
            m = FilesReadRegex.Match(line);
            if (m.Success)
            {
                _result.Files = int.Parse(m.Groups[1].Value);
                return;
            }
            m = ScanBytesRegex.Match(line);
            if (m.Success && _result.Size == 0)
            {
                _result.Size = long.Parse(m.Groups[1].Value);
            }
        }

        private void OnErrorLine(string line)
        {
            ErrorLine?.Invoke(this, line);
        }

        private void OnCompleted(int exitCode)
        {
            Completed?.Invoke(this, exitCode);
        }
    }

    internal static class ProcessExtensions
    {
        public static Task WaitForExitAsyncWrapper(this Process process)
        {
            var tcs = new TaskCompletionSource<bool>();
            process.EnableRaisingEvents = true;
            process.Exited += (s, e) =>
            {
                try { process.WaitForExit(); } catch { }
                tcs.TrySetResult(true);
            };
            if (process.HasExited) tcs.TrySetResult(true);
            return tcs.Task;
        }
    }
}
