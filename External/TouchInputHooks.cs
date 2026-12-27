using MonoMod.RuntimeDetour;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace Modding
{
    public static class TouchInputHooks
    {
        private static bool isInitialized = false;

        public static bool Active { get; private set; }

#if ENABLE_LEGACY_INPUT_MANAGER
        private static Hook hookGetKeyDown;

        private static Hook hookGetKey;

        private static Hook hookGetKeyUp;
#endif

        public static void Initialize()
        {
            if (isInitialized) return;
            isInitialized = true;
#if ENABLE_LEGACY_INPUT_MANAGER
            try
            {
                hookGetKeyDown = new Hook(typeof(Input).GetMethod(nameof(Input.GetKeyDown), new[] { typeof(KeyCode) }), typeof(TouchInputHooks).GetMethod(nameof(GetKeyDownHook), BindingFlags.NonPublic | BindingFlags.Static));
                hookGetKey = new Hook(typeof(Input).GetMethod(nameof(Input.GetKey), new[] { typeof(KeyCode) }), typeof(TouchInputHooks).GetMethod(nameof(GetKeyHook), BindingFlags.NonPublic | BindingFlags.Static));
                hookGetKeyUp = new Hook(typeof(Input).GetMethod(nameof(Input.GetKeyUp), new[] { typeof(KeyCode) }), typeof(TouchInputHooks).GetMethod(nameof(GetKeyUpHook), BindingFlags.NonPublic | BindingFlags.Static));
                Active = true;
            }
            catch (System.Exception e)
            {
                Debug.LogError("MonoMod input hook failure: " + e);
            }
#endif

#if ENABLE_INPUT_SYSTEM
            try
            {
                BuildKeyMap();
                InputSystem.onBeforeUpdate -= SyncInputSystem;
                InputSystem.onBeforeUpdate += SyncInputSystem;
                Active = true;
            }
            catch (System.Exception e)
            {
                Debug.LogError("Input System simulation failure: " + e);
            }
#endif
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private delegate bool d_GetKeyDown(KeyCode key);

        private static bool GetKeyDownHook(d_GetKeyDown orig, KeyCode key)
        {
            if (InControl.TouchButtonControl.GetSimulatedKeyDown(key)) return true;
            return orig(key);
        }

        private delegate bool d_GetKey(KeyCode key);

        private static bool GetKeyHook(d_GetKey orig, KeyCode key)
        {
            if (InControl.TouchButtonControl.GetSimulatedKey(key)) return true;
            return orig(key);
        }

        private delegate bool d_GetKeyUp(KeyCode key);

        private static bool GetKeyUpHook(d_GetKeyUp orig, KeyCode key)
        {
            if (InControl.TouchButtonControl.GetSimulatedKeyUp(key)) return true;
            return orig(key);
        }
#endif

#if ENABLE_INPUT_SYSTEM
        private static readonly Dictionary<KeyCode, Key> keyMap = new Dictionary<KeyCode, Key>();

        private static readonly HashSet<KeyCode> applied = new HashSet<KeyCode>();

        private static bool mapBuilt = false;

        private static void Map(KeyCode kc, string keyName)
        {
            if (System.Enum.TryParse(keyName, out Key k)) keyMap[kc] = k;
        }

        private static void BuildKeyMap()
        {
            if (mapBuilt) return;
            mapBuilt = true;
            for (int i = 0; i < 26; i++)
                Map(KeyCode.A + i, ((char)('A' + i)).ToString());
            for (int i = 0; i <= 9; i++)
            {
                Map(KeyCode.Alpha0 + i, "Digit" + i);
                Map(KeyCode.Keypad0 + i, "Numpad" + i);
            }
            for (int i = 1; i <= 12; i++)
            {
                Map(KeyCode.F1 + (i - 1), "F" + i);
                Map(KeyCode.Space, "Space");
                Map(KeyCode.Return, "Enter");
                Map(KeyCode.KeypadEnter, "NumpadEnter");
                Map(KeyCode.Escape, "Escape");
                Map(KeyCode.Backspace, "Backspace");
                Map(KeyCode.Tab, "Tab");
                Map(KeyCode.LeftArrow, "LeftArrow");
                Map(KeyCode.UpArrow, "UpArrow");
                Map(KeyCode.RightArrow, "RightArrow");
                Map(KeyCode.DownArrow, "DownArrow");
                Map(KeyCode.LeftShift, "LeftShift");
                Map(KeyCode.RightShift, "RightShift");
                Map(KeyCode.LeftControl, "LeftCtrl");
                Map(KeyCode.RightControl, "RightCtrl");
                Map(KeyCode.LeftAlt, "LeftAlt");
                Map(KeyCode.RightAlt, "RightAlt");
                Map(KeyCode.CapsLock, "CapsLock");
                Map(KeyCode.PageUp, "PageUp");
                Map(KeyCode.PageDown, "PageDown");
                Map(KeyCode.Home, "Home");
                Map(KeyCode.End, "End");
                Map(KeyCode.Insert, "Insert");
                Map(KeyCode.Delete, "Delete");
                Map(KeyCode.Semicolon, "Semicolon");
                Map(KeyCode.Plus, "Equals");
                Map(KeyCode.Equals, "Equals");
                Map(KeyCode.Comma, "Comma");
                Map(KeyCode.Minus, "Minus");
                Map(KeyCode.Period, "Period");
                Map(KeyCode.Slash, "Slash");
                Map(KeyCode.BackQuote, "Backquote");
                Map(KeyCode.LeftBracket, "LeftBracket");
                Map(KeyCode.Backslash, "Backslash");
                Map(KeyCode.RightBracket, "RightBracket");
                Map(KeyCode.Quote, "Quote");
            }
        }

        private static Keyboard GetOrCreateKeyboard()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                kb = InputSystem.GetDevice<Keyboard>();
                if (kb == null) kb = InputSystem.AddDevice<Keyboard>("TouchInputHooks");
            }
            return kb;
        }

        private static void SyncInputSystem()
        {
            Keyboard kb = GetOrCreateKeyboard();
            if (kb == null) return;
            using (StateEvent.From(kb, out InputEventPtr eventPtr))
            {
                bool changed = false;
                foreach (KeyValuePair<KeyCode, Key> pair in keyMap)
                {
                    bool want = InControl.TouchButtonControl.GetSimulatedKey(pair.Key);
                    bool was = applied.Contains(pair.Key);
                    if (!want && !was) continue;
                    var control = kb[pair.Value];
                    if (control == null) continue;
                    if (want)
                    {
                        if (!was || control.ReadValue() <= 0f)
                        {
                            control.WriteValueIntoEvent(1f, eventPtr);
                            applied.Add(pair.Key);
                            changed = true;
                        }
                    }
                    else
                    {
                        control.WriteValueIntoEvent(0f, eventPtr);
                        applied.Remove(pair.Key);
                        changed = true;
                    }
                }
                if (changed) InputSystem.QueueEvent(eventPtr);
            }
        }
#endif
    }
}
