using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

/// <summary>
/// 설정창에서 변경 가능한 키 슬롯.
/// </summary>
public enum KeyBindSlot
{
    Skill = 0,
    GuideLine = 1,
    MoveLeft = 2,
    MoveRight = 3,
    Jump = 4,
    Stance = 5,
    Dash = 6,
    FastFall = 7,
}

/// <summary>
/// 키 재설정 저장/적용 관리자.
/// - PlayerPrefs 에 "&lt;Keyboard&gt;/w" 또는 마우스 휠 클릭("&lt;Mouse&gt;/middleButton") 형태로 저장
/// - 씬 로드 / 변경 시 모든 PlayerInput 의 InputActionAsset 에 Binding Override 로 적용
/// </summary>
public static class KeyBindingManager
{
    public const int SlotCount = 8;
    private const string PrefPrefix = "KeyBind_";
    private const string KeyboardPrefix = "<Keyboard>/";
    private const string MousePrefix = "<Mouse>/";
    public const string MouseMiddlePath = "<Mouse>/middleButton";

    private static readonly string[] ActionNames = { "Skill", "GuideLine", "Move", "Move", "Jump", "Stance", "Sprint", "Down" };
    private static readonly string[] CompositeParts = { null, null, "left", "right", null, null, null, null };
    private static readonly string[] DefaultPaths =
    {
        "<Keyboard>/w",
        "<Keyboard>/r",
        "<Keyboard>/a",
        "<Keyboard>/d",
        "<Keyboard>/space",
        "<Keyboard>/tab",
        "<Keyboard>/leftCtrl",
        "<Keyboard>/s",
    };

    public static readonly string[] SlotLabels =
    {
        "Skill",
        "Attack Range",
        "Move Left",
        "Move Right",
        "Jump",
        "Change Stance",
        "Dash",
        "Fast Fall",
    };

    // 변경 불가능한 다른 기능에 이미 쓰이는 키 (메뉴, 공격(Enter), 상호작용)
    private static readonly HashSet<string> ReservedKeyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "escape", "enter", "f",
    };

    private static readonly string[] s_paths = new string[SlotCount];
    private static bool s_loaded;

    public static event Action OnBindingsChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        s_loaded = false;
        EnsureLoaded();
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyToAll();
    }

    private static void EnsureLoaded()
    {
        if (s_loaded) return;
        s_loaded = true;
        for (int i = 0; i < SlotCount; i++)
        {
            string saved = PlayerPrefs.GetString(PrefPrefix + (KeyBindSlot)i, string.Empty);
            if (string.Equals(saved, "<Keyboard>/ctrl", StringComparison.OrdinalIgnoreCase))
            {
                saved = "<Keyboard>/leftCtrl";
            }
            s_paths[i] = IsValidBindingPath(saved) ? saved : DefaultPaths[i];
        }
    }

    private static bool IsValidKeyboardPath(string path)
    {
        return !string.IsNullOrEmpty(path)
            && path.StartsWith(KeyboardPrefix, StringComparison.OrdinalIgnoreCase)
            && path.Length > KeyboardPrefix.Length;
    }

    private static bool IsSupportedMousePath(string path)
    {
        return string.Equals(path, MouseMiddlePath, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsValidBindingPath(string path)
    {
        return IsValidKeyboardPath(path) || IsSupportedMousePath(path);
    }

    public static string GetPath(KeyBindSlot slot)
    {
        EnsureLoaded();
        return s_paths[(int)slot];
    }

    public static string GetDisplayName(KeyBindSlot slot)
    {
        return GetDisplayNameForPath(GetPath(slot));
    }

    public static string GetDisplayNameForPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return "-";
        if (string.Equals(path, MouseMiddlePath, StringComparison.OrdinalIgnoreCase)) return "Wheel Click";

        string readable = InputControlPath.ToHumanReadableString(
            path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        if (string.IsNullOrEmpty(readable))
        {
            if (path.StartsWith(KeyboardPrefix, StringComparison.OrdinalIgnoreCase))
                readable = path.Substring(KeyboardPrefix.Length);
            else if (path.StartsWith(MousePrefix, StringComparison.OrdinalIgnoreCase))
                readable = path.Substring(MousePrefix.Length);
            else
                readable = path;
        }
        if (readable.Length == 1) readable = readable.ToUpperInvariant();
        return readable;
    }

    public static string BuildKeyPath(KeyControl key)
    {
        return key == null ? null : KeyboardPrefix + key.name;
    }

    public static bool IsReserved(string path)
    {
        if (!IsValidBindingPath(path)) return true;
        if (IsSupportedMousePath(path)) return false;
        return ReservedKeyNames.Contains(path.Substring(KeyboardPrefix.Length));
    }

    /// <summary>
    /// 키를 지정. 다른 슬롯과 겹치면 서로 교체(Swap)한다. 예약 키면 false.
    /// </summary>
    public static bool SetBinding(KeyBindSlot slot, string path)
    {
        EnsureLoaded();
        if (IsReserved(path)) return false;

        int index = (int)slot;
        string previous = s_paths[index];
        for (int i = 0; i < SlotCount; i++)
        {
            if (i != index && string.Equals(s_paths[i], path, StringComparison.OrdinalIgnoreCase))
            {
                s_paths[i] = previous;
            }
        }
        s_paths[index] = path;
        SaveAndApply();
        return true;
    }

    public static void ResetToDefaults()
    {
        EnsureLoaded();
        for (int i = 0; i < SlotCount; i++)
        {
            s_paths[i] = DefaultPaths[i];
        }
        SaveAndApply();
    }

    private static void SaveAndApply()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            PlayerPrefs.SetString(PrefPrefix + (KeyBindSlot)i, s_paths[i]);
        }
        PlayerPrefs.Save();
        ApplyToAll();
        OnBindingsChanged?.Invoke();
    }

    /// <summary>
    /// 현재 키보드 또는 마우스 휠에서 해당 슬롯 입력이 눌려 있는지 (폴백용)
    /// </summary>
    public static bool IsPressed(KeyBindSlot slot)
    {
        string path = GetPath(slot);
        if (IsSupportedMousePath(path))
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return false;
            InputControl control = mouse.TryGetChildControl(path.Substring(MousePrefix.Length));
            return control != null && control.IsPressed();
        }

        if (!IsValidKeyboardPath(path)) return false;
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        KeyControl key = kb.TryGetChildControl<KeyControl>(path.Substring(KeyboardPrefix.Length));
        return key != null && key.isPressed;
    }

    public static void ApplyToAll()
    {
        EnsureLoaded();
        HashSet<InputActionAsset> applied = new HashSet<InputActionAsset>();
        PlayerInput[] inputs = UnityEngine.Object.FindObjectsByType<PlayerInput>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < inputs.Length; i++)
        {
            InputActionAsset asset = inputs[i] != null ? inputs[i].actions : null;
            if (asset != null && applied.Add(asset))
            {
                ApplyToAsset(asset);
            }
        }

        InputActionAsset projectWide = InputSystem.actions;
        if (projectWide != null && applied.Add(projectWide))
        {
            ApplyToAsset(projectWide);
        }
    }

    public static void ApplyTo(PlayerInput playerInput)
    {
        if (playerInput != null && playerInput.actions != null)
        {
            EnsureLoaded();
            ApplyToAsset(playerInput.actions);
        }
    }

    public static void ApplyToAsset(InputActionAsset asset)
    {
        if (asset == null) return;
        EnsureLoaded();

        for (int i = 0; i < SlotCount; i++)
        {
            InputAction action = asset.FindAction("Player/" + ActionNames[i]) ?? asset.FindAction(ActionNames[i]);
            if (action == null) continue;

            int bindingIndex = FindKeyboardBindingIndex(action, CompositeParts[i]);
            if (bindingIndex < 0) continue;

            string target = s_paths[i];
            InputBinding binding = action.bindings[bindingIndex];
            if (string.Equals(binding.path, target, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(binding.overridePath))
                {
                    action.RemoveBindingOverride(bindingIndex);
                }
            }
            else if (!string.Equals(binding.overridePath, target, StringComparison.OrdinalIgnoreCase))
            {
                action.ApplyBindingOverride(bindingIndex, target);
            }
        }
    }

    private static int FindKeyboardBindingIndex(InputAction action, string compositePart)
    {
        var bindings = action.bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            InputBinding b = bindings[i];
            if (b.isComposite) continue;

            if (compositePart != null)
            {
                if (!b.isPartOfComposite || !string.Equals(b.name, compositePart, StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            else if (b.isPartOfComposite)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(b.path) && b.path.StartsWith(KeyboardPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// 튜토리얼 문구 안의 기본 키 표기를 현재 설정된 키로 치환.
    /// </summary>
    public static string FormatTutorialText(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        string left = GetDisplayName(KeyBindSlot.MoveLeft);
        string right = GetDisplayName(KeyBindSlot.MoveRight);
        string jump = GetDisplayName(KeyBindSlot.Jump);
        string guide = GetDisplayName(KeyBindSlot.GuideLine);
        string stance = GetDisplayName(KeyBindSlot.Stance);
        string skill = GetDisplayName(KeyBindSlot.Skill);
        string dash = GetDisplayName(KeyBindSlot.Dash);

        return text
            .Replace("[A], [D] 또는 방향키로", "[" + left + "], [" + right + "] 키로")
            .Replace("[A], [D]", "[" + left + "], [" + right + "]")
            .Replace("[Space]를", "[" + jump + "] 키를")
            .Replace("[R]을", "[" + guide + "] 키를")
            .Replace("[Tab]을", "[" + stance + "] 키를")
            .Replace("[W] 후", "[" + skill + "] 후")
            .Replace("[왼쪽 Ctrl]로", "[" + dash + "] 키로");
    }

    /// <summary>
    /// 가이드 패널의 조작법 텍스트(현재 키 반영)
    /// </summary>
    public static string BuildGuideControlsText()
    {
        return GetDisplayName(KeyBindSlot.MoveLeft) + ", " + GetDisplayName(KeyBindSlot.MoveRight) + "  :  Move\n"
            + GetDisplayName(KeyBindSlot.FastFall) + "  :  Fast Fall\n"
            + GetDisplayName(KeyBindSlot.Skill) + "  :  Skill\n"
            + GetDisplayName(KeyBindSlot.Stance) + "  :  Change Stance\n"
            + GetDisplayName(KeyBindSlot.Jump) + "  :  Jump\n"
            + GetDisplayName(KeyBindSlot.Dash) + "  :  Dash\n"
            + "Left Drag  :  Attack\n"
            + "Right Drag  :  Make Ground";
    }
}
