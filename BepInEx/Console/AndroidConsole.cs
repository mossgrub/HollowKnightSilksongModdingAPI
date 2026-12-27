using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx.Logging;

namespace BepInEx
{
	public static class AndroidConsole
	{
		public const string Tag = "ModdingAPI";

		private const int MaxEntryLength = 3500;

		private static readonly LogcatTextWriter standardOutWriter = new LogcatTextWriter(LogLevel.Info);
		private static readonly LogcatTextWriter standardErrorWriter = new LogcatTextWriter(LogLevel.Error);

		public static TextWriter StandardOutWriter => standardOutWriter;

		public static TextWriter StandardErrorWriter => standardErrorWriter;

		public static void Log(LogLevel level, string message)
		{
			int priority = GetPriority(level);

			if (string.IsNullOrEmpty(message))
			{
				__android_log_write(priority, Tag, string.Empty);
				return;
			}

			string[] lines = message.Split('\n');
			for (int i = 0; i < lines.Length; i++)
			{
				string line = lines[i].TrimEnd('\r');

				if (i == lines.Length - 1 && line.Length == 0)
					break;

				for (int offset = 0; offset < line.Length; offset += MaxEntryLength)
					__android_log_write(priority, Tag,
					                    line.Substring(offset, Math.Min(MaxEntryLength, line.Length - offset)));
			}
		}

		private static int GetPriority(LogLevel level)
		{
			switch (level.GetHighestLevel())
			{
				case LogLevel.Fatal:
				case LogLevel.Error:
					return ANDROID_LOG_ERROR;
				case LogLevel.Warning:
					return ANDROID_LOG_WARN;
				case LogLevel.Message:
				case LogLevel.Info:
					return ANDROID_LOG_INFO;
				case LogLevel.Debug:
					return ANDROID_LOG_DEBUG;
				default:
					return ANDROID_LOG_VERBOSE;
			}
		}

		private const int ANDROID_LOG_VERBOSE = 2;
		private const int ANDROID_LOG_DEBUG = 3;
		private const int ANDROID_LOG_INFO = 4;
		private const int ANDROID_LOG_WARN = 5;
		private const int ANDROID_LOG_ERROR = 6;

		[DllImport("liblog.so", EntryPoint = "__android_log_write")]
		private static extern int __android_log_write(int priority, string tag, string text);
	}

	internal sealed class LogcatTextWriter : TextWriter
	{
		private readonly LogLevel level;
		private readonly StringBuilder buffer = new StringBuilder();
		private readonly object gate = new object();

		public LogcatTextWriter(LogLevel level)
		{
			this.level = level;
		}

		public override Encoding Encoding => Utility.UTF8NoBom;

		public override void Write(char value)
		{
			lock (gate)
			{
				if (value == '\n')
					FlushBuffer();
				else if (value != '\r')
					buffer.Append(value);
			}
		}

		public override void Write(string value)
		{
			if (value == null)
				return;

			lock (gate)
			{
				for (int i = 0; i < value.Length; i++)
				{
					char c = value[i];
					if (c == '\n')
						FlushBuffer();
					else if (c != '\r')
						buffer.Append(c);
				}
			}
		}

		public override void Flush()
		{
			lock (gate)
				FlushBuffer();
		}

		public override void Close()
		{
			Flush();
		}

		private void FlushBuffer()
		{
			if (buffer.Length == 0)
				return;

			string text = buffer.ToString();
			buffer.Length = 0;
			AndroidConsole.Log(level, text);
		}
	}
}
