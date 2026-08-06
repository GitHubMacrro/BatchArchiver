using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ArchiveTool.Core
{
    public static class SevenZipArgsBuilder
    {
        public static string FormatSwitch(ArchiveFormat format)
        {
            switch (format)
            {
                case ArchiveFormat.SevenZip: return "-t7z";
                case ArchiveFormat.Zip: return "-tzip";
                default: throw new ArgumentOutOfRangeException(nameof(format));
            }
        }

        public static string LevelSwitch(int level)
        {
            return "-mx=" + Math.Max(0, Math.Min(9, level));
        }

        public static string PasswordSwitch(string password)
        {
            return string.IsNullOrEmpty(password) ? null : "-p\"" + password + "\"";
        }

        public static string OverwriteSwitch(OverwriteMode mode)
        {
            switch (mode)
            {
                case OverwriteMode.Overwrite: return "-aoa";
                case OverwriteMode.Skip: return "-aos";
                case OverwriteMode.Rename: return "-aou";
                default: throw new ArgumentOutOfRangeException(nameof(mode));
            }
        }

        public static string[] BuildExtractArgs(string archivePath, string outputDir, string password, OverwriteMode mode)
        {
            var args = new List<string>
            {
                "x",
                QuotePath(archivePath),
                "-o" + QuotePath(outputDir),
                "-y",
                "-bso1",
                "-bsp1",
                OverwriteSwitch(mode)
            };

            string pw = PasswordSwitch(password);
            if (pw != null) args.Add(pw);

            return args.ToArray();
        }

        public static string[] BuildCompressArgs(ArchiveTask task, string archivePath)
        {
            var args = new List<string>
            {
                "a",
                QuotePath(archivePath),
                FormatSwitch(task.Format),
                LevelSwitch(task.CompressionLevel),
                "-y",
                "-bso1",
                "-bsp1"
            };

            if (!task.Recursive) args.Add("-r-");

            string pw = PasswordSwitch(task.Password);
            if (pw != null) args.Add(pw);

            bool isDirectory = Directory.Exists(task.Source);
            bool hasFilter = !string.IsNullOrWhiteSpace(task.FileFilter);

            if (hasFilter && isDirectory)
            {
                string root = task.Source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string pattern = Path.Combine(root, task.FileFilter);
                string includeArg = "-ir!" + QuotePath(pattern);
                if (task.Recursive) includeArg = "-ir!" + QuotePath(pattern);
                else includeArg = "-i!" + QuotePath(pattern);
                args.Add(includeArg);
            }
            else
            {
                args.Add(QuotePath(task.Source));
            }

            return args.ToArray();
        }

        public static string ToDisplayString(IEnumerable<string> args)
        {
            return string.Join(" ", args);
        }

        private static string QuotePath(string path)
        {
            if (path.IndexOfAny(new[] { ' ', '"' }) < 0) return path;
            return "\"" + path.Replace("\"", "\\\"") + "\"";
        }
    }
}

