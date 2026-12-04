using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Client.Main.Core.Logging
{
    /// <summary>
    /// Lightweight file logger for desktop builds (MuWinGL / MuWinDX).
    /// Writes to logs/client.log (rotating previous run to logs/client.prev.log)
    /// and records unhandled exceptions to logs/crash.log.
    /// </summary>
    public sealed class FileLoggerProvider : ILoggerProvider
    {
        private readonly object _lock = new();
        private readonly string _logDir;
        private readonly string _logPath;
        private readonly string _crashPath;
        private StreamWriter _writer;
        private bool _disposed;

        public FileLoggerProvider(string baseDirectory = null)
        {
            string root = string.IsNullOrWhiteSpace(baseDirectory)
                ? AppContext.BaseDirectory
                : baseDirectory;
            _logDir = Path.Combine(root, "logs");
            Directory.CreateDirectory(_logDir);

            _logPath = Path.Combine(_logDir, "client.log");
            _crashPath = Path.Combine(_logDir, "crash.log");

            try
            {
                string prevPath = Path.Combine(_logDir, "client.prev.log");
                if (File.Exists(_logPath))
                {
                    File.Copy(_logPath, prevPath, overwrite: true);
                }

                _writer = new StreamWriter(
                    new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    AutoFlush = true
                };
                WriteRaw($"=== Client started at {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
            }
            catch
            {
                _writer = null;
            }
        }

        public void HookGlobalExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                string text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [FATAL] UnhandledException (Terminating={e.IsTerminating}): {e.ExceptionObject}";
                WriteCrash(text);
            };

            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                string text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [ERROR] UnobservedTaskException: {e.Exception}";
                WriteRaw(text);
            };
        }

        public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

        internal void WriteLog(string category, LogLevel level, EventId eventId, string message, Exception exception)
        {
            if (_disposed || _writer == null)
                return;

            string line = exception == null
                ? $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] [{category}] {message}"
                : $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] [{category}] {message}{Environment.NewLine}{exception}";

            WriteRaw(line);
        }

        private void WriteCrash(string text)
        {
            WriteRaw(text);
            try
            {
                lock (_lock)
                {
                    File.AppendAllText(_crashPath, text + Environment.NewLine);
                }
            }
            catch
            {
            }
        }

        private void WriteRaw(string line)
        {
            lock (_lock)
            {
                if (_disposed || _writer == null)
                    return;
                try
                {
                    _writer.WriteLine(line);
                }
                catch
                {
                }
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed)
                    return;
                _disposed = true;
                try
                {
                    _writer?.Dispose();
                }
                catch
                {
                }
                _writer = null;
            }
        }

        private sealed class FileLogger : ILogger
        {
            private readonly FileLoggerProvider _provider;
            private readonly string _category;

            public FileLogger(FileLoggerProvider provider, string category)
            {
                _provider = provider;
                _category = category;
            }

            public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                if (!IsEnabled(logLevel))
                    return;

                string message = formatter != null ? formatter(state, exception) : state?.ToString() ?? string.Empty;
                if (string.IsNullOrEmpty(message) && exception == null)
                    return;

                _provider.WriteLog(_category, logLevel, eventId, message, exception);
            }

            private sealed class NullScope : IDisposable
            {
                public static readonly NullScope Instance = new();
                public void Dispose() { }
            }
        }
    }
}
