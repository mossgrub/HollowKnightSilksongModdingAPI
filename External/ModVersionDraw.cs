using System;
using System.Collections;
using System.Linq;
using System.Text;
using BepInEx.Bootstrap;
using GlobalEnums;
using UnityEngine;

namespace Modding
{
	public class ModVersionDraw : MonoBehaviour
	{
		private const int modVersion = 1;

		private const string legacyGUID = "org.silksong-modding.modlist";

		private const int fontSize = 30;

		private const float refWidth = 1920f;

		private const float refHeight = 1080f;

		private const float margin = 25f;

		private static ModVersionDraw instance;

		private GUIStyle style;

		private Coroutine fadeCoroutine;

		private float currentAlpha = 1f;

		private bool uiSupported;

		private bool requestedVisible = true;

		private bool settingsInitialized;

		private bool chainloaderReady;

		private bool drawInitialized;

		private string drawString = "";

		private string fullList = "";

		private string requiredLabel = "";

		public static bool IsShowing { get; private set; }

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void RuntimeInitialize()
		{
#if UNITY_ANDROID && !UNITY_EDITOR
			if (!BepInExBootstrap.Scheduled) return;
#endif
			Initialize();
		}

		public static void Initialize()
		{
			if (instance != null) return;
			GameObject go = new GameObject("ModVersionDraw");
			UnityEngine.Object.DontDestroyOnLoad(go);
			instance = go.AddComponent<ModVersionDraw>();
		}

		private void Awake()
		{
			if (instance != null && instance != this)
			{
				Destroy(gameObject);
				return;
			}
			instance = this;
			DontDestroyOnLoad(gameObject);
			GameSettings settings = GameSettings.Current;
			if (settings != null && settings.gameVanillaMode == 1)
			{
				Destroy(gameObject);
				return;
			}
			style = new GUIStyle(GUIStyle.none);
			style.normal.textColor = Color.white;
			style.alignment = TextAnchor.UpperLeft;
			style.padding = new RectOffset(5, 5, 5, 5);
			style.fontSize = fontSize;
		}

		private static string GetApiVersion()
		{
			string gameVersion;
			try
			{
				gameVersion = global::Constants.GetConstantValue<string>("GAME_VERSION");
			}
			catch
			{
				gameVersion = Application.version ?? "Unknown";
			}
			return gameVersion + "-" + modVersion;
		}

		private string GenerateModList()
		{
			StringBuilder builder = new StringBuilder();
			builder.AppendLine("Modding API: " + GetApiVersion());
			var plugins = Chainloader.PluginInfos.Values.Where(plugin => plugin != null && plugin.Metadata != null && plugin.Instance != null && !Chainloader.IsBuiltInPlugin(plugin.Metadata.GUID) && !string.Equals(plugin.Metadata.GUID, legacyGUID, StringComparison.OrdinalIgnoreCase)).OrderBy(plugin => plugin.Metadata.Name, StringComparer.OrdinalIgnoreCase);
			foreach (var plugin in plugins)
			{
				string line = plugin.Metadata.Name + ": " + plugin.Metadata.Version;
				if (plugin.Metadata.GUID == Chainloader.DebugModGuid)
				{
					requiredLabel = line;
				}
				else
				{
					builder.AppendLine(line);
				}
			}
			foreach (Chainloader.PluginLoadFailure failure in Chainloader.FailedPlugins.Where(failure => !Chainloader.IsBuiltInPlugin(failure.GUID)).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
			{
				string status;
				switch (failure.Reason)
				{
					case Chainloader.PluginFailureReason.Duplicate:
						status = "Failed to load! Duplicate mod detected";
						break;
					case Chainloader.PluginFailureReason.Incompatible:
						status = "Failed to load! Incompatible with another mod";
						break;
					case Chainloader.PluginFailureReason.Dependency:
						status = "Failed to load! Missing or invalid dependency";
						break;
					case Chainloader.PluginFailureReason.Initialize:
						status = "Failed to initialize! Check Mod.log";
						break;
					default:
						status = "Failed to load! Check Mod.log";
						break;
				}
				builder.AppendLine(failure.Name + " : " + status);
			}
			string list = builder.ToString().TrimEnd();
			return requiredLabel.Length == 0 ? list : requiredLabel + Environment.NewLine + list;
		}

		private bool ReadDisplaySetting(out bool visible)
		{
			GameSettings settings = GameSettings.Current;
			if (settings == null)
			{
				visible = true;
				return false;
			}
			bool showFullList = settings.modListDisplay == 1;
			drawString = showFullList || requiredLabel.Length == 0 ? fullList : requiredLabel;
			visible = showFullList || requiredLabel.Length != 0;
			return true;
		}

		private void UpdateDisplaySetting()
		{
			if (!ReadDisplaySetting(out bool shouldShow)) return;
			if (!settingsInitialized)
			{
				settingsInitialized = true;
				requestedVisible = shouldShow;
				currentAlpha = shouldShow ? 1f : 0f;
				return;
			}
			if (requestedVisible != shouldShow)
			{
				SetVisible(shouldShow, 0.25f);
			}
		}

		private void Update()
		{
#if UNITY_EDITOR
    if (!drawInitialized)
    {
        fullList = drawString = "Modding API: " + GetApiVersion();
        drawInitialized = true;
    }
#else
			try
			{
				GameSettings settings = GameSettings.Current;
				if (Chainloader.VanillaModeActive)
				{
					Destroy(gameObject);
					return;
				}
				if (!chainloaderReady)
				{
					if (!Chainloader.IsLoaded) return;
					chainloaderReady = true;
				}

				if (!drawInitialized)
				{
					fullList = GenerateModList();
					drawString = fullList;
					drawInitialized = true;
				}
			}
			catch (Exception ex)
			{
				UnityEngine.Debug.LogException(ex);
				enabled = false;
				return;
			}
#endif
			UpdateDisplaySetting();
			bool supportedUI = UIManager.instance != null && (UIManager.instance.uiState == UIState.MAIN_MENU_HOME || UIManager.instance.uiState == UIState.PAUSED);
			uiSupported = supportedUI;
			bool willShow = supportedUI && requestedVisible && !string.IsNullOrEmpty(drawString);
			if (willShow != IsShowing)
			{
				if (willShow)
				{
					currentAlpha = 0f;
					SetVisible(true, 0.25f);
				}
				if (FPSManager.Instance != null)
				{
					FPSManager.Instance.ForceAlignRight(willShow);
				}
			}
			IsShowing = willShow;
		}

		private void OnGUI()
		{
			if (!uiSupported || currentAlpha <= 0f || string.IsNullOrEmpty(drawString) || style == null) return;
			Matrix4x4 previousMatrix = GUI.matrix;
			float scaleX = Screen.width / refWidth;
			float scaleY = Screen.height / refHeight;
			float scale = Mathf.Min(scaleX, scaleY);
			GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
			float virtualWidth = Screen.width / scale;
			float virtualHeight = Screen.height / scale;
			Color originalColor = style.normal.textColor;
			style.normal.textColor = new Color(originalColor.r, originalColor.g, originalColor.b, currentAlpha);
			style.fontSize = fontSize;
			Rect rect = new Rect(margin, margin, virtualWidth - margin * 2f, virtualHeight - margin * 2f);
			GUI.Label(rect, drawString, style);
			style.normal.textColor = originalColor;
			GUI.matrix = previousMatrix;
		}

		public void SetVisible(bool visible, float fadeDuration = 0.25f)
		{
			if (!visible && requiredLabel.Length != 0)
			{
				drawString = requiredLabel;
				visible = true;
			}
			requestedVisible = visible;
			if (fadeCoroutine != null)
			{
				StopCoroutine(fadeCoroutine);
				fadeCoroutine = null;
			}
			float targetAlpha = visible ? 1f : 0f;
			fadeCoroutine = StartCoroutine(FadeToTarget(targetAlpha, fadeDuration));
		}

		private IEnumerator FadeToTarget(float targetAlpha, float duration)
		{
			float startAlpha = currentAlpha;
			float elapsed = 0f;
			if (duration <= 0f)
			{
				currentAlpha = targetAlpha;
				fadeCoroutine = null;
				yield break;
			}
			while (elapsed < duration)
			{
				elapsed += Time.unscaledDeltaTime;
				currentAlpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / duration);
				yield return null;
			}
			currentAlpha = targetAlpha;
			fadeCoroutine = null;
		}

		private void OnDisable()
		{
			IsShowing = false;
		}

		private void OnDestroy()
		{
			if (instance == this)
			{
				instance = null;
				IsShowing = false;
			}
		}
	}
}
