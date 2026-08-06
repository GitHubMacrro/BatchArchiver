using System;
using System.IO;
using System.Text;
using System.Threading;

namespace ArchiveTool.Core
{
    public static class AppLog
    {
        private static readonly object SyncRoot = new object();
        private static string _logDir;
        private static string _logFile;
        private static int _fileSeq;

        public static string LogDirectory
        {
            get
            {
                if (_logDir == null)
                {
                    try
                    {
                        _logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                    }
                    catch
                    {
                        _logDir = Path.GetTempPath();
                    }
                }
                return _logDir;
            }
        }

        public static string LogFilePath
        {
            get
            {
                if (_logFile == null)
                {
                    _logFile = Path.Combine(LogDirectory,
                        DateTime.Now.ToString("yyyyMMdd") + "_" + Interlocked.Increment(ref _fileSeq) + ".log");
                }
                return _logFile;
            }
        }

        public static void Info(string message)
        {
            Write("INFO ", message);
        }

        public static void Warn(string message)
        {
            Write("WARN ", message);
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", message + " | " + (ex?.ToString() ?? ""));
        }

        private static void Write(string level, string message)
        {
            try
            {
                string line = string.Format("{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}",
                    DateTime.Now, level, message);
                lock (SyncRoot)
                {
                    Directory.CreateDirectory(LogDirectory);
                    File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
            }
        }
    }
}
