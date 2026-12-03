using System;
using System.IO;
using System.Text;

namespace QuickFiler.AddIn
{
    /// <summary>简单日志：%LOCALAPPDATA%\QuickFiler\logs\yyyyMMdd.log。</summary>
    static class Log
    {
        static readonly object Lock = new object();

        public static void Info(string message) => Write("INFO", message);

        public static void Error(string message, Exception ex = null) =>
            Write("ERROR", ex == null ? message : message + Environment.NewLine + ex);

        static void Write(string level, string message)
        {
            try
            {
                lock (Lock)
                {
                    var dir = Path.Combine(AppServices.LocalDir, "logs");
                    Directory.CreateDirectory(dir);
                    var path = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd") + ".log");
                    File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}", Encoding.UTF8);
                }
            }
            catch (IOException)
            {
                // 日志失败不影响主流程
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
