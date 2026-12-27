using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using UnityEngine;

namespace BepInEx.Logging
{
	/// <summary>
	/// Displays recent Mod.log entries in a non-interactive on-screen overlay.
	/// </summary>
	internal sealed class InGameLogListener : MonoBehaviour, ILogListener
	{
		private const int MaxMessageCount = 25;

		private const int MaxMessageLength = 120;

		private readonly object _messagesLock = new object();

		private readonly List<string> _messages = new List<string>(MaxMessageCount);

		private LogLevel _displayedLogLevel = LogLevel.All;

		private bool _writeUnityLog;

		private GUIStyle _textStyle;

		private bool _disposed;

		/// <summary>
		/// Loads the current log tail and configures which new events should be displayed.
		/// </summary>
		public void Initialize(string logPath, LogLevel displayedLogLevel, bool writeUnityLog)
		{
			_displayedLogLevel = displayedLogLevel;
			_writeUnityLog = writeUnityLog;

			if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
				return;

			try
			{
				using (var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
				using (var reader = new StreamReader(stream))
				{
					string line;
					while ((line = reader.ReadLine()) != null)
						AddMessage(line);
				}
			}
			catch (Exception ex)
			{
				AddMessage("Could not read Mod.log: " + ex.Message);
			}
		}

		/// <inheritdoc />
		public void LogEvent(object sender, LogEventArgs eventArgs)
		{
			if (_disposed || eventArgs == null)
				return;

			if ((eventArgs.Level & _displayedLogLevel) == 0)
				return;

			if (!_writeUnityLog && eventArgs.Source is UnityLogSource)
				return;

			string sourceName = eventArgs.Source != null ? eventArgs.Source.SourceName : "Unknown";
			string message = eventArgs.Data != null ? eventArgs.Data.ToString() : "null";
			string color = GetLevelColor(eventArgs.Level);
			string[] lines = message.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

			for (int i = 0; i < lines.Length; i++)
			{
				string prefix = i == 0
					? "<color=" + color + ">[" + GetLevelName(eventArgs.Level) + "]</color>: [" + sourceName + "] - "
					: "    ";
				AddMessage(prefix + lines[i]);
			}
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

		private static string GetLevelColor(LogLevel level)
		{
			if ((level & (LogLevel.Fatal | LogLevel.Error)) != 0) return "#FF6666";
			if ((level & LogLevel.Warning) != 0) return "#FFD966";
			if ((level & LogLevel.Message) != 0) return "#8FE3FF";
			if ((level & LogLevel.Debug) != 0) return "#AAAAAA";
			return "#FFFFFF";
		}

		private void AddMessage(string message)
		{
			if (message == null) message = string.Empty;

			lock (_messagesLock)
			{
				if (message.Length == 0)
				{
					_messages.Add(string.Empty);
				}
				else
				{
					for (int offset = 0; offset < message.Length; offset += MaxMessageLength)
					{
						int length = Math.Min(MaxMessageLength, message.Length - offset);
						_messages.Add(message.Substring(offset, length));
					}
				}

				while (_messages.Count > MaxMessageCount)
					_messages.RemoveAt(0);
			}
		}

		private void OnGUI()
		{
			if (_disposed)
				return;

			string content;
			lock (_messagesLock)
			{
				if (_messages.Count == 0)
					return;
				content = string.Join("\n", _messages.ToArray());
			}

			float scale = Mathf.Clamp(Screen.height / 1080f, 0.7f, 1.25f);
			float width = Mathf.Min(Screen.width - 24f, 720f * scale);
			float height = Mathf.Min(Screen.height * 0.42f, 350f * scale);
			if (width <= 0f || height <= 0f)
				return;

			Rect panel = new Rect(12f, Screen.height - height - 12f, width, height);
			Color previousColor = GUI.color;
			GUI.color = new Color(0f, 0f, 0f, 0.72f);
			GUI.Box(panel, GUIContent.none);
			GUI.color = previousColor;

			if (_textStyle == null)
			{
				_textStyle = new GUIStyle(GUI.skin.label);
				_textStyle.richText = true;
				_textStyle.wordWrap = true;
				_textStyle.alignment = TextAnchor.LowerLeft;
				_textStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * scale));
				_textStyle.normal.textColor = Color.white;
				_textStyle.padding = new RectOffset(0, 0, 0, 0);
			}
			else
			{
				_textStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * scale));
			}

			GUI.BeginGroup(panel);
			GUI.Label(new Rect(8f, 6f, panel.width - 16f, panel.height - 12f), content, _textStyle);
			GUI.EndGroup();
		}

		/// <inheritdoc />
		public void Dispose()
		{
			_disposed = true;
			lock (_messagesLock)
				_messages.Clear();
			if (this != null)
				Destroy(gameObject);
		}
	}
}
