using System;
using BepInEx.Configuration;
using BepInEx.Bootstrap;

namespace BepInEx.Logging
{
	/// <summary>
	/// Logs entries using Unity specific outputs.
	/// </summary>
	public class ConsoleLogListener : ILogListener
	{
		internal bool WriteUnityLogs { get; set; } = true;
		
		/// <inheritdoc />
		public void LogEvent(object sender, LogEventArgs eventArgs)
		{
			if (Chainloader.IsBuiltInPluginLogSource(eventArgs.Source != null ? eventArgs.Source.SourceName : null))
				return;

			if (!WriteUnityLogs && sender is UnityLogSource)
				return;
				
			if ((eventArgs.Level & ConfigConsoleDisplayedLevel.Value) == 0)
				return;
			
			AndroidConsole.Log(eventArgs.Level, eventArgs.ToString());
		}

		/// <inheritdoc />
		public void Dispose() { }

		private static readonly ConfigEntry<LogLevel> ConfigConsoleDisplayedLevel = ConfigFile.CoreConfig.Bind(
			"Logging.Console","LogLevels",
			LogLevel.Fatal | LogLevel.Error | LogLevel.Message | LogLevel.Info | LogLevel.Warning,
			"Which log levels to show in the console output.");
	}
}
