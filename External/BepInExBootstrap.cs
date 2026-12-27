using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using UnityEngine;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Preloader;

namespace Modding
{
	internal static class BepInExBootstrap
	{
		private static bool _started;

		private static bool _resolverInstalled;

		private static readonly object _resolveLock = new object();

		private static readonly object _diagnosticLock = new object();

		private static BepInEx.Logging.ManualLogSource _bootstrapLogger;

		private static bool _loggerInitialized;

		private static bool _logFilePrepared;

		private static readonly List<string> _pendingDiagnostics = new List<string>();

		private static readonly HashSet<string> _resolving = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		private static string DiagnosticPath => !string.IsNullOrEmpty(Paths.LogPath)
			? Paths.LogPath
			: Path.Combine(Application.persistentDataPath, "Logs", "Mod.log");

		private static readonly string[] CriticalAssemblies =
		{
			"Mono.Cecil.dll",
			"Mono.Cecil.Mdb.dll",
			"Mono.Cecil.Pdb.dll",
			"Mono.Cecil.Rocks.dll",
			"MonoMod.Utils.dll",
			"MonoMod.RuntimeDetour.dll",
			"0Harmony.dll"
		};

		private static readonly string[] RequiredAssemblies =
        {
            "BepInEx.dll",
            "BepInEx.Preloader.dll",
            "Mono.Cecil.dll",
            "0Harmony.dll",
            "HarmonyXInterop.dll",
            "MonoMod.Utils.dll",
            "MonoMod.RuntimeDetour.dll",
            "Silksong.ModMenu.dll",
            "UnityHelper.dll",
            "WavLib.dll",
            "com.github.MonoDetour.dll",
            "com.github.MonoDetour.Bindings.Reorg.dll",
            "com.github.MonoDetour.Reflection.dll"
        };

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Initialize()
		{
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_MONO

        if (_started) return;
        _started = true;
        try
        {
            string corePath = Path.Combine(Application.persistentDataPath, "Managed");
            ExtractManagedAssemblies(corePath);
            Paths.InitializeAndroidPaths(corePath);
            Chainloader.PrepareLogFile();
            FlushPendingDiagnostics();
			WriteDiagnostics("Modding API paths initialized.");
            WriteDiagnostics("Managed: " + Paths.BepInExAssemblyDirectory);
            WriteDiagnostics("Mods: " + Paths.PluginPath);
            InstallAssemblyResolver();
            LoadCriticalAssemblies();
			WriteDiagnostics("Critical assemblies initialized.");
            Exception runtimeFixException = RuntimeInitializer.Initialize();
            Chainloader.Initialize(null, false);
            _bootstrapLogger = BepInEx.Logging.Logger.CreateLogSource("Bootstrap");
            _loggerInitialized = true;
            if (runtimeFixException != null)
            {
                _bootstrapLogger.LogWarning("Failed to apply HarmonyInterop fixes.");
                _bootstrapLogger.LogError(runtimeFixException);
            }
            ChainloaderStartup.Schedule();
            WriteDiagnostics("Modding API bootstrap completed.");
        }
        catch (Exception ex)
        {
            WriteDiagnostics("Fatal bootstrap error:" + ex);
            Debug.LogException(ex);
        }

#endif
		}

		private static void InstallAssemblyResolver()
		{
			if (_resolverInstalled) return;
			AppDomain.CurrentDomain.AssemblyResolve -= ResolveAndroidAssembly;
			AppDomain.CurrentDomain.AssemblyResolve += ResolveAndroidAssembly;
			_resolverInstalled = true;
			WriteDiagnostics("AssemblyResolve handler installed.");
		}

		private static Assembly ResolveAndroidAssembly(object sender, ResolveEventArgs args)
		{
			if (!Utility.TryParseAssemblyName(args.Name, out AssemblyName requestedName))
			{
				return null;
			}
			string requestKey = requestedName.FullName ?? requestedName.Name;
			lock (_resolveLock)
			{
				if (!_resolving.Add(requestKey)) return null;
			}
			try
			{
				Assembly loadedAssembly = FindLoadedAssembly(requestedName);
				if (loadedAssembly != null) return loadedAssembly;
				foreach (string directory in GetAssemblySearchPaths())
				{
					Assembly resolvedAssembly = TryResolveFromDirectory(requestedName, directory);
					if (resolvedAssembly != null)
					{
						WriteDiagnostics("Resolved assembly: " + requestedName.Name + " from " + resolvedAssembly.Location);
						return resolvedAssembly;
					}
				}
				if (requestedName.Name.IndexOf("MonoDetour", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					WriteDiagnostics("MonoDetour not found: " + requestedName.FullName);
				}
				return null;
			}
			catch (Exception ex)
			{
				WriteDiagnostics("Assembly resolution error: " + requestedName.FullName + "\n" + ex);
				return null;
			}
			finally
			{
				lock (_resolveLock)
				{
					_resolving.Remove(requestKey);
				}
			}
		}

		private static Assembly FindLoadedAssembly(AssemblyName requestedName)
		{
			Assembly fallback = null;
			foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				if (!Utility.TryParseAssemblyName(assembly.FullName, out AssemblyName loadedName))
				{
					continue;
				}
				if (!string.Equals(loadedName.Name, requestedName.Name, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				if (loadedName.Version == requestedName.Version) return assembly;
				if (fallback == null) fallback = assembly;
			}
			return fallback;
		}

		private static List<string> GetAssemblySearchPaths()
		{
			var paths = new List<string>();
			AddSearchPath(paths, Paths.BepInExAssemblyDirectory);
			AddSearchPath(paths, Paths.PatcherPluginPath);
			AddSearchPath(paths, Paths.PluginPath);
			if (Paths.DllSearchPaths != null)
			{
				foreach (string path in Paths.DllSearchPaths) AddSearchPath(paths, path);
			}
			return paths;
		}

		private static void AddSearchPath(List<string> paths, string path)
		{
			if (string.IsNullOrEmpty(path)) return;
			if (!Directory.Exists(path)) return;
			foreach (string existing in paths)
			{
				if (string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)) return;
			}
			paths.Add(path);
		}

		private static Assembly TryResolveFromDirectory(AssemblyName requestedName, string directory)
		{
			if (!Directory.Exists(directory)) return null;
			string expectedFile = Path.Combine(directory, requestedName.Name + ".dll");
			Assembly assembly = TryLoadAssemblyFile(expectedFile, requestedName);
			if (assembly != null) return assembly;
			foreach (string file in EnumerateDllFiles(directory))
			{
				if (!string.Equals(Path.GetFileName(file), requestedName.Name + ".dll", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				if (string.Equals(file, expectedFile, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				assembly = TryLoadAssemblyFile(file, requestedName);
				if (assembly != null) return assembly;
			}
			return null;
		}


		private static Assembly TryLoadAssemblyFile(string path, AssemblyName requestedName)
		{
			if (!File.Exists(path)) return null;
			try
			{
				AssemblyName fileAssemblyName = AssemblyName.GetAssemblyName(path);
				if (!string.Equals(fileAssemblyName.Name, requestedName.Name, StringComparison.OrdinalIgnoreCase))
				{
					return null;
				}
				return Assembly.LoadFile(path);
			}
			catch (Exception ex)
			{
				if (requestedName.Name.IndexOf("MonoDetour", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					WriteDiagnostics("Failed loading MonoDetour candidate: " + path + "\n" + ex);
				}
				return null;
			}
		}

		private static List<string> EnumerateDllFiles(string root)
		{
			var result = new List<string>();
			var pending = new Stack<string>();
			pending.Push(root);
			while (pending.Count > 0)
			{
				string current = pending.Pop();
				try
				{
					result.AddRange(Directory.GetFiles(current, "*.dll", SearchOption.TopDirectoryOnly));
				}
				catch (Exception ex)
				{
					WriteDiagnostics("DLL enumeration warning: " + current + "\n" + ex.Message);
				}
				try
				{
					foreach (string subdirectory in Directory.GetDirectories(current)) pending.Push(subdirectory);
				}
				catch (Exception ex)
				{
					WriteDiagnostics("Directory enumeration warning: " + current + "\n" + ex.Message);
				}
			}
			return result;
		}

		private static void LoadCriticalAssemblies()
		{
			foreach (string assemblyName in CriticalAssemblies)
			{
				string assemblyPath = Path.Combine(Paths.BepInExAssemblyDirectory, assemblyName);
				if (!File.Exists(assemblyPath))
				{
					WriteDiagnostics("Optional critical assembly missing: " + assemblyName);
					continue;
				}
				try
				{
					Assembly.LoadFile(assemblyPath);
					WriteDiagnostics("Critical assembly loaded: " + assemblyName);
				}
				catch (Exception ex)
				{
					WriteDiagnostics("Critical assembly load warning: " + assemblyName + "\n" + ex);
				}
			}
		}

		private static void ExtractManagedAssemblies(string destination)
		{
			string apkPath = Application.dataPath;
			if (!File.Exists(apkPath)) throw new FileNotFoundException("APK file not found: " + apkPath);
			Directory.CreateDirectory(destination);
			var apkInfo = new FileInfo(apkPath);
			string version = (Application.version ?? "unknown") + "|" + apkInfo.Length + "|" + apkInfo.LastWriteTimeUtc.Ticks;
			string markerPath = Path.Combine(destination, "version");
			bool extractionValid = File.Exists(markerPath) && File.ReadAllText(markerPath) == version;
			if (extractionValid)
			{
				foreach (string assembly in RequiredAssemblies)
				{
					if (!File.Exists(Path.Combine(destination, assembly)))
					{
						extractionValid = false;
						break;
					}
				}
			}
			if (extractionValid)
			{
				WriteDiagnostics("Managed assembly extraction already valid.");
				return;
			}
			if (File.Exists(markerPath)) File.Delete(markerPath);
			foreach (string dll in Directory.GetFiles(destination, "*.dll", SearchOption.AllDirectories)) File.Delete(dll);
			const string managedPrefix = "assets/bin/Data/Managed/";
			int extractedCount = 0;
			using (FileStream apkStream = File.OpenRead(apkPath))
			using (ZipArchive archive = new ZipArchive(apkStream, ZipArchiveMode.Read))
			{
				foreach (ZipArchiveEntry entry in archive.Entries)
				{
					if (!entry.FullName.StartsWith(managedPrefix, StringComparison.OrdinalIgnoreCase)) continue;
					if (!entry.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
					string relativePath = entry.FullName.Substring(managedPrefix.Length).Replace('/', Path.DirectorySeparatorChar);
					string outputPath = Path.GetFullPath(Path.Combine(destination, relativePath));
					string destinationPrefix = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
					if (!outputPath.StartsWith(destinationPrefix, StringComparison.OrdinalIgnoreCase)) continue;
					Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
					using (Stream input = entry.Open())
					using (FileStream output = File.Create(outputPath))
					{
						input.CopyTo(output);
					}
					extractedCount++;
				}
			}
			if (extractedCount == 0) throw new InvalidOperationException("No Managed DLLs were extracted.");
			foreach (string assembly in RequiredAssemblies)
			{
				string assemblyPath = Path.Combine(destination, assembly);
				if (!File.Exists(assemblyPath))
				{
					throw new FileNotFoundException("Required assembly missing after extraction: " + assembly, assemblyPath);
				}
			}
			File.WriteAllText(markerPath, version);
			WriteDiagnostics("Managed assemblies extracted: " + extractedCount);
		}

		private static void FlushPendingDiagnostics()
		{
			lock (_diagnosticLock)
			{
				try
				{
					Directory.CreateDirectory(Path.GetDirectoryName(DiagnosticPath));
					foreach (string message in _pendingDiagnostics) AppendBootstrapLine(message);
				}
				catch (Exception ex)
				{
					Debug.LogError("Modding API could not flush bootstrap diagnostics: " + ex);
				}
				finally
				{
					_pendingDiagnostics.Clear();
					_logFilePrepared = true;
				}
			}
		}

		private static void AppendBootstrapLine(string message)
		{
			File.AppendAllText(DiagnosticPath, "[INFO]: [BOOTSTRAP] - " + message + Environment.NewLine);
		}

		private static void WriteDiagnostics(string message)
		{
			try
			{
				if (_loggerInitialized && _bootstrapLogger != null)
				{
					_bootstrapLogger.LogInfo(message);
					return;
				}
				lock (_diagnosticLock)
				{
					if (!_logFilePrepared)
					{
						_pendingDiagnostics.Add(message);
						return;
					}
					AppendBootstrapLine(message);
				}
			}
			catch (Exception ex)
			{
				Debug.LogError("Modding API Bootstrap " + ex);
			}
		}
	}
}
