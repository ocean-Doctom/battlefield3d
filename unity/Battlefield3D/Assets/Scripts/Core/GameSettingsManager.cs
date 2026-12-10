using System;
using System.Collections.Generic;
using UnityEngine;
using Battlefield3D.Combat;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 跨场景全局配置与战前数据持久化单例（绑定 PlayerPrefs）。
    /// 同时兼容 PC 键鼠与移动端触屏控制模式。
    /// </summary>
    public class GameSettingsManager : MonoBehaviour
    {
        const string KeySensitivity = "BF_Sensitivity";
        const string KeyPerspective = "BF_DefaultPerspective";
        const string KeyMobileTouch = "BF_MobileTouch";
        const string KeyQuality = "BF_QualityLevel";
        const string KeyVolume = "BF_MasterVolume";
        const string KeyPrimaryWeapon = "BF_PrimaryWeaponIndex";
        const string KeyEnemySquads = "BF_EnemySquadCount";
        const string KeyPlayerName = "BF_PlayerName";
        const string KeyMaxUnlockedStage = "BF_MaxUnlockedStage";
        const string KeySelectedStage = "BF_SelectedStage";
        const string KeyCharacterId = "BF_CharacterId";
        const string KeyCharacterName = "BF_CharacterName";

        public const int TotalCampaignStages = 5;

        public static GameSettingsManager Instance { get; private set; }

        [Header("可选战前武器配置（按索引映射）")]
        [SerializeField] WeaponData[] availableWeapons;

        public float LookSensitivity { get; private set; } = 1.0f;
        public PerspectiveMode DefaultPerspective { get; private set; } = PerspectiveMode.FirstPerson;
        public bool IsMobileTouchEnabled { get; private set; }
        public int QualityLevel { get; private set; } = 1; // 0=低, 1=中, 2=高
        public float MasterVolume { get; private set; } = 0.85f;
        public int SelectedPrimaryWeaponIndex { get; private set; }
        public int EnemySquadCount { get; private set; } = 3;
        public int InitialMedkitCount { get; private set; } = 2;
        public string PlayerName { get; private set; } = "玩家01";
        public int MaxUnlockedStage { get; private set; } = 1;
        public int SelectedStage { get; private set; } = 1;
        public string SelectedCharacterId { get; private set; } = "hero01";
        public string SelectedCharacterName { get; private set; } = "干员01";

        public readonly List<string> MatchedTeammates = new List<string> { "幽灵-02", "猎鹰-03", "铁砧-04" };

        public WeaponData[] AvailableWeapons => availableWeapons;
        public WeaponData SelectedPrimaryWeapon =>
            (availableWeapons != null && SelectedPrimaryWeaponIndex >= 0 && SelectedPrimaryWeaponIndex < availableWeapons.Length)
                ? availableWeapons[SelectedPrimaryWeaponIndex]
                : null;

        public event Action OnSettingsChanged;

        public static GameSettingsManager EnsureInstance()
        {
            if (Instance) return Instance;
            var go = new GameObject("GameSettingsManager");
            return go.AddComponent<GameSettingsManager>();
        }

        void Awake()
        {
            if (Instance && Instance != this)
            {
                // 只销毁重复组件本身，避免误杀同一 GameObject 上的其他控制器
                Destroy(this);
                return;
            }
            Instance = this;
            if (transform.parent == null && GetComponents<MonoBehaviour>().Length == 1)
                DontDestroyOnLoad(gameObject);
            Load();
            ApplyRuntimeSettings();
        }

        public void SetAvailableWeapons(WeaponData[] list)
        {
            availableWeapons = list;
            if (availableWeapons != null && availableWeapons.Length > 0)
                SelectedPrimaryWeaponIndex = Mathf.Clamp(SelectedPrimaryWeaponIndex, 0, availableWeapons.Length - 1);
        }

        public void Load()
        {
            LookSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(KeySensitivity, 1.0f), 0.2f, 3.0f);
            // 默认进入战斗为第一人称视角（局内可随时按 V 切换第三人称）
            DefaultPerspective = PerspectiveMode.FirstPerson;
            // PC 桌面端强制禁用移动端触屏按键，仅在真正移动平台（Android/iOS）启用触屏模式
            IsMobileTouchEnabled = Application.isMobilePlatform
                && PlayerPrefs.GetInt(KeyMobileTouch, 1) != 0;
            QualityLevel = Mathf.Clamp(PlayerPrefs.GetInt(KeyQuality, 1), 0, 2);
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyVolume, 0.85f));
            SelectedPrimaryWeaponIndex = Mathf.Max(0, PlayerPrefs.GetInt(KeyPrimaryWeapon, 0));
            EnemySquadCount = Mathf.Clamp(PlayerPrefs.GetInt(KeyEnemySquads, 3), 1, 5);
            string savedName = PlayerPrefs.GetString(KeyPlayerName, "玩家01");
            PlayerName = string.IsNullOrWhiteSpace(savedName) ? "玩家01" : savedName.Trim();
            MaxUnlockedStage = Mathf.Clamp(PlayerPrefs.GetInt(KeyMaxUnlockedStage, 1), 1, TotalCampaignStages);
            SelectedStage = Mathf.Clamp(PlayerPrefs.GetInt(KeySelectedStage, MaxUnlockedStage), 1, MaxUnlockedStage);
            string savedId = PlayerPrefs.GetString(KeyCharacterId, "hero01");
            SelectedCharacterId = string.IsNullOrWhiteSpace(savedId) ? "hero01" : savedId;
            string savedChar = PlayerPrefs.GetString(KeyCharacterName, "干员01");
            SelectedCharacterName = string.IsNullOrWhiteSpace(savedChar) ? "干员01" : savedChar;
        }

        public void Save()
        {
            PlayerPrefs.SetFloat(KeySensitivity, LookSensitivity);
            PlayerPrefs.SetInt(KeyPerspective, (int)DefaultPerspective);
            PlayerPrefs.SetInt(KeyMobileTouch, IsMobileTouchEnabled ? 1 : 0);
            PlayerPrefs.SetInt(KeyQuality, QualityLevel);
            PlayerPrefs.SetFloat(KeyVolume, MasterVolume);
            PlayerPrefs.SetInt(KeyPrimaryWeapon, SelectedPrimaryWeaponIndex);
            PlayerPrefs.SetInt(KeyEnemySquads, EnemySquadCount);
            PlayerPrefs.SetString(KeyPlayerName, PlayerName);
            PlayerPrefs.SetInt(KeyMaxUnlockedStage, MaxUnlockedStage);
            PlayerPrefs.SetInt(KeySelectedStage, SelectedStage);
            PlayerPrefs.SetString(KeyCharacterId, SelectedCharacterId);
            PlayerPrefs.SetString(KeyCharacterName, SelectedCharacterName);
            PlayerPrefs.Save();
            ApplyRuntimeSettings();
            OnSettingsChanged?.Invoke();
        }

        public void SetSelectedCharacter(string resourceId, string displayName)
        {
            SelectedCharacterId = string.IsNullOrWhiteSpace(resourceId) ? "hero01" : resourceId;
            SelectedCharacterName = string.IsNullOrWhiteSpace(displayName) ? "干员01" : displayName;
            Save();
        }

        public void SelectStage(int stageNumber)
        {
            SelectedStage = Mathf.Clamp(stageNumber, 1, MaxUnlockedStage);
            Save();
        }

        public void UnlockStage(int stageNumber)
        {
            int clamped = Mathf.Clamp(stageNumber, 1, TotalCampaignStages);
            if (clamped > MaxUnlockedStage)
            {
                MaxUnlockedStage = clamped;
                SelectedStage = clamped;
                Save();
            }
        }

        public void SetPlayerName(string rawName)
        {
            string cleaned = string.IsNullOrWhiteSpace(rawName) ? "玩家01" : rawName.Trim();
            if (cleaned.Length > 14) cleaned = cleaned.Substring(0, 14);
            PlayerName = cleaned;
            Save();
        }

        public void SetLookSensitivity(float value)
        {
            LookSensitivity = Mathf.Clamp(value, 0.2f, 3.0f);
            Save();
        }

        public void SetDefaultPerspective(PerspectiveMode mode)
        {
            DefaultPerspective = mode;
            Save();
        }

        public void SetMobileTouchEnabled(bool enabled)
        {
            IsMobileTouchEnabled = enabled;
            Save();
        }

        public void SetQualityLevel(int level)
        {
            QualityLevel = Mathf.Clamp(level, 0, 2);
            Save();
        }

        public void SetMasterVolume(float volume)
        {
            MasterVolume = Mathf.Clamp01(volume);
            Save();
        }

        public void SetSelectedPrimaryWeapon(int index)
        {
            if (availableWeapons != null && availableWeapons.Length > 0)
                SelectedPrimaryWeaponIndex = Mathf.Clamp(index, 0, availableWeapons.Length - 1);
            else
                SelectedPrimaryWeaponIndex = Mathf.Max(0, index);
            Save();
        }

        public void SetEnemySquadCount(int squads)
        {
            EnemySquadCount = Mathf.Clamp(squads, 1, 5);
            Save();
        }

        public void ApplyRuntimeSettings()
        {
            AudioListener.volume = MasterVolume;
            if (Application.isMobilePlatform)
                Application.targetFrameRate = 60;
            VisualLook.RefreshQualityTier();
        }
    }
}
