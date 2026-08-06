using System;

namespace ArchiveTool.Core
{
    public enum ArchiveOperation
    {
        Extract,
        Compress,
        Convert
    }

    public enum ArchiveFormat
    {
        SevenZip,
        Zip
    }

    public enum OverwriteMode
    {
        Overwrite,
        Skip,
        Rename
    }

    public enum TaskState
    {
        Pending,
        Running,
        Success,
        Failed,
        Skipped,
        Canceled
    }

    public class ArchiveTask
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        public ArchiveOperation Operation { get; set; }

        public string Source { get; set; }

        public string Target { get; set; }

        public ArchiveFormat Format { get; set; } = ArchiveFormat.SevenZip;

        public string Password { get; set; }

        public bool Recursive { get; set; } = true;

        public string FileFilter { get; set; }

        public OverwriteMode OverwriteMode { get; set; } = OverwriteMode.Overwrite;

        public int CompressionLevel { get; set; } = 5;

        public TaskState State { get; set; } = TaskState.Pending;

        public string Message { get; set; }

        public DateTime? StartedAt { get; set; }

        public DateTime? FinishedAt { get; set; }

        [System.ComponentModel.Browsable(false)]
        [System.Xml.Serialization.XmlIgnore]
        public string LastErrorText { get; set; }

        [System.ComponentModel.Browsable(false)]
        [System.Xml.Serialization.XmlIgnore]
        public bool IsPeeled { get; set; }

        [System.ComponentModel.Browsable(false)]
        [System.Xml.Serialization.XmlIgnore]
        public SevenZipResult Result { get; set; }
    }
}
