using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace ArchiveTool.Core
{
    public class ArchiveEntryInfo
    {
        public string Path { get; set; }
        public bool IsFolder { get; set; }
        public long Size { get; set; }
    }

    public static class ArchiveInspector
    {
        public static List<ArchiveEntryInfo> ListEntries(string sevenZipPath, string archivePath, int timeoutMs = 20000)
        {
            var psi = new ProcessStartInfo
            {
                FileName = sevenZipPath,
                Arguments = "l -slt " + Quote(archivePath),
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
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit(timeoutMs);

                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException("无法读取压缩包内容: " + error);
                }

                return ParseSlt(output);
            }
        }

        private static List<ArchiveEntryInfo> ParseSlt(string output)
        {
            var result = new List<ArchiveEntryInfo>();
            using (var reader = new StringReader(output))
            {
                string line;
                string currentPath = null;
                bool isFolder = false;
                long currentSize = 0;
                bool inEntries = false;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("----------", StringComparison.Ordinal))
                    {
                        inEntries = true;
                        continue;
                    }
                    if (!inEntries) continue;

                    if (line.StartsWith("Path = ", StringComparison.OrdinalIgnoreCase))
                    {
                        currentPath = line.Substring("Path = ".Length).Trim();
                    }
                    else if (line.StartsWith("Attributes = ", StringComparison.OrdinalIgnoreCase))
                    {
                        isFolder = line.Substring("Attributes = ".Length).Trim().Contains("D");
                    }
                    else if (line.StartsWith("Size = ", StringComparison.OrdinalIgnoreCase))
                    {
                        long.TryParse(line.Substring("Size = ".Length).Trim(), out currentSize);
                    }
                    else if (line.Length == 0 && currentPath != null)
                    {
                        if (!string.IsNullOrEmpty(currentPath))
                        {
                            result.Add(new ArchiveEntryInfo { Path = currentPath, IsFolder = isFolder, Size = currentSize });
                        }
                        currentPath = null;
                        isFolder = false;
                        currentSize = 0;
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// 若所有条目共享唯一顶层目录，返回该目录名；否则返回 null。
        /// </summary>
        public static string GetSingleTopLevelFolder(List<ArchiveEntryInfo> entries)
        {
            if (entries == null || entries.Count == 0) return null;

            var topLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                string[] parts = entry.Path.Split('\\', '/');
                if (parts.Length >= 2)
                {
                    topLevels.Add(parts[0]);
                }
                else if (entry.IsFolder)
                {
                    topLevels.Add(parts[0]);
                }
                else
                {
                    return null; // 有直接位于根目录的文件
                }
            }

            if (topLevels.Count == 1)
            {
                return topLevels.First();
            }

            return null;
        }

        public static long GetTotalFileSize(List<ArchiveEntryInfo> entries)
        {
            long total = 0;
            foreach (var e in entries)
            {
                if (!e.IsFolder) total += e.Size;
            }
            return total;
        }

        private static string Quote(string path)
        {
            if (path.IndexOf(' ') < 0) return path;
            return "\"" + path + "\"";
        }
    }
}
