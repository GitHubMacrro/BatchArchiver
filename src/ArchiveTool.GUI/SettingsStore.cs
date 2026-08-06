using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace ArchiveTool.GUI
{
    public class GuiSettings
    {
        public int FormatIndex { get; set; } = 0;
        public string Password { get; set; }
        public int OverwriteIndex { get; set; } = 0;
        public int ParallelIndex { get; set; } = 0;
        public bool Recursive { get; set; } = true;
        public string Filter { get; set; }
        public string OutputDir { get; set; }
    }

    public static class SettingsStore
    {
        private static string RootDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "批量解压缩与压缩");
                return dir;
            }
        }

        public static string SettingsPath => Path.Combine(RootDir, "settings.xml");
        public static string TasksPath => Path.Combine(RootDir, "tasks.xml");

        public static GuiSettings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var ser = new XmlSerializer(typeof(GuiSettings));
                    using (var fs = File.OpenRead(SettingsPath))
                    {
                        return (GuiSettings)ser.Deserialize(fs);
                    }
                }
            }
            catch { }
            return new GuiSettings();
        }

        public static void SaveSettings(GuiSettings settings)
        {
            try
            {
                Directory.CreateDirectory(RootDir);
                var ser = new XmlSerializer(typeof(GuiSettings));
                using (var fs = File.Create(SettingsPath))
                {
                    ser.Serialize(fs, settings);
                }
            }
            catch { }
        }

        public static List<ArchiveTool.Core.ArchiveTask> LoadTasks()
        {
            try
            {
                if (File.Exists(TasksPath))
                {
                    var ser = new XmlSerializer(typeof(List<ArchiveTool.Core.ArchiveTask>));
                    using (var fs = File.OpenRead(TasksPath))
                    {
                        return (List<ArchiveTool.Core.ArchiveTask>)ser.Deserialize(fs);
                    }
                }
            }
            catch { }
            return new List<ArchiveTool.Core.ArchiveTask>();
        }

        public static void SaveTasks(List<ArchiveTool.Core.ArchiveTask> tasks)
        {
            try
            {
                Directory.CreateDirectory(RootDir);
                var ser = new XmlSerializer(typeof(List<ArchiveTool.Core.ArchiveTask>));
                using (var fs = File.Create(TasksPath))
                {
                    ser.Serialize(fs, tasks);
                }
            }
            catch { }
        }
    }
}
