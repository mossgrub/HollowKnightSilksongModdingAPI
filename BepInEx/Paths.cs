using UnityEngine;
using System.IO;
using System.Linq;
using System.Reflection;

namespace BepInEx
{
	/// <summary>
	///     Paths used by BepInEx
	/// </summary>
	public static class Paths
	{
		public static void InitializeAndroidPaths(string physicalManagedPath)
		{
			string persistentPath = Application.persistentDataPath;
			if (string.IsNullOrEmpty(physicalManagedPath) || !Directory.Exists(physicalManagedPath))
			{
				throw new DirectoryNotFoundException("Extracted BepInEx assembly directory not found: " + physicalManagedPath);
			}
			string bepinexAssembly = Path.Combine(physicalManagedPath, "BepInEx.dll");
			if (!File.Exists(bepinexAssembly))
			{
				throw new FileNotFoundException("BepInEx.dll was not extracted.", bepinexAssembly);
			}
			if (string.IsNullOrEmpty(persistentPath)) throw new System.InvalidOperationException("Application.persistentDataPath is empty.");
			persistentPath = Path.GetFullPath(persistentPath);
			ExecutablePath = Application.dataPath;
			GameRootPath = persistentPath;
			ManagedPath = physicalManagedPath;
			BepInExRootPath = persistentPath;
			string settingsPath = Path.Combine(persistentPath, "Settings");
			ConfigPath = Path.Combine(settingsPath, "Mods");
			BepInExConfigPath = Path.Combine(settingsPath, "GlobalSettings.cfg");
			PluginPath = Path.Combine(persistentPath, "Mods");
			PatcherPluginPath = PluginPath;
			BepInExAssemblyDirectory = physicalManagedPath;
			BepInExAssemblyPath = bepinexAssembly;
			CachePath = Path.Combine(persistentPath, "Cache");
			LogPath = Path.Combine(persistentPath, "Logs", "Mod.log");
			DllSearchPaths = new[] { physicalManagedPath };
			Directory.CreateDirectory(settingsPath);
            Directory.CreateDirectory(ConfigPath);
            Directory.CreateDirectory(PluginPath);
            Directory.CreateDirectory(CachePath);
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
		}

		internal static void SetExecutablePath(string executablePath, string bepinRootPath = null, string managedPath = null, string[] dllSearchPath = null)
		{
			ExecutablePath = executablePath;
			GameRootPath = Path.GetDirectoryName(executablePath);
			ManagedPath = managedPath ?? Utility.CombinePaths(GameRootPath, "Managed");
			BepInExRootPath = bepinRootPath ?? Path.Combine(GameRootPath, "BepInEx");
			string settingsPath = Path.Combine(Application.persistentDataPath, "Settings");
			ConfigPath = Path.Combine(settingsPath, "Modded");
			BepInExConfigPath = Path.Combine(settingsPath, "BepInEx.cfg");
			Directory.CreateDirectory(settingsPath);
			Directory.CreateDirectory(ConfigPath);
			string persistentDataPath = Application.persistentDataPath;
			PluginPath = string.IsNullOrEmpty(persistentDataPath) ? Path.Combine(BepInExRootPath, "plugins") : Path.Combine(persistentDataPath, "Mods");
			Directory.CreateDirectory(PluginPath);
			PatcherPluginPath = Path.Combine(BepInExRootPath, "patchers");
			BepInExAssemblyDirectory = Path.Combine(BepInExRootPath, "core");
			BepInExAssemblyPath = Path.Combine(BepInExAssemblyDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.dll");
			CachePath = Path.Combine(BepInExRootPath, "cache");
			LogPath = Path.Combine(Application.persistentDataPath, "Logs", "Mod.log");
			DllSearchPaths = (dllSearchPath ?? new string[0]).Concat(new[] { ManagedPath }).Distinct().ToArray();
			Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
		}

		internal static void SetManagedPath(string managedPath)
		{
			if (managedPath == null)
				return;
			ManagedPath = managedPath;
		}

		internal static void SetPluginPath(string pluginPath)
		{
			PluginPath = Utility.CombinePaths(BepInExRootPath, pluginPath);
		}

		/// <summary>
		///		List of directories from where Mono will search assemblies before assembly resolving is invoked.
		/// </summary>
		public static string[] DllSearchPaths { get; private set; }

		/// <summary>
		///     The directory that the core BepInEx DLLs reside in.
		/// </summary>
		public static string BepInExAssemblyDirectory { get; private set; }

		/// <summary>
		///     The path to the core BepInEx DLL.
		/// </summary>
		public static string BepInExAssemblyPath { get; private set; }

		/// <summary>
		///     Legacy compatibility alias for the persistent data directory on Android.
		/// </summary>
		public static string BepInExRootPath { get; private set; }

		/// <summary>
		///		The path to the config directory.
		/// </summary>
		public static string ConfigPath { get; private set; }

		/// <summary>
		///		The path to the global Modding API configuration file.
		/// </summary>
		public static string BepInExConfigPath { get; private set; }

		/// <summary>
		///     The unified Modding API log file.
		/// </summary>
		public static string LogPath { get; private set; }

		/// <summary>
		///		The path to temporary cache files.
		/// </summary>
		public static string CachePath { get; private set; }

		/// <summary>
		///     The path to the shared Mods directory used for patchers.
		/// </summary>
		public static string PatcherPluginPath { get; private set; }

		/// <summary>
		///     The path to the shared Mods directory used for plugins and patchers.
		/// </summary>
		public static string PluginPath { get; private set; }

		/// <summary>
		///     The path of the currently executing program BepInEx is encapsulated in.
		/// </summary>
		public static string ExecutablePath { get; private set; }

		/// <summary>
		///     The directory that the currently executing process resides in.
		/// </summary>
		public static string GameRootPath { get; private set; }

		/// <summary>
		///     The path to the Managed folder of the currently running Unity game.
		/// </summary>
		public static string ManagedPath { get; private set; }
	}
}
