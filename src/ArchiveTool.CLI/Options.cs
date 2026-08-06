using ArchiveTool.Core;
using CommandLine;

namespace ArchiveTool.CLI
{
    [Verb("extract", HelpText = "批量解压多个压缩包到各自同名文件夹")]
    public class ExtractOptions
    {
        [Value(0, MetaName = "inputs", Required = true, HelpText = "压缩包路径，支持通配符，如 *.7z 或用引号包多个")]
        public System.Collections.Generic.IEnumerable<string> Inputs { get; set; }

        [Option('o', "output", HelpText = "统一输出目录（留空则解压到压缩包同名文件夹）")]
        public string OutputDir { get; set; }

        [Option('p', "password", HelpText = "解压密码")]
        public string Password { get; set; }

        [Option('w', "overwrite", HelpText = "同名处理: Overwrite/Skip/Rename，默认 Overwrite")]
        public OverwriteMode Overwrite { get; set; } = OverwriteMode.Overwrite;

        [Option('7', "7z", HelpText = "7z.exe 路径（默认自动查找内置/系统安装）")]
        public string SevenZip { get; set; }

        [Option('s', "silent", HelpText = "静默模式，不输出进度")]
        public bool Silent { get; set; }
    }

    [Verb("compress", HelpText = "批量压缩多个文件夹/文件，每个源单独成包")]
    public class CompressOptions
    {
        [Value(0, MetaName = "inputs", Required = true, HelpText = "要压缩的文件夹或文件路径，支持通配符")]
        public System.Collections.Generic.IEnumerable<string> Inputs { get; set; }

        [Option('f', "format", HelpText = "目标格式: 7z/zip，默认 7z")]
        public string Format { get; set; } = "7z";

        [Option('o', "output", HelpText = "输出目录（留空则输出到源旁边）")]
        public string OutputDir { get; set; }

        [Option('p', "password", HelpText = "加密密码")]
        public string Password { get; set; }

        [Option('l', "level", HelpText = "压缩级别 0-9，默认 5")]
        public int Level { get; set; } = 5;

        [Option('r', "no-recursive", HelpText = "不包含子目录（默认包含）")]
        public bool NoRecursive { get; set; }

        [Option('m', "filter", HelpText = "文件筛选，如 *.jpg")]
        public string Filter { get; set; }

        [Option('7', "7z", HelpText = "7z.exe 路径（默认自动查找内置/系统安装）")]
        public string SevenZip { get; set; }

        [Option('s', "silent", HelpText = "静默模式，不输出进度")]
        public bool Silent { get; set; }
    }

    [Verb("convert", HelpText = "批量转换压缩包格式（解压后重压为目标格式，如 zip 转 7z）")]
    public class ConvertOptions
    {
        [Value(0, MetaName = "inputs", Required = true, HelpText = "要转换的压缩包路径，支持通配符")]
        public System.Collections.Generic.IEnumerable<string> Inputs { get; set; }

        [Option('f', "format", HelpText = "目标格式: 7z/zip，默认 7z")]
        public string Format { get; set; } = "7z";

        [Option('o', "output", HelpText = "输出目录（留空则输出到源旁边）")]
        public string OutputDir { get; set; }

        [Option('p', "password", HelpText = "解压密码（加密压缩包）")]
        public string Password { get; set; }

        [Option('l', "level", HelpText = "压缩级别 0-9，默认 5")]
        public int Level { get; set; } = 5;

        [Option('7', "7z", HelpText = "7z.exe 路径（默认自动查找内置/系统安装）")]
        public string SevenZip { get; set; }

        [Option('s', "silent", HelpText = "静默模式，不输出进度")]
        public bool Silent { get; set; }
    }
}
