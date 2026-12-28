using System.IO;
using System.Text;
using System.Threading;
using BepInEx.Bootstrap;

namespace BepInEx.Logging
{
	/// <summary>
	/// Logs entries using Unity specific outputs.
	/// </summary>
	public class DiskLogListener : ILogListener
	{
		/// <summary>
		/// Log levels to display.
		/// </summary>
		public LogLevel DisplayedLogLevel { get; set; }

		/// <summary>
		/// Writer for the disk log.
		/// </summary>
		public TextWriter LogWriter { get; protected set; }

		/// <summary>
		/// Timer for flushing the logs to a file.
		/// </summary>
		public Timer FlushTimer { get; protected set; }

		/// <summary>
		/// Whether to write Unity log messages to disk log.
		/// </summary>
		public bool WriteFromUnityLog { get; set; }

		/// <summary>
		/// Creates a new disk log listener.
		/// </summary>
		/// <param name="localPath">Path to the log.</param>
		/// <param name="displayedLogLevel">Log levels to display.</param>
		/// <param name="appendLog">Whether to append logs to an already existing log file.</param>
		/// <param name="includeUnityLog">Whether to include Unity log into the disk log.</param>
		public DiskLogListener(string localPath, LogLevel displayedLogLevel = LogLevel.Info, bool appendLog = false, bool includeUnityLog = false)
		{
			WriteFromUnityLog = includeUnityLog;
			DisplayedLogLevel = displayedLogLevel;

			int counter = 1;

			FileStream fileStream;
			string fullPath = Path.IsPathRooted(localPath) ? localPath : Path.Combine(Paths.BepInExRootPath, localPath);
			string logDirectory = Path.GetDirectoryName(fullPath);
			if (!string.IsNullOrEmpty(logDirectory))
				Directory.CreateDirectory(logDirectory);

			while (!Utility.TryOpenFileStream(fullPath, appendLog ? FileMode.Append : FileMode.Create, out fileStream, share: FileShare.ReadWrite, access: FileAccess.Write))
			{
				if (counter == 5)
				{
					Logger.LogError("Couldn't open the Modding API log file for writing. Skipping log file creation");

					return;
				}

				Logger.LogWarning($"Couldn't open log file '{fullPath}' for writing, trying another...");
				fullPath = Path.Combine(logDirectory, Path.GetFileName(localPath) + "." + counter++);
			}

			LogWriter = TextWriter.Synchronized(new StreamWriter(fileStream, Utility.UTF8NoBom));


			FlushTimer = new Timer(o => { LogWriter?.Flush(); }, null, 2000, 2000);
		}

		/// <inheritdoc />
		public void LogEvent(object sender, LogEventArgs eventArgs)
		{
			if (Chainloader.IsBuiltInPluginLogSource(eventArgs.Source != null ? eventArgs.Source.SourceName : null))
				return;

			if (!WriteFromUnityLog && eventArgs.Source is UnityLogSource)
				return;
				
			if ((eventArgs.Level & DisplayedLogLevel) == 0)
				return;

			string level = GetLevelName(eventArgs.Level);
			string source = eventArgs.Source != null ? eventArgs.Source.SourceName : "Unknown";
			string message = eventArgs.Data != null ? eventArgs.Data.ToString() : "null";
			string[] lines = message.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			foreach (string line in lines)
				LogWriter.WriteLine($"[{level}]: [{source}] - {line}");
		}

		private static string GetLevelName(LogLevel level)
		{
			if ((level & LogLevel.Fatal) != 0) return "FATAL";
			if ((level & LogLevel.Error) != 0) return "ERROR";
			if ((level & LogLevel.Warning) != 0) return "WARN";
			if ((level & LogLevel.Message) != 0) return "MESSAGE";
			if ((level & LogLevel.Info) != 0) return "INFO";
			if ((level & LogLevel.Debug) != 0) return "DEBUG";
			return level.ToString().ToUpperInvariant();
		}

		/// <inheritdoc />
		public void Dispose()
		{
			FlushTimer?.Dispose();
			LogWriter?.Flush();
			LogWriter?.Dispose();
		}

		/// <summary>
		/// Disposes of Disk logger
		/// </summary>
		~DiskLogListener()
		{
			Dispose();
		}
	}
}
