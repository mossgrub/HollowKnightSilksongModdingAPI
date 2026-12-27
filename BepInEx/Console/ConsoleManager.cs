using System;
using System.IO;
using BepInEx.Configuration;

namespace BepInEx
{
	internal static class ConsoleManager
	{
		/// <summary>
		/// True if an external console has been started, false otherwise.
		/// </summary>
		public static bool ConsoleActive => true;

		/// <summary>
		/// The stream that writes to the standard out stream of the process. Should never be null.
		/// </summary>
		public static TextWriter StandardOutStream => AndroidConsole.StandardOutWriter;

		/// <summary>
		/// The stream that writes to an external console. Null if no such console exists
		/// </summary>
		public static TextWriter ConsoleStream => AndroidConsole.StandardOutWriter;

		public static string ConsoleTitle { get; private set; } = string.Empty;

		public static bool ConsoleEnabled => ConfigConsoleEnabled.Value;

		public static void Initialize(bool alreadyActive) { }

		public static void CreateConsole() { }

		public static void DetachConsole() { }

		public static void SetConsoleTitle(string title)
		{
			ConsoleTitle = title;
		}

		public static void SetConsoleColor(ConsoleColor color) { }

		public static readonly ConfigEntry<bool> ConfigConsoleEnabled = ConfigFile.CoreConfig.Bind("Logging.Console", "Enabled", true, "Enables forwarding log messages to the Logcat.");
	}
}
