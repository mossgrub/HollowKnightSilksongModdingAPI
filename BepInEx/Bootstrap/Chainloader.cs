using BepInEx.Configuration;
using BepInEx.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;
using Logger = BepInEx.Logging.Logger;

namespace BepInEx.Bootstrap
{
	/// <summary>
	/// The manager and loader for all plugins, and the entry point for the Modding API plugin system.
	/// </summary>
	public static class Chainloader
	{

		/// <summary>
		/// The type of plugin failures.
		/// </summary>
		public enum PluginFailureReason
		{
			Duplicate,
			Incompatible,
			Dependency,
			Initialize
		}

		public sealed class PluginLoadFailure
		{
			public string GUID { get; private set; }

			public string Name { get; private set; }

			public string Version { get; private set; }

			public string Location { get; private set; }

			public PluginFailureReason Reason { get; private set; }

			public PluginLoadFailure(string guid, string name, string version, string location, PluginFailureReason reason)
			{
				GUID = guid;
				Name = name;
				Version = version;
				Location = location;
				Reason = reason;
			}
		}

		/// <summary>
		/// The loaded and initialized list of plugins.
		/// </summary>
		public static Dictionary<string, PluginInfo> PluginInfos { get; } = new Dictionary<string, PluginInfo>();

		public static bool IsLoaded => _loaded;

		public static List<string> FailedPluginNames { get; } = new List<string>();

		public static List<PluginLoadFailure> FailedPlugins { get; } = new List<PluginLoadFailure>();

		public static bool VanillaModeActive { get; private set; }

		private static readonly List<BaseUnityPlugin> _plugins = new List<BaseUnityPlugin>();

		public const string DebugModGuid = "io.github.hk-speedrunning.debugmod";
		private const string ModListGuid = "org.silksong-modding.modlist";

		// DebugMod 1.2.4 uses ModList for disclosure only. ModVersionDraw keeps
		// its label visible even when the full list is disabled.
		private static bool UsesIntegratedList(PluginInfo plugin, BepInDependency dependency)
		{
			Version version = plugin.Metadata.Version;
			Version minimum = dependency.MinimumVersion;
			return plugin.Metadata.GUID == DebugModGuid && version != null && version.Major == 1 && version.Minor == 2 && version.Build == 4 && version.Revision <= 0 && dependency.DependencyGUID == ModListGuid && minimum != null && minimum.Major == 0 && minimum.Minor == 2 && minimum.Build == 0 && minimum.Revision <= 0 && (dependency.Flags & BepInDependency.DependencyFlags.HardDependency) != 0;
		}

		private static readonly HashSet<string> BuiltInPluginGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"org.silksong-modding.modmenu",
			"org.silksong-modding.unityhelper"
		};

		private static readonly HashSet<string> BuiltInPluginLogSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"ModMenu",
			"UnityHelper"
		};

		public static bool IsBuiltInPlugin(string guid)
		{
			return !string.IsNullOrEmpty(guid) && BuiltInPluginGuids.Contains(guid);
		}

		public static bool IsBuiltInPluginLogSource(string sourceName)
		{
			return !string.IsNullOrEmpty(sourceName) && BuiltInPluginLogSources.Contains(sourceName);
		}

		// In some rare cases calling Application.unityVersion seems to cause MissingMethodException
		// if a preloader patch applies Harmony patch to Chainloader.Initialize.
		// The issue could be related to BepInEx being compiled against Unity 5.6 version of UnityEngine.dll,
		// but the issue is apparently present with both official Harmony and HarmonyX
		// We specifically prevent inlining to prevent early resolving
		// TODO: Figure out better version obtaining mechanism (e.g. from globalmanagers)
		private static string UnityVersion
		{
			[MethodImpl(MethodImplOptions.NoInlining)]
			get => Application.unityVersion;
		}

		// Check above for NoInlining reasoning
		private static bool IsHeadless
		{
			get
			{
				var prop = AccessTools.PropertyGetter(typeof(Application), "isBatchMode");
				if (prop != null)
					return (bool)prop.Invoke(null, null);
				// Some Unity builds may miss this property, see 
				// https://docs.unity3d.com/2022.3/Documentation/ScriptReference/SystemInfo-graphicsDeviceID.html
				var prop2 = AccessTools.PropertyGetter(typeof(SystemInfo), "graphicsDeviceID");
				if (prop2 != null)
					return ((int)prop2.Invoke(null, null)) == 0;

				return false;
			}
		}

		// Check above for NoInlining reasoning
		private static bool? isEditor;
		internal static bool IsEditor
		{
			[MethodImpl(MethodImplOptions.NoInlining)]
			get => isEditor ?? (isEditor = Application.isEditor) ?? false;
		}

		/// <summary>
		/// List of all <see cref="BepInPlugin"/> loaded via the chainloader.
		/// </summary>
		[Obsolete("Use PluginInfos instead")]
		public static List<BaseUnityPlugin> Plugins
		{
			get
			{
				lock (_plugins)
				{
					_plugins.RemoveAll(x => x == null);
					return _plugins.ToList();
				}
			}
		}

		/// <summary>
		/// Collection of error chainloader messages that occured during plugin loading.
		/// Contains information about what certain plugins were not loaded.
		/// </summary>
		public static List<string> DependencyErrors { get; } = new List<string>();

		/// <summary>
		/// The GameObject that all plugins are attached to as components.
		/// </summary>
		public static GameObject ManagerObject { get; private set; }

		private static bool _loaded = false;
		private static bool _initialized = false;

		/// <summary>
		/// Prepares the unified Mod.log file before bootstrap and preloader diagnostics are written.
		/// </summary>
		public static void PrepareLogFile()
		{
			if (string.IsNullOrEmpty(Paths.LogPath)) throw new InvalidOperationException("Path has not been initialized.");
			string directory = Path.GetDirectoryName(Paths.LogPath);
			if (string.IsNullOrEmpty(directory)) throw new InvalidOperationException("Invalid Mod.log directory.");
			Directory.CreateDirectory(directory);
			bool appendLog = ConfigDiskAppend.Value;
			string previousLogPath = Path.Combine(directory, "Mod-prev.log");
			if (File.Exists(Paths.LogPath))
			{
				if (File.Exists(previousLogPath)) File.Delete(previousLogPath);
				if (appendLog)
				{
					File.Copy(Paths.LogPath, previousLogPath);
				}
				else
				{
					File.Move(Paths.LogPath, previousLogPath);
				}
			}
			FileMode mode = appendLog ? FileMode.Append : FileMode.Create;
			using (new FileStream(Paths.LogPath, mode, FileAccess.Write, FileShare.ReadWrite))
			{
			}
		}

		/// <summary>
		/// Initializes the Modding API to be able to start the chainloader.
		/// </summary>
		public static void Initialize(string gameExePath, bool startConsole = true, ICollection<LogEventArgs> preloaderLogEvents = null)
		{
			if (_initialized)
				return;

			ThreadingHelper.Initialize();

			// Start logging
			if (ConsoleManager.ConsoleEnabled && startConsole)
			{
				ConsoleManager.CreateConsole();
				Logger.Listeners.Add(new ConsoleLogListener());
			}

			Logger.InitializeInternalLoggers();

			if (ConfigDiskLogging.Value)
				// PrepareLogFile already applied the AppendLog setting before bootstrap diagnostics.
				Logger.Listeners.Add(new DiskLogListener(Paths.LogPath, ConfigDiskConsoleDisplayedLevel.Value, true, ConfigDiskWriteUnityLog.Value));

			if (ConfigInGameLog.Value)
			{
				var inGameLogObject = new GameObject("ModdingAPI_InGameLog");
				UnityEngine.Object.DontDestroyOnLoad(inGameLogObject);
				var inGameLog = inGameLogObject.AddComponent<InGameLogListener>();
				inGameLog.Initialize(Paths.LogPath, ConfigDiskConsoleDisplayedLevel.Value, ConfigDiskWriteUnityLog.Value);
				Logger.Listeners.Add(inGameLog);
			}

			if (!TraceLogSource.IsListening)
				Logger.Sources.Add(TraceLogSource.CreateSource());

			ReplayPreloaderLogs(preloaderLogEvents);

			// Add Unity log source only after replaying to prevent duplication in console
			if (ConfigUnityLogging.Value)
				Logger.Sources.Add(new UnityLogSource());

			if (IsHeadless)
			{
				if (Logger.Listeners.FirstOrDefault(l => l is ConsoleLogListener) is ConsoleLogListener consoleLogListener)
					consoleLogListener.WriteUnityLogs = false;
			}

			Logger.LogMessage("Modding API ready");

			_initialized = true;
		}

		private static void ReplayPreloaderLogs(ICollection<LogEventArgs> preloaderLogEvents)
		{
			if (preloaderLogEvents == null)
				return;

			// Temporarily disable the console log listener (if there is one from preloader) as we replay the preloader logs
			var logListener = Logger.Listeners.FirstOrDefault(logger => logger is ConsoleLogListener);

			if (logListener != null)
				Logger.Listeners.Remove(logListener);

			// Write preloader log events if there are any, including the original log source name
			var preloaderLogSource = Logger.CreateLogSource("Preloader");

			foreach (var preloaderLogEvent in preloaderLogEvents)
				Logger.InternalLogEvent(preloaderLogSource, preloaderLogEvent);

			Logger.Sources.Remove(preloaderLogSource);

			if (logListener != null)
				Logger.Listeners.Add(logListener);
		}

		private static Regex allowedGuidRegex { get; } = new Regex(@"^[a-zA-Z0-9\._\-]+$");

		/// <summary>
		/// Analyzes the given type definition and attempts to convert it to a valid <see cref="PluginInfo"/>
		/// </summary>
		/// <param name="type">Type definition to analyze.</param>
		/// <returns>If the type represent a valid plugin, returns a <see cref="PluginInfo"/> instance. Otherwise, return null.</returns>
		public static PluginInfo ToPluginInfo(TypeDefinition type)
		{
			if (type.IsInterface || type.IsAbstract)
				return null;

			try
			{
				if (!type.IsSubtypeOf(typeof(BaseUnityPlugin)))
					return null;
			}
			catch (AssemblyResolutionException)
			{
				// Can happen if this type inherits a type from an assembly that can't be found. Safe to assume it's not a plugin.
				return null;
			}

			var metadata = BepInPlugin.FromCecilType(type);

			// Perform checks that will prevent the plugin from being loaded in ALL cases
			if (metadata == null)
			{
				Logger.LogWarning($"Skipping over type [{type.FullName}] as no metadata attribute is specified");
				return null;
			}

			if (string.IsNullOrEmpty(metadata.GUID) || !allowedGuidRegex.IsMatch(metadata.GUID))
			{
				Logger.LogWarning($"Skipping type [{type.FullName}] because its GUID [{metadata.GUID}] is of an illegal format.");
				return null;
			}

			if (metadata.Version == null)
			{
				Logger.LogWarning($"Skipping type [{type.FullName}] because its version is invalid.");
				return null;
			}

			if (metadata.Name == null)
			{
				Logger.LogWarning($"Skipping type [{type.FullName}] because its name is null.");
				return null;
			}

			var filters = BepInProcess.FromCecilType(type);
			var dependencies = BepInDependency.FromCecilType(type);
			var incompatibilities = BepInIncompatibility.FromCecilType(type);

			var bepinVersion = type.Module.AssemblyReferences.FirstOrDefault(reference => reference.Name == "BepInEx")?.Version ?? new Version();

			return new PluginInfo
			{
				Metadata = metadata,
				Processes = filters,
				Dependencies = dependencies,
				Incompatibilities = incompatibilities,
				TypeName = type.FullName,
				TargettedBepInExVersion = bepinVersion
			};
		}

		private static readonly string CurrentAssemblyName = Assembly.GetExecutingAssembly().GetName().Name;

		private static bool HasBepinPlugins(AssemblyDefinition ass)
		{
			if (ass.MainModule.AssemblyReferences.All(r => r.Name != CurrentAssemblyName))
				return false;
			if (ass.MainModule.GetTypeReferences().All(r => r.FullName != typeof(BepInPlugin).FullName))
				return false;

			return true;
		}

		/// <summary>
		/// The entrypoint for the BepInEx plugin system.
		/// </summary>
		public static void Start()
		{
			if (_loaded)
				return;

			if (!_initialized)
				throw new InvalidOperationException("The Modding API has not been initialized. Please call Chainloader.Initialize before starting the chainloader.");

			VanillaModeActive = false;

			FailedPluginNames.Clear();
			FailedPlugins.Clear();
			DependencyErrors.Clear();

			if (!Directory.Exists(Paths.PluginPath))
				Directory.CreateDirectory(Paths.PluginPath);

			if (!Directory.Exists(Paths.PatcherPluginPath))
				Directory.CreateDirectory(Paths.PatcherPluginPath);

			try
			{
				if (ConsoleManager.ConsoleActive)
					ConsoleManager.SetConsoleTitle($"{Application.productName} - Modding API");

				try
				{
					EngineInfoCache.Write();
				}
				catch (Exception ex)
				{
					Logger.LogWarning($"Failed to write the engine-info cache for the preloader. The preloader's header lines will show (Pending cache) on the next boot. Error message: {ex.Message}");
				}

				ManagerObject = new GameObject("BepInEx_Manager");

				UnityEngine.Object.DontDestroyOnLoad(ManagerObject);

				var corePlugins = TypeLoader.FindPluginTypes(Paths.BepInExAssemblyDirectory, ToPluginInfo, HasBepinPlugins, "core_chainloader");
				var externalPlugins = TypeLoader.FindPluginTypes(Paths.PluginPath, ToPluginInfo, HasBepinPlugins, "chainloader");
				var pluginInfos = new List<PluginInfo>();

				foreach (var source in new[] { corePlugins, externalPlugins })
				{
					foreach (var keyValuePair in source)
					{
						foreach (var pluginInfo in keyValuePair.Value)
						{
							pluginInfo.Location = keyValuePair.Key;
							pluginInfos.Add(pluginInfo);
						}
					}
				}

				#if UNITY_ANDROID && !UNITY_EDITOR
				bool hasModList = pluginInfos.Any(p => string.Equals(p.Metadata.GUID, ModListGuid, StringComparison.OrdinalIgnoreCase));
				#endif
				var loadedAssemblies = new Dictionary<string, Assembly>();
				int externalPluginCount = pluginInfos.Count(plugin => !IsBuiltInPlugin(plugin.Metadata.GUID));
				Logger.LogInfo($"{externalPluginCount} plugin{(externalPluginCount == 1 ? "" : "s")} to load");

				// We use a sorted dictionary to ensure consistent load order
				var dependencyDict = new SortedDictionary<string, IEnumerable<string>>(StringComparer.InvariantCultureIgnoreCase);
				var pluginsByGUID = new Dictionary<string, PluginInfo>();

				foreach (var pluginInfoGroup in pluginInfos.GroupBy(info => info.Metadata.GUID))
				{
					PluginInfo loadedVersion = null;
					foreach (var pluginInfo in pluginInfoGroup.OrderByDescending(x => x.Metadata.Version))
					{
						if (loadedVersion != null)
						{
							RegisterFailedPlugin(pluginInfo, PluginFailureReason.Duplicate);

							Logger.LogWarning($"Skipping [{pluginInfo}] because a newer version exists ({loadedVersion})");
							continue;
						}

						// Perform checks that will prevent loading plugins in this run
						bool invalidProcessName = false;

						if (invalidProcessName)
						{
							Logger.LogWarning($"Skipping [{pluginInfo}] because of process filters ({string.Join(", ", pluginInfo.Processes.Select(p => p.ProcessName).ToArray())})");
							continue;
						}

						loadedVersion = pluginInfo;
						dependencyDict[pluginInfo.Metadata.GUID] = pluginInfo.Dependencies.Select(d => d.DependencyGUID);
						pluginsByGUID[pluginInfo.Metadata.GUID] = pluginInfo;
					}
				}

				foreach (var pluginInfo in pluginsByGUID.Values.ToList())
				{
					if (pluginInfo.Incompatibilities.Any(incompatibility => pluginsByGUID.ContainsKey(incompatibility.IncompatibilityGUID)))
					{
						RegisterFailedPlugin(pluginInfo, PluginFailureReason.Incompatible);
						pluginsByGUID.Remove(pluginInfo.Metadata.GUID);
						dependencyDict.Remove(pluginInfo.Metadata.GUID);

						var incompatiblePlugins = pluginInfo.Incompatibilities.Select(x => x.IncompatibilityGUID).Where(x => pluginsByGUID.ContainsKey(x)).ToArray();
						string message = $@"Could not load [{pluginInfo}] because it is incompatible with: {string.Join(", ", incompatiblePlugins)}";
						DependencyErrors.Add(message);
						Logger.LogError(message);
					}
				}

				var emptyDependencies = new string[0];

				// Sort plugins by their dependencies.
				// Give missing dependencies no dependencies of its own, which will cause missing plugins to be first in the resulting list.
				var sortedPlugins = Utility.TopologicalSort(dependencyDict.Keys, x => dependencyDict.TryGetValue(x, out var deps) ? deps : emptyDependencies).ToList();

				var invalidPlugins = new HashSet<string>();
				var processedPlugins = new Dictionary<string, Version>();

				foreach (var pluginGUID in sortedPlugins)
				{
					// If the plugin is missing, don't process it
					if (!pluginsByGUID.TryGetValue(pluginGUID, out var pluginInfo))
						continue;

					var dependsOnInvalidPlugin = false;
					var missingDependencies = new List<BepInDependency>();
					foreach (var dependency in pluginInfo.Dependencies)
					{
						bool IsHardDependency(BepInDependency dep) => (dep.Flags & BepInDependency.DependencyFlags.HardDependency) != 0;

						#if UNITY_ANDROID && !UNITY_EDITOR
						if (!hasModList && UsesIntegratedList(pluginInfo, dependency))
						{
							Logger.LogInfo("[ModList] DebugMod 1.2.4 uses the integrated display.");
							continue;
						}
#endif
						// If the dependency wasn't already processed, it's missing altogether
						bool dependencyExists = processedPlugins.TryGetValue(dependency.DependencyGUID, out var pluginVersion);
						if (!dependencyExists || pluginVersion < dependency.MinimumVersion)
						{
							// If the dependency is hard, collect it into a list to show
							if (IsHardDependency(dependency))
								missingDependencies.Add(dependency);
							continue;
						}

						// If the dependency is invalid (e.g. has missing dependencies) and hard, report that to the user
						if (invalidPlugins.Contains(dependency.DependencyGUID) && IsHardDependency(dependency))
						{
							dependsOnInvalidPlugin = true;
							break;
						}
					}

					processedPlugins.Add(pluginGUID, pluginInfo.Metadata.Version);

					if (dependsOnInvalidPlugin)
					{
						string message = $"Skipping [{pluginInfo}] because it has a dependency that was not loaded. See previous errors for details.";
						DependencyErrors.Add(message);
						RegisterFailedPlugin(pluginInfo, PluginFailureReason.Dependency);
						Logger.LogWarning(message);
						continue;
					}

					if (missingDependencies.Count != 0)
					{
						bool IsEmptyVersion(Version v) => v.Major == 0 && v.Minor == 0 && v.Build <= 0 && v.Revision <= 0;

						string message = $@"Could not load [{pluginInfo}] because it has missing dependencies: {string.Join(", ", missingDependencies.Select(s => IsEmptyVersion(s.MinimumVersion) ? s.DependencyGUID : $"{s.DependencyGUID} (v{s.MinimumVersion} or newer)").ToArray())}";
						DependencyErrors.Add(message);
						RegisterFailedPlugin(pluginInfo, PluginFailureReason.Dependency);
						Logger.LogError(message);

						invalidPlugins.Add(pluginGUID);
						continue;
					}

					try
					{
						if (!IsBuiltInPlugin(pluginInfo.Metadata.GUID))
						{
							Logger.LogInfo($"Loading [{pluginInfo}]");
						}

						if (!loadedAssemblies.TryGetValue(pluginInfo.Location, out var ass))
							loadedAssemblies[pluginInfo.Location] = ass = Assembly.LoadFile(pluginInfo.Location);

						PluginInfos[pluginGUID] = pluginInfo;
						pluginInfo.Instance = (BaseUnityPlugin)ManagerObject.AddComponent(ass.GetType(pluginInfo.TypeName));

						_plugins.Add(pluginInfo.Instance);
					}
					catch (Exception ex)
					{
						RegisterFailedPlugin(pluginInfo, PluginFailureReason.Initialize);
						Debug.LogException(ex);

						invalidPlugins.Add(pluginGUID);
						PluginInfos.Remove(pluginGUID);

						Logger.LogError($"Error loading [{pluginInfo}] : {ex.Message}");
						if (ex is ReflectionTypeLoadException re)
							Logger.LogDebug(TypeLoader.TypeLoadExceptionToString(re));
						else
							Logger.LogDebug(ex);
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					ConsoleManager.CreateConsole();
				}
				catch { }

				Logger.LogFatal("Error occurred starting the game");
				Logger.LogFatal(ex.ToString());
			}

			Logger.LogMessage("Chainloader startup complete");

			_loaded = true;
		}

		public static void SkipPluginLoadingForVanillaMode()
		{
			if (_loaded) return;
			FailedPluginNames.Clear();
			FailedPlugins.Clear();
			PluginInfos.Clear();
			DependencyErrors.Clear();
			VanillaModeActive = true;
			Logger.LogMessage("Game Vanilla Mode enabled!");
			_loaded = true;
		}

		private static void RegisterFailedPlugin(PluginInfo pluginInfo, PluginFailureReason reason)
		{
			if (pluginInfo?.Metadata == null) return;
			string name = pluginInfo.Metadata.Name;
			if (string.IsNullOrEmpty(name)) name = pluginInfo.Metadata.GUID;
			string version = pluginInfo.Metadata.Version?.ToString() ?? "Unknown";
			string location = pluginInfo.Location ?? "";
			bool alreadyRegistered = FailedPlugins.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Version, version, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Location, location, StringComparison.OrdinalIgnoreCase) && x.Reason == reason);
			if (!alreadyRegistered)
			{
				FailedPlugins.Add(new PluginLoadFailure(pluginInfo.Metadata.GUID, name, version, location, reason));
			}
			if (!FailedPluginNames.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
			{
				FailedPluginNames.Add(name);
			}
		}

		#region Config

		private static readonly ConfigEntry<bool> ConfigUnityLogging = ConfigFile.CoreConfig.Bind(
			"Logging", "UnityLogListening",
			true,
			"Enables forwarding Unity log messages into the Modding API logging system.");

		private static readonly ConfigEntry<bool> ConfigInGameLog = ConfigFile.CoreConfig.Bind(
			"Logging", "InGameLog",
			false,
			"Displays recent Mod.log entries in an on-screen log overlay while playing. Requires a game restart to apply.");

		private static readonly ConfigEntry<bool> ConfigDiskWriteUnityLog = ConfigFile.CoreConfig.Bind(
			"Logging.Disk", "WriteUnityLog",
			false,
			"Includes Unity log messages in Mod.log.");

		private static readonly ConfigEntry<bool> ConfigDiskAppend = ConfigFile.CoreConfig.Bind(
			"Logging.Disk", "AppendLog",
			false,
			"Appends to the existing Mod.log from previous game sessions instead of clearing it at startup.");

		private static readonly ConfigEntry<bool> ConfigDiskLogging = ConfigFile.CoreConfig.Bind(
			"Logging.Disk", "Enabled",
			true,
			"Enables writing log messages to Mod.log.");

		private static readonly ConfigEntry<LogLevel> ConfigDiskConsoleDisplayedLevel = ConfigFile.CoreConfig.Bind(
			"Logging.Disk", "LogLevels",
			LogLevel.Fatal | LogLevel.Error | LogLevel.Message | LogLevel.Info | LogLevel.Warning,
			"Which log levels are saved to Mod.log.");
		#endregion
	}
}
