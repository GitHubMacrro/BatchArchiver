using System;
using System.IO;
using System.Reflection;

namespace ArchiveTool.Core
{
    public static class SevenZipLocator
    {
        public static string ExecutableName => "7z.exe";
        public static string DynamicLibraryName => "7z.dll";

        public static string FindExecutable(string overridePath)
        {
            if (!string.IsNullOrWhiteSpace(overridePath))
            {
                if (File.Exists(overridePath)) return overridePath;
                throw new FileNotFoundException("指定的 7z.exe 路径不存在: " + overridePath);
            }

            // 1) 程序目录内置
            string embedded = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ExecutableName);
            if (File.Exists(embedded)) return embedded;

            // 2) 从嵌入资源提取到本地数据目录（单文件发布场景）
            string extracted = TryExtractFromResources();
            if (extracted != null) return extracted;

            // 3) 系统已安装 7-Zip
            foreach (var baseDir in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Path.GetPathRoot(Environment.SystemDirectory)
            })
            {
                string candidate = Path.Combine(baseDir, "7-Zip", ExecutableName);
                if (File.Exists(candidate)) return candidate;
            }

            throw new FileNotFoundException(
                "未找到 7z.exe。请将 7z.exe（及 7z.dll）放到程序所在目录，或在设置中指定 7-Zip 安装目录。");
        }

        private static string TryExtractFromResources()
        {
            try
            {
                var asm = Assembly.GetEntryAssembly() ?? Assembly.GetCallingAssembly();
                string exeResource = FindResourceName(asm, ExecutableName);
                string dllResource = FindResourceName(asm, DynamicLibraryName);
                if (exeResource == null && dllResource == null) return null;

                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ArchiveTool");
                Directory.CreateDirectory(dir);

                string exePath = Path.Combine(dir, ExecutableName);
                string dllPath = Path.Combine(dir, DynamicLibraryName);

                if (exeResource != null && (!File.Exists(exePath) || new FileInfo(exePath).Length == 0))
                {
                    ExtractResource(asm, exeResource, exePath);
                }
                if (dllResource != null && (!File.Exists(dllPath) || new FileInfo(dllPath).Length == 0))
                {
                    ExtractResource(asm, dllResource, dllPath);
                }

                return File.Exists(exePath) ? exePath : null;
            }
            catch
            {
                return null;
            }
        }

        private static string FindResourceName(Assembly asm, string fileName)
        {
            string logicalName = "SevenZip." + Path.GetExtension(fileName).TrimStart('.');
            string[] names = asm.GetManifestResourceNames();
            foreach (var name in names)
            {
                if (string.Equals(name, logicalName, StringComparison.OrdinalIgnoreCase))
                    return name;
            }
            // 回退：按扩展名 + 排除 costura
            foreach (var name in names)
            {
                if (name.EndsWith("." + Path.GetExtension(fileName).TrimStart('.'), StringComparison.OrdinalIgnoreCase) &&
                    name.IndexOf("costura", StringComparison.OrdinalIgnoreCase) < 0)
                    return name;
            }
            return null;
        }

        private static void ExtractResource(Assembly asm, string resourceName, string destPath)
        {
            using (var stream = asm.GetManifestResourceStream(resourceName))
            {
                if (stream == null) return;
                using (var file = File.Create(destPath))
                {
                    stream.CopyTo(file);
                }
            }
        }
    }
}
