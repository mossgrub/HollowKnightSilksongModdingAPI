using System;
using System.IO;
using UnityEngine;

namespace BepInEx.Logging
{
	public static class EngineInfoCache
	{
		private const string CacheFileName = "engineinfo.txt";

		private const string PendingToken = "(Pending cache)";

		public static void Write()
		{
			string processor = SystemInfo.processorType ?? string.Empty;
			string normalized = processor.ToLowerInvariant();
			string arch;
			if (normalized.Contains("aarch64") || normalized.Contains("armv8") || normalized.Contains("arm64"))
				arch = "ARMv8-A";
			else if (normalized.Contains("armv7"))
				arch = "ARMv7-A";
			else
				arch = processor.Length > 0 ? processor : "Unknown";

			string os = "Android";

			string[] lines =
			{
				Application.productName,
				Application.unityVersion,
				os,
				arch,
				Environment.Is64BitProcess ? "64-bit Process" : "32-bit Process",
			};

			Directory.CreateDirectory(Paths.CachePath);
			File.WriteAllLines(Path.Combine(Paths.CachePath, CacheFileName), lines);
		}

		public static string Get(int index)
		{
			try
			{
				string path = Path.Combine(Paths.CachePath, CacheFileName);
				if (!File.Exists(path))
					return PendingToken;

				string[] lines = File.ReadAllLines(path);
				if (index >= lines.Length || string.IsNullOrWhiteSpace(lines[index]))
					return PendingToken;

				return lines[index];
			}
			catch (Exception)
			{
				return PendingToken;
			}
		}
	}
}
