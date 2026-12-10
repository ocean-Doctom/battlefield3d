using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Combat;
using Battlefield3D.Core;
using Battlefield3D.Match;

namespace Battlefield3D.UI
{
    /// <summary>
    /// 闯关动作射击专属 HUD（独立 UIDocument，零修改既有 CombatHud 布局）：
    /// - 左上角：生命条 (HP) + 共享能量条 (0~1500) + 当前关卡目标进度
    /// - 右下角（王者荣耀经典弧形布局）：
    ///   · 普攻大圆（按当前形态显示近战/突击/压制/远程与耗能）
    ///   · 三个技能小圆：一技能=切换形态(Q)、二技能/三技能=试用角色预留空圆圈
    ///   · 右手拇指区血包自疗键（蜂医风格红十字 + 剩余数量数字 + 治疗读条，快捷键 E）
    /// - 全程事件驱动 + 整数脏标记缓存，零每帧字符串 GC
    /// </summary>
    public class ActionSkillHud : MonoBehaviour
    {
        static readonly Color BgDark = new Color(0.05f, 0.07f, 0.10f, 0.80f);
        static readonly Color CyanAccent = new Color(0.18f, 0.90f, 1.00f, 1f);
        static readonly Color MintAccent = new Color(0.12f, 0.94f, 0.56f, 1f);
        static readonly Color GoldAccent = new Color(0.98f, 0.80f, 0.22f, 1f);
        static readonly Color MedRed = new Color(0.92f, 0.26f, 0.24f, 1f);
        static readonly Color TextMuted = new Color(0.72f, 0.78f, 0.84f, 1f);

        UiDocumentHandle ui;
        VisualElement rootEl;

        // 左上角：生命条、能量条、关卡进度
        Label lblHpVal;
        VisualElement hpFillEl;
        Label lblEnergyVal;
        VisualElement energyFillEl;
        Label lblStageTitle;
        Label lblStageCount;

        // 右下角：普攻大圆、一技能形态切、血包键
        Label lblAttackMain;
        Label lblAttackCost;
        VisualElement attackBtnEl;
        VisualElement skill1Btn;
        VisualElement skill2Btn;
        VisualElement skill3Btn;
        VisualElement medBtnEl;
        Label lblSkill1Form;
        readonly VisualElement[] formDots = new VisualElement[4];
        Label lblMedCount;
        VisualElement medHealFillEl;

        // 顶部提示横幅 + 炸弹/拆弹进度条 + 安装炸弹交互按钮
        VisualElement bannerBox;
        Label lblBanner;
        float bannerTimer;
        VisualElement bombPanel;
        Label lblBombTitle;
        VisualElement bombFillEl;
        VisualElement defuseWarnRow;
        VisualElement defuseFillEl;
        VisualElement plantBtnEl;

        // 脏标记缓存（避免每帧字符串分配）
        int cachedHp = -1;
        int cachedEnergy = -1;
        int cachedMedCount = -1;
        int cachedStage = -1;
        int cachedDist = -1;
        int cachedBombSec = -1;
        VaultState cachedVaultState = (VaultState)(-1);
        bool cachedAllCleared;
        bool boundFormEvents;
        bool boundStageEvents;

        void Start()
        {
            if (SceneManager.GetActiveScene().name == "MainMenu") return;
            BuildUi();
        }

        void OnDestroy()
        {
            UnbindEvents();
            ui?.Dispose();
            ui = null;
        }

        void Update()
        {
            if (rootEl == null) return;

            TryBindEvents();

            bool hide = (TacticalFullMap.Instance && TacticalFullMap.Instance.IsOpen)
                || (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused)
                || DeathScreenController.IsOpen;
            rootEl.style.display = hide ? DisplayStyle.None : DisplayStyle.Flex;
            if (hide) return;
            ApplyOnFootCombatVisibility();

            RefreshHpAndEnergy();
            RefreshHealBar();

            if (bannerTimer > 0f)
            {
                bannerTimer -= Time.deltaTime;
                if (bannerTimer <= 0f && bannerBox != null)
                    bannerBox.style.display = DisplayStyle.None;
            }
        }

        void TryBindEvents()
        {
            var fc = CombatFormController.Instance;
            if (fc && !boundFormEvents)
            {
                boundFormEvents = true;
                fc.OnFormChanged += HandleFormChanged;
                fc.OnEnergyChanged += HandleEnergyChanged;
                fc.OnMedpackChanged += HandleMedpackChanged;
                fc.OnStatusNotice += ShowBanner;
                HandleFormChanged(fc.CurrentForm);
                HandleEnergyChanged(fc.CurrentEnergy, fc.MaxEnergy);
                HandleMedpackChanged(fc.MedpackCount, fc.MaxMedpacks);
            }

            var st = StageCampaignManager.Instance;
            if (st && !boundStageEvents)
            {
                boundStageEvents = true;
                st.OnStageProgressChanged += HandleStageProgress;
                st.OnStageBanner += ShowBanner;
            }
        }

        void UnbindEvents()
        {
            var fc = CombatFormController.Instance;
            if (fc && boundFormEvents)
            {
                fc.OnFormChanged -= HandleFormChanged;
                fc.OnEnergyChanged -= HandleEnergyChanged;
                fc.OnMedpackChanged -= HandleMedpackChanged;
                fc.OnStatusNotice -= ShowBanner;
            }
            var st = StageCampaignManager.Instance;
            if (st && boundStageEvents)
            {
                st.OnStageProgressChanged -= HandleStageProgress;
                st.OnStageBanner -= ShowBanner;
            }
        }

        void HandleFormChanged(CombatForm form)
        {
            var fc = CombatFormController.Instance;
            float cost = fc ? fc.GetFormEnergyCost(form) : 0f;
            if (lblAttackMain != null) lblAttackMain.text = CombatFormController.GetFormLabel(form);
            if (lblAttackCost != null) lblAttackCost.text = cost <= 0f ? "不耗能" : $"-{cost:0} 能量";
            if (lblSkill1Form != null) lblSkill1Form.text = CombatFormController.GetFormLabel(form);

            Color formCol = form == CombatForm.Melee ? MintAccent
                : (form == CombatForm.Assault ? GoldAccent
                : (form == CombatForm.Heavy ? new Color(1f, 0.48f, 0.18f) : CyanAccent));
            if (attackBtnEl != null) SetBorder(attackBtnEl, 3f, formCol);

            for (int i = 0; i < 4; i++)
                if (formDots[i] != null)
                    formDots[i].style.backgroundColor = i == (int)form ? formCol : new Color(1f, 1f, 1f, 0.25f);
        }

        void HandleEnergyChanged(float cur, float max)
        {
            int ci = Mathf.RoundToInt(cur);
            if (cachedEnergy != ci)
            {
                cachedEnergy = ci;
                if (lblEnergyVal != null) lblEnergyVal.text = $"{ci} / {Mathf.RoundToInt(max)}";
            }
            if (energyFillEl != null && max > 0.1f)
                energyFillEl.style.width = Length.Percent(Mathf.Clamp01(cur / max) * 100f);
        }

        void HandleMedpackChanged(int cur, int max)
        {
            if (cachedMedCount != cur)
            {
                cachedMedCount = cur;
                if (lblMedCount != null) lblMedCount.text = cur.ToString();
            }
        }

        void HandleStageProgress(StageProgressSnapshot s)
        {
            int distInt = Mathf.RoundToInt(s.distanceToVault);
            int bombSec = Mathf.CeilToInt(s.bombTimeRemaining);

            if (cachedStage != s.stageNumber || cachedVaultState != s.vaultState
                || cachedDist != distInt || cachedBombSec != bombSec || cachedAllCleared != s.allCleared)
            {
                cachedStage = s.stageNumber;
                cachedVaultState = s.vaultState;
                cachedDist = distInt;
                cachedBombSec = bombSec;
                cachedAllCleared = s.allCleared;

                if (lblStageTitle != null) lblStageTitle.text = s.stageTitle;
                if (lblStageCount != null)
                {
                    if (s.allCleared) lblStageCount.text = "钥匙已到手！";
                    else if (s.vaultState == VaultState.Locked) lblStageCount.text = $"铁门 {distInt}m";
                    else if (s.vaultState == VaultState.BombArmed) lblStageCount.text = $"引爆 {bombSec}s";
                    else if (s.vaultState == VaultState.GateBreached) lblStageCount.text = $"拿钥匙 {distInt}m";
                    else lblStageCount.text = "已通关";
                }
                if (lblBombTitle != null && s.vaultState == VaultState.BombArmed)
                    lblBombTitle.text = $"C4 炸弹引爆倒计时  {bombSec} 秒";
            }

            if (bombPanel != null)
            {
                bool armed = s.vaultState == VaultState.BombArmed && !s.allCleared;
                bombPanel.style.display = armed ? DisplayStyle.Flex : DisplayStyle.None;
                if (armed)
                {
                    if (bombFillEl != null) bombFillEl.style.width = Length.Percent(s.bombProgress * 100f);
                    if (defuseWarnRow != null) defuseWarnRow.style.display = s.isEnemyDefusing ? DisplayStyle.Flex : DisplayStyle.None;
                    if (defuseFillEl != null) defuseFillEl.style.width = Length.Percent(s.defuseProgress * 100f);
                }
            }

            if (plantBtnEl != null)
                plantBtnEl.style.display = s.canPlantBomb && !s.allCleared ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void ShowBanner(string msg)
        {
            if (bannerBox == null || lblBanner == null || string.IsNullOrEmpty(msg)) return;
            lblBanner.text = msg;
            bannerBox.style.display = DisplayStyle.Flex;
            bannerTimer = 3.6f;
        }

        void RefreshHpAndEnergy()
        {
            var hc = MatchContext.GetPlayerHealth();
            if (hc && hc.MaxHealth > 0.1f)
            {
                int hpInt = hc.IsAlive ? Mathf.CeilToInt(hc.CurrentHealth) : 0;
                float frac = Mathf.Clamp01(hc.CurrentHealth / hc.MaxHealth);
                if (cachedHp != hpInt)
                {
                    cachedHp = hpInt;
                    if (lblHpVal != null) lblHpVal.text = $"{hpInt} / {Mathf.RoundToInt(hc.MaxHealth)}";
                }
                if (hpFillEl != null)
                {
                    hpFillEl.style.width = Length.Percent(frac * 100f);
                    hpFillEl.style.backgroundColor = frac > 0.35f ? MintAccent : MedRed;
                }
            }
        }

        void RefreshHealBar()
        {
            var fc = CombatFormController.Instance;
            if (medHealFillEl != null && fc)
                medHealFillEl.style.width = Length.Percent(fc.IsHealing ? fc.HealProgress * 100f : 0f);
        }

        // ==================== 构建 UI Toolkit 界面 ====================

        void BuildUi()
        {
            ui = new UiDocumentHandle("ActionSkillHUD_UIDocument", 65, 48, alwaysScaleWithScreen: true);
            rootEl = ui.Root;

            BuildTopLeftBars(rootEl);
            BuildBottomRightMobaWheel(rootEl);
            BuildVaultBombUi(rootEl);
            BuildBanner(rootEl);
        }

        void BuildTopLeftBars(VisualElement root)
        {
            var panel = new VisualElement();
            panel.style.position = Position.Absolute;
            panel.style.left = 22;
            panel.style.top = 18;
            panel.style.width = 270;
            panel.style.paddingLeft = 12; panel.style.paddingRight = 12;
            panel.style.paddingTop = 10; panel.style.paddingBottom = 10;
            panel.style.backgroundColor = BgDark;
            SetBorder(panel, 1f, new Color(1f, 1f, 1f, 0.20f));
            SetRadius(panel, 6);
            panel.pickingMode = PickingMode.Ignore;
            root.Add(panel);

            string pName = GameSettingsManager.Instance ? GameSettingsManager.Instance.PlayerName : "玩家01";
            string charName = GameSettingsManager.Instance ? GameSettingsManager.Instance.SelectedCharacterName : "干员01";
            var nameLbl = MakeLabel($"{pName}  ·  {charName}", 14, Color.white, true);
            nameLbl.style.marginBottom = 8;
            panel.Add(nameLbl);

            // 1. 生命条 (HP)
            panel.Add(MakeBarRow("生命 HP", "500 / 500", MintAccent, 10, out lblHpVal, out hpFillEl));

            // 2. 能量条 (EN 0~1500)
            var enWrap = MakeBarRow("能量 EN", "1500 / 1500", CyanAccent, 10, out lblEnergyVal, out energyFillEl);
            enWrap.style.marginTop = 7;
            panel.Add(enWrap);

            // 3. 关卡进度条卡
            var stageRow = new VisualElement();
            stageRow.style.marginTop = 9;
            stageRow.style.paddingTop = 7;
            stageRow.style.borderTopWidth = 1;
            stageRow.style.borderTopColor = new Color(1f, 1f, 1f, 0.14f);
            stageRow.style.flexDirection = FlexDirection.Row;
            stageRow.style.justifyContent = Justify.SpaceBetween;
            stageRow.style.alignItems = Align.Center;
            stageRow.pickingMode = PickingMode.Ignore;
            lblStageTitle = MakeLabel("第 1 关 · 南城区清剿", 12, GoldAccent, true);
            lblStageCount = MakeLabel("剩余敌人 --", 12, Color.white, true);
            stageRow.Add(lblStageTitle);
            stageRow.Add(lblStageCount);
            panel.Add(stageRow);
        }

        VisualElement MakeBarRow(string title, string initVal, Color fillCol, float barH, out Label valLbl, out VisualElement fillEl)
        {
            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.style.flexDirection = FlexDirection.Row;
            top.style.justifyContent = Justify.SpaceBetween;
            top.style.marginBottom = 3;
            top.Add(MakeLabel(title, 12, TextMuted, true));
            valLbl = MakeLabel(initVal, 12, Color.white, true);
            top.Add(valLbl);
            wrap.Add(top);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.height = barH;
            track.style.backgroundColor = new Color(1f, 1f, 1f, 0.14f);
            SetRadius(track, 3);
            track.style.overflow = Overflow.Hidden;

            fillEl = new VisualElement { pickingMode = PickingMode.Ignore };
            fillEl.style.height = Length.Percent(100);
            fillEl.style.width = Length.Percent(100);
            fillEl.style.backgroundColor = fillCol;
            track.Add(fillEl);
            wrap.Add(track);
            return wrap;
        }

        void BuildBottomRightMobaWheel(VisualElement root)
        {
            // 1. 普攻大圆（半径扩大一倍，右/下边距与触屏命中区一致）
            attackBtnEl = MakeCircleBtn(208, 24, 22, new Color(0.08f, 0.11f, 0.15f, 0.84f), GoldAccent, 3f);
            lblAttackMain = MakeLabel("突击", 32, Color.white, true);
            lblAttackCost = MakeLabel("-1 能量", 18, GoldAccent, true);
            attackBtnEl.Add(lblAttackMain);
            attackBtnEl.Add(lblAttackCost);
            attackBtnEl.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (Application.isMobilePlatform) return;
                if (CombatFormController.Instance) CombatFormController.Instance.SetAttackHeld(true);
                evt.StopPropagation();
            });
            attackBtnEl.RegisterCallback<PointerUpEvent>(_ =>
            {
                if (Application.isMobilePlatform) return;
                if (CombatFormController.Instance) CombatFormController.Instance.SetAttackHeld(false);
            });
            attackBtnEl.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (Application.isMobilePlatform) return;
                if (CombatFormController.Instance) CombatFormController.Instance.SetAttackHeld(false);
            });
            root.Add(attackBtnEl);

            // 2. 一技能小圆（左下弧位：切换四形态，快捷键 Q）
            skill1Btn = MakeCircleBtn(140, 252, 22, new Color(0.07f, 0.13f, 0.17f, 0.86f), CyanAccent, 2f);
            var skill1 = skill1Btn;
            skill1.Add(MakeLabel("一技能 [Q]", 16, CyanAccent, true));
            lblSkill1Form = MakeLabel("突击", 22, Color.white, true);
            skill1.Add(lblSkill1Form);

            var dotRow = new VisualElement { pickingMode = PickingMode.Ignore };
            dotRow.style.flexDirection = FlexDirection.Row;
            dotRow.style.marginTop = 3;
            for (int i = 0; i < 4; i++)
            {
                var d = new VisualElement { pickingMode = PickingMode.Ignore };
                d.style.width = 6; d.style.height = 6;
                SetRadius(d, 3);
                d.style.marginLeft = 2; d.style.marginRight = 2;
                d.style.backgroundColor = new Color(1f, 1f, 1f, 0.25f);
                formDots[i] = d;
                dotRow.Add(d);
            }
            skill1.Add(dotRow);
            skill1.RegisterCallback<ClickEvent>(evt =>
            {
                if (Application.isMobilePlatform) return;
                if (CombatFormController.Instance) CombatFormController.Instance.CycleForm();
                evt.StopPropagation();
            });
            root.Add(skill1);

            // 3. 二技能小圆（左上弧位：试用角色暂留空圆圈）
            skill2Btn = MakeCircleBtn(132, 216, 170, new Color(0.06f, 0.08f, 0.11f, 0.62f), new Color(1f, 1f, 1f, 0.28f), 1.5f);
            var skill2 = skill2Btn;
            skill2.Add(MakeLabel("二技能", 18, TextMuted, true));
            skill2.Add(MakeLabel("空", 16, new Color(1f, 1f, 1f, 0.45f), false));
            root.Add(skill2);

            // 4. 三技能小圆（正上弧位：试用角色暂留空圆圈）
            skill3Btn = MakeCircleBtn(132, 88, 244, new Color(0.06f, 0.08f, 0.11f, 0.62f), new Color(1f, 1f, 1f, 0.28f), 1.5f);
            var skill3 = skill3Btn;
            skill3.Add(MakeLabel("三技能", 18, TextMuted, true));
            skill3.Add(MakeLabel("空", 16, new Color(1f, 1f, 1f, 0.45f), false));
            root.Add(skill3);

            // 5. 蜂医式自我治疗血包按键（右手拇指顺手位置，带醒目数量角标 + 治疗进度条，快捷键 E）
            medBtnEl = MakeCircleBtn(124, 406, 22, new Color(0.16f, 0.06f, 0.07f, 0.88f), MedRed, 2f);
            var medBtn = medBtnEl;
            medBtn.Add(MakeLabel("✚", 36, MedRed, true));
            medBtn.Add(MakeLabel("血包 [E]", 16, Color.white, true));

            // 数量角标
            var badge = new VisualElement { pickingMode = PickingMode.Ignore };
            badge.style.position = Position.Absolute;
            badge.style.right = -2; badge.style.top = -2;
            badge.style.width = 22; badge.style.height = 22;
            SetRadius(badge, 11);
            badge.style.backgroundColor = MedRed;
            SetBorder(badge, 1.5f, Color.white);
            badge.style.alignItems = Align.Center;
            badge.style.justifyContent = Justify.Center;
            lblMedCount = MakeLabel("3", 12, Color.white, true);
            badge.Add(lblMedCount);
            medBtn.Add(badge);

            // 治疗中底部读条
            var healTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            healTrack.style.position = Position.Absolute;
            healTrack.style.left = 8; healTrack.style.right = 8; healTrack.style.bottom = 5;
            healTrack.style.height = 4;
            healTrack.style.backgroundColor = new Color(1f, 1f, 1f, 0.18f);
            SetRadius(healTrack, 2);
            medHealFillEl = new VisualElement { pickingMode = PickingMode.Ignore };
            medHealFillEl.style.height = Length.Percent(100);
            medHealFillEl.style.width = Length.Percent(0);
            medHealFillEl.style.backgroundColor = MintAccent;
            healTrack.Add(medHealFillEl);
            medBtn.Add(healTrack);

            medBtn.RegisterCallback<ClickEvent>(evt =>
            {
                if (Application.isMobilePlatform) return;
                if (CombatFormController.Instance) CombatFormController.Instance.TryUseMedpack();
                evt.StopPropagation();
            });
            root.Add(medBtn);
        }

        void ApplyOnFootCombatVisibility()
        {
            var shown = VehicleController.ActiveVehicle == null ? DisplayStyle.Flex : DisplayStyle.None;
            if (attackBtnEl != null) attackBtnEl.style.display = shown;
            if (skill1Btn != null) skill1Btn.style.display = shown;
            if (skill2Btn != null) skill2Btn.style.display = shown;
            if (skill3Btn != null) skill3Btn.style.display = shown;
            if (medBtnEl != null) medBtnEl.style.display = shown;
        }

        void BuildVaultBombUi(VisualElement root)
        {
            // 1. 顶部中央：炸弹倒计时 + 守卫拆弹红色警报条
            bombPanel = new VisualElement { pickingMode = PickingMode.Ignore };
            bombPanel.style.position = Position.Absolute;
            bombPanel.style.left = Length.Percent(50);
            bombPanel.style.marginLeft = -180;
            bombPanel.style.top = 132;
            bombPanel.style.width = 360;
            bombPanel.style.paddingLeft = 14; bombPanel.style.paddingRight = 14;
            bombPanel.style.paddingTop = 8; bombPanel.style.paddingBottom = 8;
            bombPanel.style.backgroundColor = new Color(0.06f, 0.08f, 0.11f, 0.86f);
            SetBorder(bombPanel, 1.5f, GoldAccent);
            SetRadius(bombPanel, 6);
            bombPanel.style.display = DisplayStyle.None;

            lblBombTitle = MakeLabel("C4 炸弹引爆倒计时  25 秒", 14, GoldAccent, true);
            lblBombTitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            bombPanel.Add(lblBombTitle);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.height = 10;
            track.style.marginTop = 5;
            track.style.backgroundColor = new Color(1f, 1f, 1f, 0.14f);
            SetRadius(track, 5);
            bombFillEl = new VisualElement { pickingMode = PickingMode.Ignore };
            bombFillEl.style.height = Length.Percent(100);
            bombFillEl.style.width = Length.Percent(0);
            bombFillEl.style.backgroundColor = GoldAccent;
            SetRadius(bombFillEl, 5);
            track.Add(bombFillEl);
            bombPanel.Add(track);

            defuseWarnRow = new VisualElement { pickingMode = PickingMode.Ignore };
            defuseWarnRow.style.marginTop = 6;
            defuseWarnRow.style.display = DisplayStyle.None;
            var warnLbl = MakeLabel("警告：敌军守卫正在拆弹！立即击退！", 12, MedRed, true);
            warnLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            defuseWarnRow.Add(warnLbl);
            var defTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            defTrack.style.height = 8;
            defTrack.style.marginTop = 3;
            defTrack.style.backgroundColor = new Color(1f, 0.2f, 0.2f, 0.20f);
            SetRadius(defTrack, 4);
            defuseFillEl = new VisualElement { pickingMode = PickingMode.Ignore };
            defuseFillEl.style.height = Length.Percent(100);
            defuseFillEl.style.width = Length.Percent(0);
            defuseFillEl.style.backgroundColor = MedRed;
            SetRadius(defuseFillEl, 4);
            defTrack.Add(defuseFillEl);
            defuseWarnRow.Add(defTrack);
            bombPanel.Add(defuseWarnRow);
            root.Add(bombPanel);

            // 2. 底部中央：靠近铁门时弹出的醒目“安装炸弹”按键（手机直接点，PC 按 F 或点都可以）
            plantBtnEl = new VisualElement();
            plantBtnEl.style.position = Position.Absolute;
            plantBtnEl.style.left = Length.Percent(50);
            plantBtnEl.style.marginLeft = -105;
            plantBtnEl.style.bottom = 118;
            plantBtnEl.style.width = 210;
            plantBtnEl.style.height = 52;
            plantBtnEl.style.backgroundColor = new Color(0.95f, 0.56f, 0.08f, 0.94f);
            SetBorder(plantBtnEl, 2f, Color.white);
            SetRadius(plantBtnEl, 26);
            plantBtnEl.style.alignItems = Align.Center;
            plantBtnEl.style.justifyContent = Justify.Center;
            plantBtnEl.style.display = DisplayStyle.None;
            string plantTxt = Application.isMobilePlatform ? "安装炸弹（炸开铁门）" : "[F] 安装炸弹（炸开铁门）";
            plantBtnEl.Add(MakeLabel(plantTxt, 15, Color.white, true));
            plantBtnEl.RegisterCallback<ClickEvent>(evt =>
            {
                if (StageCampaignManager.Instance) StageCampaignManager.Instance.TryPlantBombOnActiveVault();
                evt.StopPropagation();
            });
            root.Add(plantBtnEl);
        }

        void BuildBanner(VisualElement root)
        {
            bannerBox = new VisualElement { pickingMode = PickingMode.Ignore };
            bannerBox.style.position = Position.Absolute;
            bannerBox.style.left = Length.Percent(50);
            bannerBox.style.marginLeft = -240;
            bannerBox.style.top = 78;
            bannerBox.style.width = 480;
            bannerBox.style.paddingLeft = 18; bannerBox.style.paddingRight = 18;
            bannerBox.style.paddingTop = 9; bannerBox.style.paddingBottom = 9;
            bannerBox.style.backgroundColor = new Color(0.05f, 0.08f, 0.11f, 0.88f);
            SetBorder(bannerBox, 1.5f, GoldAccent);
            SetRadius(bannerBox, 6);
            bannerBox.style.alignItems = Align.Center;
            bannerBox.style.display = DisplayStyle.None;
            lblBanner = MakeLabel("", 15, GoldAccent, true);
            bannerBox.Add(lblBanner);
            root.Add(bannerBox);
        }

        VisualElement MakeCircleBtn(float diameter, float right, float bottom, Color bg, Color border, float borderW)
            => UiKit.CircleButton(diameter, right, bottom, bg, border, borderW);

        Label MakeLabel(string txt, int size, Color col, bool bold)
            => UiKit.Label(txt, size, col, ui != null ? ui.SdfFont : null, bold);

        static void SetRadius(VisualElement ve, float r) => UiKit.SetRadius(ve, r);
        static void SetBorder(VisualElement ve, float w, Color c) => UiKit.SetBorder(ve, w, c);
    }
}
