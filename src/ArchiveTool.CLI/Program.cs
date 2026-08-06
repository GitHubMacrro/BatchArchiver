using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArchiveTool.Core;
using CommandLine;
using CommandLine.Text;

namespace ArchiveTool.CLI
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            return Parser.Default.ParseArguments<ExtractOptions, CompressOptions, ConvertOptions>(args)
                .MapResult(
                    (ExtractOptions o) => RunExtract(o).GetAwaiter().GetResult(),
                    (CompressOptions o) => RunCompress(o).GetAwaiter().GetResult(),
                    (ConvertOptions o) => RunConvert(o).GetAwaiter().GetResult(),
                    errs => 1);
        }

        private static async Task<int> RunConvert(ConvertOptions o)
        {
            try
            {
                string sevenZip = SevenZipLocator.FindExecutable(o.SevenZip);
                var processor = new BatchProcessor(sevenZip)
                {
                    DefaultPassword = o.Password,
                    DefaultOutputDir = o.OutputDir
                };

                ArchiveFormat format = ParseFormat(o.Format);
                foreach (var input in ExpandInputs(o.Inputs))
                {
                    processor.AddTask(new ArchiveTask
                    {
                        Operation = ArchiveOperation.Convert,
                        Source = input,
                        Format = format,
                        CompressionLevel = o.Level
                    });
                }

                return await RunBatchAsync(processor, o.Silent).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[错误] " + ex.Message);
                return 2;
            }
        }

        private static async Task<int> RunExtract(ExtractOptions o)
        {
            try
            {
                string sevenZip = SevenZipLocator.FindExecutable(o.SevenZip);
                var processor = new BatchProcessor(sevenZip)
                {
                    DefaultPassword = o.Password,
                    DefaultOverwriteMode = o.Overwrite,
                    DefaultOutputDir = o.OutputDir
                };

                foreach (var input in ExpandInputs(o.Inputs))
                {
                    processor.AddTask(new ArchiveTask
                    {
                        Operation = ArchiveOperation.Extract,
                        Source = input,
                        OverwriteMode = o.Overwrite
                    });
                }

                return await RunBatchAsync(processor, o.Silent).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[错误] " + ex.Message);
                return 2;
            }
        }

        private static async Task<int> RunCompress(CompressOptions o)
        {
            try
            {
                string sevenZip = SevenZipLocator.FindExecutable(o.SevenZip);
                var processor = new BatchProcessor(sevenZip)
                {
                    DefaultPassword = o.Password,
                    DefaultOutputDir = o.OutputDir
                };

                ArchiveFormat format = ParseFormat(o.Format);
                foreach (var input in ExpandInputs(o.Inputs))
                {
                    processor.AddTask(new ArchiveTask
                    {
                        Operation = ArchiveOperation.Compress,
                        Source = input,
                        Format = format,
                        Recursive = !o.NoRecursive,
                        FileFilter = o.Filter,
                        CompressionLevel = o.Level
                    });
                }

                return await RunBatchAsync(processor, o.Silent).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[错误] " + ex.Message);
                return 2;
            }
        }

        private static async Task<int> RunBatchAsync(BatchProcessor processor, bool silent)
        {
            if (!silent)
            {
                processor.TaskStarted += (s, e) => Console.WriteLine("[开始] " + e.Task.Source);
                processor.TaskFinished += (s, e) =>
                {
                    if (e.Task.State != TaskState.Success) return;
                    Console.WriteLine("[完成] " + e.Task.Source + (e.Task.Target == null ? "" : " -> " + e.Task.Target) + "  " + FormatTaskResult(e.Task));
                };
                processor.TaskFailed += (s, e) => Console.Error.WriteLine("[失败] " + e.Task.Source + " -> " + e.Task.Message);
                processor.TaskProgress += (s, e) =>
                {
                    if (e.Percent >= 0) Console.Write("\r" + e.Task.Source + "  " + e.Percent + "%   ");
                };
                processor.BatchCompleted += (s, summary) =>
                {
                    Console.WriteLine();
                    Console.WriteLine(string.Format("完成: 成功 {0} / 失败 {1} / 跳过 {2} / 取消 {3}，耗时 {4:hh\\:mm\\:ss}",
                        summary.Succeeded, summary.Failed, summary.Skipped, summary.Canceled, summary.Elapsed));
                };
            }

            var summary = await processor.RunAsync(CancellationToken.None).ConfigureAwait(false);
            return summary.Failed == 0 && summary.Canceled == 0 ? 0 : 1;
        }

        private static ArchiveFormat ParseFormat(string s)
        {
            if (string.Equals(s, "zip", StringComparison.OrdinalIgnoreCase)) return ArchiveFormat.Zip;
            if (string.Equals(s, "7z", StringComparison.OrdinalIgnoreCase)) return ArchiveFormat.SevenZip;
            throw new ArgumentException("不支持的格式: " + s + "（仅支持 7z/zip）");
        }

        private static string FormatTaskResult(ArchiveTask task)
        {
            var r = task.Result;
            if (r == null || !r.HasSummary) return "";

            if (task.Operation == ArchiveOperation.Extract)
            {
                return r.Files > 0 ? "解出 " + r.Files + " 个文件" : "";
            }

            if (r.Compressed > 0 && r.Size > 0)
            {
                if (r.Compressed >= r.Size)
                {
                    return "完成（" + r.Size + " 字节）";
                }
                int ratio = (int)Math.Round(r.CompressionRatio);
                return string.Format("压缩 {0}%（{1} → {2} 字节）", ratio, r.Size, r.Compressed);
            }

            if (r.Files > 0) return "打包 " + r.Files + " 个文件";
            return "";
        }

        private static IEnumerable<string> ExpandInputs(IEnumerable<string> inputs)
        {
            foreach (var input in inputs)
            {
                if (Directory.Exists(input))
                {
                    yield return input;
                }
                else if (File.Exists(input))
                {
                    yield return input;
                }
                else
                {
                    string dir = Path.GetDirectoryName(input) ?? ".";
                    string pattern = Path.GetFileName(input);
                    if (Directory.Exists(dir))
                    {
                        foreach (var f in Directory.EnumerateFiles(dir, pattern))
                        {
                            yield return f;
                        }
                    }
                }
            }
        }
    }
}
