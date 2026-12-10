using System;
using System.Collections.Generic;
using UnityEngine;
using Battlefield3D.Combat;
using Battlefield3D.Match;

/* Unity host for the C++ match (bfsim.dll).
   Open this folder as a Unity project and press Play.
   The sim keeps the original right-handed coordinates; this script mirrors Z into Unity. */
public class BattlefieldGame : MonoBehaviour
{
    static readonly string[] MapName = { "老城巷弄", "居民小区", "住宅小院" };
    static readonly string[] MapModel = { "Models/alley", "Models/block", "Models/yard" };
    static readonly string[] GunZh = { "M416", "SMG", "AWM", "SCAR-L", "UZI", "UMP", "P90", "Groza", "Kar98k" };
    static readonly string[] GunAsset = { "Guns/m416", "Guns/smg", "Guns/awm", "Guns/scarl", "Guns/uzi", "Guns/ump", "Guns/p90", "Guns/groza", "Guns/kar98k" };
    static readonly string[] GunName = {
        "M416 突击步枪", "SMG 冲锋枪", "AWM 狙击步枪", "SCAR-L 突击步枪", "UZI 冲锋枪",
        "UMP 冲锋枪", "P90 冲锋枪", "Groza 突击步枪", "Kar98k 狙击枪"
    };
    static readonly string[] OpticZh = { "红点", "3倍", "4倍", "8倍" };
    static readonly string[] ItemName = { "医疗包", "弹药箱", "红点瞄准镜" };
    static readonly string[] AllyName = { "阿雷", "卡缇" };

    bool ready;
    string fail;
    int mapId;
    int minutes = 3;
    int gun0;
    int epoch = -1;
    int solidCount;
    int actorCount;
    uint seed = 1;
    bool match;
    BfFrame frame;
    float fps = 60f;

    Camera cam;
    PlayerInput playerInput;
    PlayerLook playerLook;
    PlayerMovement playerMove;
    PerspectiveController playerPerspective;
    WeaponController playerWeapons;
    CombatHud playerHud;

    bool externalControlActive;
    bool useUnityGroundLocomotion;
    HealthComponent playerHealth;
    CharacterController playerCharCtrl;
    float unityYawDeg;
    float unityPitchDeg;
    float unityVelY;
    bool unityCrouched;

    public static BattlefieldGame Instance { get; private set; }
    public BfFrame CurrentFrame => frame;
    public bool IsMatchRunning => match && ready;

    public void SetExternalControl(bool active)
    {
        externalControlActive = active;
    }

    // 空中镜头 → 地面镜头的平滑过渡（落地 / 下车时不强行切视角）
    const float CamBlendTime = 0.8f;
    float camBlendT = 1f;
    Vector3 camBlendFromPos;
    Quaternion camBlendFromRot;

    public void TeleportPlayerToGround(Vector3 worldPos, float yawDeg, float pitchDeg = 0f, bool blendCamera = false)
    {
        useUnityGroundLocomotion = true;
        unityYawDeg = yawDeg;
        unityPitchDeg = pitchDeg;
        if (blendCamera && cam)
        {
            camBlendFromPos = cam.transform.position;
            camBlendFromRot = cam.transform.rotation;
            camBlendT = 0f;
        }
        unityVelY = -1f;
        unityCrouched = false;
        vaulting = false;
        if (playerPerspective)
        {
            if (!playerCharCtrl) playerCharCtrl = playerPerspective.GetComponent<CharacterController>();
            if (playerCharCtrl) playerCharCtrl.enabled = false;
            playerPerspective.transform.position = worldPos;
            playerPerspective.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            if (playerCharCtrl) playerCharCtrl.enabled = true;
        }
    }
    public int CopyActorsSnapshot(BfActor[] dst)
    {
        if (dst == null || actorCount <= 0) return 0;
        int n = Mathf.Min(actorCount, dst.Length);
        Array.Copy(actorBuf, dst, n);
        return n;
    }
    struct ActorView
    {
        public Transform tr;
        public SoldierAnim anim;
        public Transform gunTr;
    }

    GameObject groundGo;
    Transform viewGun;
    int viewWeapon = -999;
    Transform worldRoot;
    Terrain townTerrain;
    readonly Dictionary<int, ActorView> actors = new Dictionary<int, ActorView>();
    readonly HashSet<int> scratchIdSet = new HashSet<int>();
    readonly List<int> scratchRemoveIds = new List<int>();
    BfSolid[] solids = new BfSolid[8192];
    BfActor[] actorBuf = new BfActor[160];
    BfEvent[] eventBuf = new BfEvent[128];
    Texture2D pixel;
    Texture2D scopeTex;
    AudioSource audioSrc;
    AudioClip clipGun, clipSniper, clipHit, clipHurt, clipBoom;

    struct FloatText { public Vector3 p; public string text; public float t; public bool head; }
    struct Flash { public GameObject go; public MeshRenderer pooled; public float t, life; public Vector3 vel; }
    readonly List<FloatText> floats = new List<FloatText>();
    readonly List<Flash> flashes = new List<Flash>();
    readonly List<string> feed = new List<string>();
    GUIStyle guiTitleStyle, guiBodyStyle, guiSmallStyle, guiShadowStyle, guiBigStyle;

    static bool bootRegistered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!bootRegistered)
        {
            bootRegistered = true;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }
        EnsureBootForScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        EnsureBootForScene(scene);
    }

    static void EnsureBootForScene(UnityEngine.SceneManagement.Scene scene)
    {
        if (scene.name == "MainMenu" || scene.name == "CharacterSelect") return;
        if (scene.name == "TownMap_Whitebox")
        {
            // 只禁用旧 PC 步行脚本本身，严禁 SetActive(false) 关掉场景中的 Player 本体（否则安卓端找不到 Player 无法移动）
            foreach (var walker in UnityEngine.Object.FindObjectsByType<TownPlayDriver>(FindObjectsSortMode.None))
            {
                walker.enabled = false;
                var extraCam = walker.GetComponentInChildren<Camera>(true);
                if (extraCam) extraCam.gameObject.SetActive(false);
            }
        }
        if (FindFirstObjectByType<BattlefieldGame>() != null) return;
        var go = new GameObject("Battlefield3D");
        go.AddComponent<BattlefieldGame>();
    }

    void Awake()
    {
        Instance = this;
        pixel = new Texture2D(1, 1);
        pixel.SetPixel(0, 0, Color.white);
        pixel.Apply();
        scopeTex = MakeScope();
        clipGun = MakeNoise(0.09f, 1800f, 0.35f);
        clipSniper = MakeNoise(0.22f, 420f, 0.5f);
        clipHit = MakeNoise(0.05f, 900f, 0.2f);
        clipHurt = MakeNoise(0.12f, 180f, 0.4f);
        clipBoom = MakeNoise(0.28f, 90f, 0.55f);

        cam = new GameObject("Camera").AddComponent<Camera>();
        cam.transform.SetParent(transform, false);
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 900f;
        cam.fieldOfView = 74f;
        Battlefield3D.Core.MatchContext.RegisterCamera(cam);
        audioSrc = cam.gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 0f;

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(48f, -38f, 0f);
        var fill = new GameObject("Fill").AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.transform.rotation = Quaternion.Euler(12f, 148f, 0f);
        fill.color = new Color(0.62f, 0.72f, 0.88f);
        fill.intensity = TownScene() || PortScene() ? 0.12f : 0.38f;
        fill.shadows = LightShadows.None;
        VisualLook.Apply(cam, sun);
        if (!TownScene() && !PortScene()) cam.gameObject.AddComponent<CameraGrade>();
        EnsurePlayer();
        var probe = new GameObject("SkyProbe").AddComponent<ReflectionProbe>();
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
        probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
        probe.resolution = 128;
        probe.size = new Vector3(90f, 40f, 90f);
        probe.center = Vector3.zero;
        probe.transform.SetParent(transform, false);
        probe.transform.position = new Vector3(0f, 8f, 0f);
        probe.RenderProbe();

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        groundGo = ground;
        ground.transform.SetParent(transform, false);
        ground.transform.localScale = new Vector3(120f, 1f, 120f);
        VisualLook.PaintGround(ground);
        Destroy(ground.GetComponent<Collider>());
        if (TownScene() || PortScene()) ground.SetActive(false);

        if (Application.isMobilePlatform)
        {
            // 安卓/iOS 真机无 Windows x64 bfsim_v2.dll，直接走纯 Unity CharacterController 地面移动
            ready = true;
            match = true;
            useUnityGroundLocomotion = true;
            frame.state = Bf.StatePlay;
            frame.hp = 100f;
            frame.maxHp = 100f;
            fail = null;
        }
        else
        {
            try
            {
                if (BfNative.bf_frame_size() != System.Runtime.InteropServices.Marshal.SizeOf(typeof(BfFrame))
                    || BfNative.bf_actor_size() != System.Runtime.InteropServices.Marshal.SizeOf(typeof(BfActor))
                    || BfNative.bf_solid_size() != System.Runtime.InteropServices.Marshal.SizeOf(typeof(BfSolid))
                    || BfNative.bf_event_size() != System.Runtime.InteropServices.Marshal.SizeOf(typeof(BfEvent))
                    || BfNative.bf_input_size() != System.Runtime.InteropServices.Marshal.SizeOf(typeof(BfInput)))
                    fail = "bfsim.dll 和 C# 结构体大小不一致，请重新编译原生库。";
                else ready = true;
            }
            catch (DllNotFoundException)
            {
                // 找不到原生库时自动兜底纯 Unity 移动，保证任何平台都能直接游玩
                ready = true;
                match = true;
                useUnityGroundLocomotion = true;
                frame.state = Bf.StatePlay;
                frame.hp = 100f;
                frame.maxHp = 100f;
                fail = null;
            }
            catch (Exception e)
            {
                fail = "加载 bfsim.dll 失败：" + e.Message;
            }
        }
    }

    void Start()
    {
        // 进入战斗场景后桌面端与移动端一律自动开局，不再弹出多余的局内“开始游戏”界面
        if (ready && (!match || frame.state == 0))
            StartMatch();
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        fps = Mathf.Lerp(fps, dt > 0.0001f ? 1f / dt : fps, 0.1f);
        if (!ready || !match) return;

        var input = new BfInput();
        bool uiBlocking = (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused)
            || (playerHud && playerHud.IsFullMapOpen)
            || (TacticalFullMap.Instance && TacticalFullMap.Instance.IsOpen)
            || Battlefield3D.UI.DeathScreenController.IsOpen;

        if (externalControlActive)
        {
            bool extLocked = frame.state == Bf.StatePlay && !uiBlocking;
            Cursor.lockState = extLocked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !extLocked;
            TickFx(dt);
            return;
        }

        if (useUnityGroundLocomotion && playerPerspective)
        {
            bool mobile = Application.isMobilePlatform || Battlefield3D.Core.InputRouter.IsMobileActive;
            bool allowCtrl = !uiBlocking && (mobile || Cursor.lockState == CursorLockMode.Locked);
            TickUnityGroundLocomotion(dt, allowCtrl);
            TickFx(dt);
            if (!mobile)
            {
                bool uLocked = frame.state == Bf.StatePlay && !uiBlocking;
                Cursor.lockState = uLocked ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !uLocked;
            }
            return;
        }

        bool live = frame.state == Bf.StatePlay && !uiBlocking;
        if (live && Cursor.lockState == CursorLockMode.Locked)
        {
            var cmd = playerInput.Read(true);
            playerLook.WriteLook(cmd, ref input);
            input.keys |= cmd.moveKeys;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                input.keys |= Bf.KeyShift;
            if (playerMove) playerMove.Push(playerLook);
            input.fireHeld = Input.GetMouseButton(0) ? 1 : 0;
            if (Input.GetMouseButtonDown(0)) input.actions |= Bf.ActFire;
            if (Input.GetMouseButtonDown(1)) input.actions |= Bf.ActAim;
            if (Input.GetKeyDown(KeyCode.R)) input.actions |= Bf.ActReload;
            if (Input.GetKeyDown(KeyCode.Alpha1)) input.actions |= Bf.ActSlot0;
            if (Input.GetKeyDown(KeyCode.Alpha2)) input.actions |= Bf.ActSlot1;
            if (Input.GetKeyDown(KeyCode.F)) input.actions |= Bf.ActPickup;
            if (Input.GetKeyDown(KeyCode.Alpha4)) input.actions |= Bf.ActMed;
            if (Input.GetKeyDown(KeyCode.Alpha5)) input.actions |= Bf.ActAmmo;
            if (Input.GetKeyDown(KeyCode.Alpha6)) input.actions |= Bf.ActSight;
            if (Input.GetKeyDown(KeyCode.G)) input.actions |= Bf.ActGrenade;
        }
        if (PauseMenuController.Instance == null && Input.GetKeyDown(KeyCode.Escape) && (frame.state == Bf.StatePlay || frame.state == Bf.StatePause))
            input.actions |= Bf.ActPause;

        BfNative.bf_tick(dt, ref input);
        BfNative.bf_get_frame(out frame);
        if (frame.epoch != epoch) RebuildWorld();
        SyncActors();
        DrainEvents();
        PoseCamera();
        PoseGun();
        TickFx(dt);

        bool locked = frame.state == Bf.StatePlay && !uiBlocking;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void TickUnityGroundLocomotion(float dt, bool allowInput)
    {
        if (!playerCharCtrl) playerCharCtrl = playerPerspective.GetComponent<CharacterController>();
        var cc = playerCharCtrl;
        if (!cc) return;
        if (!playerHealth) playerHealth = playerPerspective.GetComponent<HealthComponent>();
        bool dead = playerHealth && !playerHealth.IsAlive;

        var inp = Battlefield3D.Core.InputRouter.Current;
        float sens = Battlefield3D.Core.GameSettingsManager.Instance ? Battlefield3D.Core.GameSettingsManager.Instance.LookSensitivity : 1f;
        if (allowInput)
        {
            Vector2 look = inp.GetLookDelta();
            unityYawDeg += look.x * 3.6f * sens;
            unityPitchDeg = Mathf.Clamp(unityPitchDeg - look.y * 3.1f * sens, -82f, 82f);
        }

        Vector3 fwd = Quaternion.Euler(0f, unityYawDeg, 0f) * Vector3.forward;
        Vector3 right = Quaternion.Euler(0f, unityYawDeg, 0f) * Vector3.right;
        Vector3 wish = Vector3.zero;
        bool canAct = allowInput && !dead;
        if (canAct)
        {
            Vector2 mv = inp.GetMoveAxis();
            wish = fwd * mv.y + right * mv.x;
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            if (inp.GetCrouchDown()) unityCrouched = !unityCrouched;
        }

        if (vaulting)
        {
            TickVault(cc, dt);
        }
        else
        {
            bool sprint = canAct && inp.IsSprintHeld() && wish.sqrMagnitude > 0.01f && !unityCrouched;
            float speed = unityCrouched ? 2.6f : (sprint ? 8.0f : 5.2f);
            if (cc.isGrounded)
            {
                if (unityVelY < 0f) unityVelY = -2f;
                if (canAct && inp.GetJumpDown() && !unityCrouched && !TryStartVault(cc, fwd, wish))
                    unityVelY = 6.5f;
            }
            else
            {
                unityVelY -= 16f * dt;
            }

            if (!vaulting)
            {
                Vector3 move = wish * speed + Vector3.up * unityVelY;
                cc.Move(move * dt);
            }
        }

        float fov = CombatFormController.Instance ? CombatFormController.Instance.TargetFov
            : (playerWeapons ? playerWeapons.TargetFov : 74f);
        playerPerspective.ApplyCamera(cam, playerPerspective.transform.position, unityYawDeg, unityPitchDeg, unityCrouched, fov);
        if (camBlendT < 1f)
        {
            camBlendT = Mathf.Min(1f, camBlendT + dt / CamBlendTime);
            float k = Mathf.SmoothStep(0f, 1f, camBlendT);
            cam.transform.position = Vector3.Lerp(camBlendFromPos, cam.transform.position, k);
            cam.transform.rotation = Quaternion.Slerp(camBlendFromRot, cam.transform.rotation, k);
        }
    }

    // ---------- 翻越 / 攀爬：面朝 0.35~1.7m 高的窗台、矮墙或箱体时按跳跃键触发 ----------
    const float VaultMinH = 0.35f, VaultMaxH = 1.7f;
    static readonly float[] VaultProbeHeights = { 0.45f, 0.85f, 1.25f };
    bool vaulting;
    float vaultT, vaultDur, vaultTopY;
    Vector3 vaultFrom, vaultTo;
    readonly RaycastHit[] vaultHits = new RaycastHit[12];
    readonly Collider[] vaultOverlap = new Collider[12];

    public bool IsVaulting => vaulting;
    public float VaultProgress => vaulting ? Mathf.Clamp01(vaultT / Mathf.Max(0.01f, vaultDur)) : 0f;

    bool VaultRay(Vector3 origin, Vector3 dir, float len, out RaycastHit best)
    {
        best = default;
        float bestD = float.MaxValue;
        Transform self = playerPerspective.transform;
        int n = Physics.RaycastNonAlloc(origin, dir, vaultHits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = vaultHits[i];
            if (h.collider.transform.IsChildOf(self) || h.distance >= bestD) continue;
            bestD = h.distance;
            best = h;
        }
        return bestD < float.MaxValue;
    }

    bool VaultBlocked(Vector3 c, float r)
    {
        Transform self = playerPerspective.transform;
        int n = Physics.OverlapSphereNonAlloc(c, r, vaultOverlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (!vaultOverlap[i].transform.IsChildOf(self)) return true;
        return false;
    }

    bool TryStartVault(CharacterController cc, Vector3 facing, Vector3 wish)
    {
        Vector3 dir = wish.sqrMagnitude > 0.04f ? wish.normalized : facing;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return false;
        dir.Normalize();
        Vector3 feet = playerPerspective.transform.position;
        float reach = cc.radius + 0.75f;

        // 1. 前方膝/腰/胸三个高度找最近的障碍面
        bool found = false;
        RaycastHit face = default;
        for (int i = 0; i < VaultProbeHeights.Length; i++)
        {
            if (VaultRay(feet + Vector3.up * VaultProbeHeights[i], dir, reach, out var h) && (!found || h.distance < face.distance))
            {
                if (Mathf.Abs(h.normal.y) > 0.5f) continue;
                face = h;
                found = true;
            }
        }
        if (!found) return false;

        // 2. 自上而下探测障碍顶面高度
        Vector3 edge = face.point + dir * 0.12f;
        edge.y = feet.y + VaultMaxH + 0.45f;
        if (!VaultRay(edge, Vector3.down, VaultMaxH + 0.45f, out var top)) return false;
        float h0 = top.point.y - feet.y;
        if (h0 < VaultMinH || h0 > VaultMaxH || top.normal.y < 0.7f) return false;
        float topY = top.point.y;

        // 3. 顶面上方需有足够的翻越空间（窗洞、矮墙上方）
        for (float d = 0.1f; d <= 0.7f; d += 0.3f)
        {
            Vector3 p = face.point + dir * d;
            if (VaultBlocked(new Vector3(p.x, topY + 0.5f, p.z), 0.27f)) return false;
            if (VaultBlocked(new Vector3(p.x, topY + 1.05f, p.z), 0.27f)) return false;
        }

        // 4. 测量障碍厚度：窄墙/窗台 → 翻过去落到另一侧；宽平台 → 攀上顶面站立
        float depth = -1f;
        for (float d = 0.2f; d <= 1.3f; d += 0.15f)
        {
            Vector3 p = face.point + dir * d;
            if (!VaultRay(new Vector3(p.x, topY + 0.3f, p.z), Vector3.down, 0.45f, out var t) || Mathf.Abs(t.point.y - topY) > 0.18f)
            {
                depth = d;
                break;
            }
        }

        Vector3 land;
        if (depth > 0f)
        {
            Vector3 p = face.point + dir * (depth + cc.radius + 0.2f);
            if (!VaultRay(new Vector3(p.x, topY + 0.3f, p.z), Vector3.down, 4.5f, out var g)) return false;
            land = g.point;
        }
        else
        {
            land = face.point + dir * (cc.radius + 0.35f);
            land.y = topY;
        }

        // 5. 落点需能完整站下角色胶囊
        float r = cc.radius;
        for (float y = r + 0.08f; y < cc.height - r; y += r)
            if (VaultBlocked(land + Vector3.up * y, r * 0.92f)) return false;

        vaulting = true;
        vaultT = 0f;
        vaultDur = depth > 0f ? Mathf.Lerp(0.55f, 0.8f, Mathf.InverseLerp(VaultMinH, VaultMaxH, h0))
                              : Mathf.Lerp(0.5f, 0.95f, Mathf.InverseLerp(VaultMinH, VaultMaxH, h0));
        vaultFrom = feet;
        vaultTo = land + Vector3.up * 0.02f;
        vaultTopY = topY + 0.1f;
        unityVelY = 0f;
        cc.enabled = false;
        return true;
    }

    void TickVault(CharacterController cc, float dt)
    {
        vaultT += dt;
        float t = Mathf.Clamp01(vaultT / vaultDur);
        // 先撑手上提到顶面，再水平越过，最后下落到落点
        float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.9f, t));
        float y;
        if (t < 0.38f) y = Mathf.Lerp(vaultFrom.y, vaultTopY, Mathf.SmoothStep(0f, 1f, t / 0.38f));
        else if (t < 0.68f || vaultTo.y >= vaultTopY - 0.15f) y = Mathf.Lerp(vaultTopY, Mathf.Max(vaultTopY, vaultTo.y), Mathf.InverseLerp(0.38f, 1f, t));
        else y = Mathf.Lerp(vaultTopY, vaultTo.y, Mathf.InverseLerp(0.68f, 1f, t) * Mathf.InverseLerp(0.68f, 1f, t));
        Vector3 p = Vector3.Lerp(vaultFrom, vaultTo, s);
        p.y = y;
        if (t >= 1f) p = vaultTo;
        playerPerspective.transform.position = p;
        if (t >= 1f)
        {
            vaulting = false;
            cc.enabled = true;
            unityVelY = -2f;
        }
    }

    static bool TownScene()
    {
        return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "TownMap_Whitebox";
    }

    static bool PortScene()
    {
        return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "SaltlineTerminal";
    }

    void PushTownSolids()
    {
        var root = GameObject.Find("TownMap");
        if (!root) return;
        var found = new List<BfSolid>();
        var minorSolids = new List<BfSolid>();

        // 若使用原生 Terrain，先将地面、教堂高地、上山斜坡与环山支撑同步给 bfsim.dll，避免玩家掉到 Y=0
        var terrain = root.GetComponentInChildren<Terrain>(true);
        townTerrain = terrain;
        if (terrain)
            AppendTerrainSolids(terrain, found);

        foreach (var col in root.GetComponentsInChildren<BoxCollider>(true))
        {
            if (!col || !col.enabled) continue;
            string colName = col.gameObject.name;
            if (colName.StartsWith("Foundation") || colName.StartsWith("Glass") || colName.StartsWith("rock_") || colName.StartsWith("stone_")) continue;
            Vector3 center = col.transform.TransformPoint(col.center);
            Vector3 size = Vector3.Scale(col.size, col.transform.lossyScale);
            size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            if (size.x < 0.05f || size.y < 0.05f || size.z < 0.05f) continue;
            Vector3 fwd = col.transform.forward;
            float horiz = new Vector2(fwd.x, fwd.z).magnitude;
            var solid = new BfSolid();
            if (Mathf.Abs(fwd.y) > 0.12f && horiz > 0.2f)
            {
                float run = size.z * horiz;
                float rise = Mathf.Abs(size.z * fwd.y);
                Vector3 surf = center + col.transform.up * (size.y * 0.5f);
                solid.cx = surf.x;
                solid.cy = surf.y;
                solid.cz = -surf.z;
                solid.hx = size.x * 0.5f;
                solid.hy = rise * 0.5f;
                solid.hz = Mathf.Max(0.05f, run * 0.5f);
                solid.yaw = Mathf.Atan2(fwd.x, -fwd.z);
                solid.kind = Bf.SolidRamp;
            }
            else
            {
                solid.cx = center.x;
                solid.cy = center.y;
                solid.cz = -center.z;
                solid.hx = size.x * 0.5f;
                solid.hy = size.y * 0.5f;
                solid.hz = size.z * 0.5f;
                solid.yaw = Mathf.Atan2(fwd.x, -fwd.z);
                solid.kind = Bf.SolidBldg;
            }
            if (colName.StartsWith("Sill") || colName.StartsWith("Lintel") || colName.StartsWith("Rail")) minorSolids.Add(solid);
            else found.Add(solid);
        }
        found.AddRange(minorSolids);
        if (found.Count == 0) return;
        if (found.Count > solids.Length)
            Debug.LogWarning($"城镇碰撞体 {found.Count} 个超过原生上限 {solids.Length}，窗台/过梁等次要构件将被截断");
        var arr = found.ToArray();
        BfNative.bf_set_town_solids(arr, arr.Length);
    }

    static void AppendTerrainSolids(Terrain terrain, List<BfSolid> dst)
    {
        float baseY = terrain.transform.position.y;
        System.Func<float, float, float> sample = (x, z) => baseY + terrain.SampleHeight(new Vector3(x, 0f, z));

        // 1. 主城区平坦托板 (X∈[-166,166], Z∈[-111,58])
        float townY = sample(0f, -20f);
        dst.Add(new BfSolid
        {
            cx = 0f, cy = townY - 2f, cz = -(-26.5f),
            hx = 166f, hy = 2f, hz = 84.5f,
            yaw = 0f, kind = Bf.SolidBldg
        });

        // 2. 北侧教堂高地台地 (X∈[-45,35], Z∈[82,122])
        float hillY = sample(-16f, 98f);
        dst.Add(new BfSolid
        {
            cx = -5f, cy = hillY - 4f, cz = -102f,
            hx = 40f, hy = 4f, hz = 20f,
            yaw = 0f, kind = Bf.SolidBldg
        });

        // 3. 教堂上山平滑斜坡 (Z∈[55,82]，分 4 段 SolidRamp 精确贴合 SmoothStep 曲线)
        const int rampSegs = 4;
        float zStart = 55f, zEnd = 82f;
        for (int i = 0; i < rampSegs; i++)
        {
            float z0 = Mathf.Lerp(zStart, zEnd, (float)i / rampSegs);
            float z1 = Mathf.Lerp(zStart, zEnd, (float)(i + 1) / rampSegs);
            float y0 = sample(-10f, z0);
            float y1 = sample(-10f, z1);
            float rise = Mathf.Max(0.05f, y1 - y0);
            dst.Add(new BfSolid
            {
                cx = -5f,
                cy = (y0 + y1) * 0.5f,
                cz = -((z0 + z1) * 0.5f),
                hx = 40f,
                hy = rise * 0.5f,
                hz = (z1 - z0) * 0.5f + 0.15f,
                yaw = Mathf.PI, // Unity +Z (向北) 爬坡对应 bfsim -Z
                kind = Bf.SolidRamp
            });
        }

        // 4. 城外四周环山与海岸支撑块（步长 16m，跳过城内和教堂核心区）
        const float cell = 16f;
        for (float z = -208f; z <= 192f; z += cell)
        {
            for (float x = -256f; x <= 256f; x += cell)
            {
                if (x > -162f && x < 162f && z > -106f && z < 54f) continue;
                if (x > -42f && x < 32f && z > 56f && z < 120f) continue;
                float y = sample(x, z);
                if (y <= 0.15f) continue;
                dst.Add(new BfSolid
                {
                    cx = x, cy = y - 2f, cz = -z,
                    hx = cell * 0.52f, hy = 2f, hz = cell * 0.52f,
                    yaw = 0f, kind = Bf.SolidBldg
                });
            }
        }
    }

    void StartMatch()
    {
        if (Application.isMobilePlatform || useUnityGroundLocomotion || PortScene())
        {
            useUnityGroundLocomotion = true;
            match = true;
            frame.state = Bf.StatePlay;
            frame.hp = 100f;
            frame.maxHp = 100f;
            return;
        }
        mapId = Bf.MapMaze;
        int g0 = -1;
        int g1 = -1;
        try
        {
            BfNative.bf_set_data_dir(System.IO.Path.Combine(Application.dataPath, "Resources/Models"));
        }
        catch (System.EntryPointNotFoundException)
        {
            fail = "场景碰撞还是旧的。先停掉 Play，再重新开始一局。";
            return;
        }
        if (playerMove) playerMove.Push(playerLook);
        try
        {
            if (TownScene()) PushTownSolids();
        }
        catch (System.EntryPointNotFoundException)
        {
            fail = "城镇碰撞还是旧库。先完全退出 Unity，再打开这一关。";
            return;
        }
        BfNative.bf_start(mapId, minutes, seed++, g0, g1);
        BfNative.bf_get_frame(out frame);
        match = true;
        epoch = -1;
        floats.Clear();
        feed.Clear();
        RebuildWorld();
    }

    void RebuildWorld()
    {
        epoch = frame.epoch;
        if (worldRoot) Destroy(worldRoot.gameObject);
        actors.Clear();
        worldRoot = new GameObject("World").transform;
        worldRoot.SetParent(transform, false);
        int n = BfNative.bf_copy_solids(solids, solids.Length);
        solidCount = n;
        bool dressed = TownScene() || PortScene() || PlaceMapModel(frame.mapId);
        if (groundGo) groundGo.SetActive(!dressed && !TownScene() && !PortScene());
        for (int i = 0; i < n; i++)
        {
            var s = solids[i];
            if (dressed)
            {
                if (s.kind == Bf.SolidProp && s.hy >= 2f && s.hx < 0.4f && s.hz < 0.4f)
                    AddLamp(s.cx, s.cy + s.hy, s.cz);
                continue;
            }
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(worldRoot, false);
            box.transform.position = ToU(s.cx, s.cy, s.cz);
            box.transform.localScale = new Vector3(s.hx * 2f, s.hy * 2f, s.hz * 2f);
            Vector3 fwd = new Vector3(Mathf.Sin(s.yaw), 0f, -Mathf.Cos(s.yaw));
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            box.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            VisualLook.PaintSolid(box, s.kind, box.transform.localScale);
            Destroy(box.GetComponent<Collider>());
        }
    }

    static System.Collections.Generic.Dictionary<string, VisualLook.MtlMaps> ParseMtl(string path)
    {
        var map = new System.Collections.Generic.Dictionary<string, VisualLook.MtlMaps>();
        if (!System.IO.File.Exists(path)) return map;
        VisualLook.MtlMaps cur = null;
        foreach (var raw in System.IO.File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith("newmtl "))
            {
                cur = new VisualLook.MtlMaps();
                map[line.Substring(7).Trim()] = cur;
            }
            else if (cur != null && line.StartsWith("map_Kd ")) cur.albedo = line.Substring(7).Trim();
            else if (cur != null && line.StartsWith("map_Bump ")) cur.normal = line.Substring(9).Trim();
            else if (cur != null && line.StartsWith("map_Pr ")) cur.packed = line.Substring(7).Trim();
            else if (cur != null && line.StartsWith("armpack ")) cur.arm = line.EndsWith("1");
            else if (cur != null && line.StartsWith("gameglass ")) cur.glass = line.EndsWith("1");
        }
        return map;
    }

    bool PlaceMapModel(int map)
    {
        int id = Mathf.Clamp(map, 0, MapModel.Length - 1);
        string file = MapModel[id].Substring(MapModel[id].LastIndexOf('/') + 1) + ".obj";
        string path = System.IO.Path.Combine(Application.dataPath, "Resources/Models", file);
        var facade = Resources.Load<GameObject>("Models/alley_facade");
        if (facade)
        {
            var root = Instantiate(facade, worldRoot);
            root.name = "alley_facade";
            var twoSided = Shader.Find("Bf/TwoSided");
            var wallMats = new System.Collections.Generic.Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    var sm = src[i];
                    if (!sm) continue;
                    if (sm.name.ToLowerInvariant().Contains("glass"))
                    {
                        var glassShader = Shader.Find("Bf/LifeGlass");
                        var g = new Material(glassShader != null ? glassShader : sm.shader);
                        if (sm.HasProperty("_MainTex") && g.HasProperty("_MainTex"))
                            g.mainTexture = sm.GetTexture("_MainTex");
                        g.color = new Color(0.75f, 0.86f, 0.95f, 0.35f);
                        if (g.HasProperty("_Glossiness")) g.SetFloat("_Glossiness", 0.9f);
                        dst[i] = g;
                    }
                    else if (twoSided && wallMats.TryGetValue(sm, out var shared))
                    {
                        dst[i] = shared;
                    }
                    else if (twoSided)
                    {
                        var m = new Material(sm);
                        m.shader = twoSided;
                        m.SetOverrideTag("RenderType", "Opaque");
                        m.renderQueue = -1;
                        if (m.HasProperty("_Color")) m.color = new Color(m.color.r, m.color.g, m.color.b, 1f);
                        wallMats[sm] = m;
                        dst[i] = m;
                    }
                    else dst[i] = sm;
                }
                r.sharedMaterials = dst;
            }
            PlaceLifeObj("interior.obj");
            PlaceRealTrees();
            PlaceFurniture();
            return true;
        }
        if (!System.IO.File.Exists(path)) return false;
        var mesh = BuildLifeMesh(path, out var matNames);
        if (!mesh) return false;
        var go = new GameObject(file);
        go.transform.SetParent(worldRoot, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var rend = go.AddComponent<MeshRenderer>();
        var maps = ParseMtl(System.IO.Path.ChangeExtension(path, ".mtl"));
        var mats = new Material[matNames.Length];
        for (int i = 0; i < mats.Length; i++)
        {
            VisualLook.MtlMaps info;
            maps.TryGetValue(matNames[i], out info);
            mats[i] = VisualLook.FromMaps(matNames[i], info);
        }
        rend.materials = mats;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        rend.receiveShadows = true;
        PlaceLifeObj("interior.obj");
        PlaceRealTrees();
        PlaceFurniture();
        return true;
    }

    void PlaceLifeObj(string file)
    {
        string path = System.IO.Path.Combine(Application.dataPath, "Resources/Models", file);
        if (!System.IO.File.Exists(path)) return;
        var mesh = BuildLifeMesh(path, out var matNames);
        if (!mesh) return;
        var go = new GameObject(file);
        go.transform.SetParent(worldRoot, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var rend = go.AddComponent<MeshRenderer>();
        var mats = new Material[matNames.Length];
        for (int i = 0; i < mats.Length; i++) mats[i] = VisualLook.ByName(matNames[i]);
        rend.sharedMaterials = mats;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        rend.receiveShadows = true;
    }

    void PlaceFurniture()
    {
        string listPath = System.IO.Path.Combine(Application.dataPath, "Resources/Models/furniture.txt");
        if (!System.IO.File.Exists(listPath)) return;
        var cache = new System.Collections.Generic.Dictionary<string, GameObject>();
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var raw in System.IO.File.ReadLines(listPath))
        {
            if (raw.Length == 0 || raw[0] == '#') continue;
            var p = raw.Split(' ');
            if (p.Length < 3) continue;
            if (!cache.TryGetValue(p[0], out var prefab))
            {
                prefab = Resources.Load<GameObject>("Furniture/" + p[0]);
                cache[p[0]] = prefab;
            }
            if (!prefab) continue;
            float x = float.Parse(p[1], culture);
            float z = float.Parse(p[2], culture);
            var go = Instantiate(prefab, worldRoot);
            go.name = p[0];
            go.transform.position = ToU(x, 0f, z);
            var rends = go.GetComponentsInChildren<Renderer>();
            float height = 0f;
            foreach (var r in rends)
            {
                foreach (var col in r.GetComponents<Collider>()) Destroy(col);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                if (r.bounds.size.y > height) height = r.bounds.size.y;
            }
            if (height > 8f) go.transform.localScale /= 100f;
        }
    }

    void PlaceRealTrees()
    {
        string listPath = System.IO.Path.Combine(Application.dataPath, "Resources/Models/alley_trees.txt");
        var prefab = Resources.Load<GameObject>("Trees/island_tree");
        if (!prefab || !System.IO.File.Exists(listPath)) return;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var raw in System.IO.File.ReadLines(listPath))
        {
            if (raw.Length == 0 || raw[0] == '#') continue;
            var p = raw.Split(' ');
            if (p.Length < 3) continue;
            float x = float.Parse(p[0], culture);
            float z = float.Parse(p[1], culture);
            float scale = float.Parse(p[2], culture);
            var go = Instantiate(prefab, worldRoot);
            go.transform.position = ToU(x, 0f, z);
            go.transform.rotation = Quaternion.Euler(0f, (x * 47f + z * 19f) % 360f, 0f);
            go.transform.localScale = Vector3.one * scale;
            var rends = go.GetComponentsInChildren<Renderer>();
            VisualLook.ApplyScannedTree(rends);
            float height = 0f;
            foreach (var r in rends)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                if (r.bounds.size.y > height) height = r.bounds.size.y;
            }
            if (height > 18f) go.transform.localScale *= (6.4f * scale) / height;
        }
    }

    static Mesh BuildLifeMesh(string path, out string[] matNames)
    {
        var src = new List<Vector3>();
        var srcUv = new List<Vector2>();
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var names = new List<string>();
        var tris = new List<List<int>>();
        int cur = -1;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var raw in System.IO.File.ReadLines(path))
        {
            if (raw.StartsWith("vt "))
            {
                var p = raw.Split(' ');
                srcUv.Add(new Vector2(float.Parse(p[1], culture), float.Parse(p[2], culture)));
            }
            else if (raw.StartsWith("v "))
            {
                var p = raw.Split(' ');
                float x = float.Parse(p[1], culture);
                float y = float.Parse(p[2], culture);
                float z = float.Parse(p[3], culture);
                src.Add(new Vector3(x, z, -y));
            }
            else if (raw.StartsWith("usemtl "))
            {
                string mat = raw.Substring(7).Trim();
                cur = names.IndexOf(mat);
                if (cur < 0)
                {
                    names.Add(mat);
                    tris.Add(new List<int>());
                    cur = names.Count - 1;
                }
            }
            else if (raw.StartsWith("f ") && cur >= 0)
            {
                var p = raw.Split(' ');
                int n = 0;
                var ids = new int[8];
                var tids = new int[8];
                for (int i = 1; i < p.Length && n < ids.Length; i++)
                {
                    if (p[i].Length == 0) continue;
                    var bits = p[i].Split('/');
                    ids[n] = int.Parse(bits[0], culture) - 1;
                    tids[n] = bits.Length > 1 && bits[1].Length > 0 ? int.Parse(bits[1], culture) - 1 : -1;
                    n++;
                }
                int[] made = new int[n];
                for (int i = 0; i < n; i++)
                {
                    made[i] = verts.Count;
                    verts.Add(src[ids[i]]);
                    if (tids[i] >= 0 && tids[i] < srcUv.Count) uvs.Add(srcUv[tids[i]]);
                    else uvs.Add(new Vector2(src[ids[i]].x, src[ids[i]].y) * 0.5f);
                }
                for (int i = 1; i < n - 1; i++)
                {
                    tris[cur].Add(made[0]);
                    tris[cur].Add(made[i + 1]);
                    tris[cur].Add(made[i]);
                }
            }
        }
        matNames = names.ToArray();
        if (verts.Count == 0 || names.Count == 0) return null;
        var mesh = new Mesh();
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = tris.Count;
        for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    void AddLamp(float x, float y, float z)
    {
        var light = new GameObject("lamp").AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.78f, 0.5f);
        light.intensity = 1.6f;
        light.range = 14f;
        light.shadows = LightShadows.None;
        light.transform.SetParent(worldRoot, false);
        light.transform.position = ToU(x, y + 0.15f, z);
    }

    void SyncActors()
    {
        int n = BfNative.bf_copy_actors(actorBuf, actorBuf.Length);
        actorCount = n;
        scratchIdSet.Clear();
        for (int i = 0; i < n; i++) scratchIdSet.Add(actorBuf[i].id);
        scratchRemoveIds.Clear();
        foreach (var kv in actors)
            if (!scratchIdSet.Contains(kv.Key)) scratchRemoveIds.Add(kv.Key);
        for (int i = 0; i < scratchRemoveIds.Count; i++)
        {
            int id = scratchRemoveIds[i];
            if (actors[id].tr) Destroy(actors[id].tr.gameObject);
            actors.Remove(id);
        }
        bool hasAlly0Pos = false;
        Vector3 ally0Pos = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            var a = actorBuf[i];
            if (!actors.TryGetValue(a.id, out var view) || view.tr == null)
            {
                var created = MakeActor(a);
                view = new ActorView
                {
                    tr = created,
                    anim = created ? created.GetComponent<SoldierAnim>() : null,
                    gunTr = created ? created.Find("ActorGun") : null
                };
                actors[a.id] = view;
            }
            var tr = view.tr;
            Vector3 pos = ToU(a.x, a.y, a.z);
            // 防止两名队友站到同一坐标合体（长出四只手两支枪）
            if (a.kind == Bf.ActorAlly)
            {
                if (!hasAlly0Pos)
                {
                    ally0Pos = pos;
                    hasAlly0Pos = true;
                }
                else
                {
                    Vector2 sep = new Vector2(pos.x - ally0Pos.x, pos.z - ally0Pos.z);
                    if (sep.sqrMagnitude < 1.5f * 1.5f)
                    {
                        Vector2 dir = sep.sqrMagnitude > 1e-4f ? sep.normalized : Vector2.right;
                        pos.x = ally0Pos.x + dir.x * 1.6f;
                        pos.z = ally0Pos.z + dir.y * 1.6f;
                    }
                }
            }
            if (townTerrain && a.kind != Bf.ActorNade)
                pos.y = townTerrain.transform.position.y + townTerrain.SampleHeight(pos);
            tr.position = pos;
            if (a.kind == Bf.ActorEnemy || a.kind == Bf.ActorAlly)
            {
                Vector3 face = new Vector3(Mathf.Sin(a.yaw), 0f, -Mathf.Cos(a.yaw));
                var rot = Quaternion.LookRotation(face.sqrMagnitude > 1e-6f ? face : Vector3.forward, Vector3.up);
                bool dead = (a.flags & Bf.FlagDead) != 0;
                if (dead)
                {
                    float tilt = Mathf.Clamp01(a.phase / 0.8f) * 90f;
                    rot = rot * Quaternion.Euler(-tilt, 0f, 0f);
                }
                tr.rotation = rot;
                var anim = view.anim;
                if (anim)
                {
                    anim.Pose(a.phase, dead);
                    var gunTr = view.gunTr;
                    if (gunTr && anim.RightHand)
                    {
                        gunTr.SetPositionAndRotation(
                            anim.RightHand.position + rot * new Vector3(-0.02f, 0.04f, 0.14f),
                            rot * Quaternion.Euler(0f, 180f, 0f));
                    }
                }
            }
        }
    }

    Transform MakeActor(BfActor a)
    {
        var go = new GameObject("a" + a.id);
        go.transform.SetParent(worldRoot, false);
        if (a.kind == Bf.ActorEnemy || a.kind == Bf.ActorAlly)
        {
            Color c = a.kind == Bf.ActorAlly
                ? (a.aux == 0 ? new Color(0.18f, 0.38f, 0.62f) : new Color(0.16f, 0.42f, 0.28f))
                : (a.aux >= 2 ? new Color(0.22f, 0.24f, 0.27f) : a.aux == 1 ? new Color(0.36f, 0.30f, 0.20f) : new Color(0.28f, 0.32f, 0.22f));
            BuildSoldier(go.transform, c);
        }
        else if (a.kind == Bf.ActorLoot)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(go.transform, false);
            bool gun = a.aux >= Bf.LootGun0 && a.aux < Bf.LootGun0 + 9;
            int wi = a.aux - Bf.LootGun0;
            bool smg = gun && (wi == 1 || wi == 4 || wi == 5 || wi == 6);
            bool sniper = gun && (wi == 2 || wi == 8);
            if (gun && AttachGun(go.transform, wi, sniper ? 1.05f : smg ? 0.62f : 0.88f))
            {
                Destroy(box);
                go.transform.GetChild(go.transform.childCount - 1).localPosition = new Vector3(0f, 0.12f, 0f);
            }
            else
            {
                box.transform.localScale = gun ? new Vector3(0.12f, 0.12f, 0.7f) : Vector3.one * 0.32f;
                box.transform.localPosition = new Vector3(0f, 0.2f, 0f);
                Destroy(box.GetComponent<Collider>());
                box.GetComponent<Renderer>().sharedMaterial = VisualLook.Cloth(LootColor(a.aux));
            }
        }
        else
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.SetParent(go.transform, false);
            ball.transform.localScale = Vector3.one * 0.18f;
            Destroy(ball.GetComponent<Collider>());
            ball.GetComponent<Renderer>().sharedMaterial = VisualLook.GunDark();
        }
        return go.transform;
    }

    void DrainEvents()
    {
        int n = BfNative.bf_copy_events(eventBuf, eventBuf.Length);
        for (int i = 0; i < n; i++)
        {
            var e = eventBuf[i];
            switch (e.type)
            {
                case Bf.EvTracer: SpawnTracer(e); break;
                case Bf.EvImpact:
                    Burst(ToU(e.ax, e.ay, e.az), new Color(1f, 0.82f, 0.45f), 6);
                    Battlefield3D.Combat.GunshotFx.WorldHit(ToU(e.ax, e.ay, e.az), Vector3.up);
                    break;
                case Bf.EvBlood: Burst(ToU(e.ax, e.ay, e.az), new Color(0.6f, 0.08f, 0.06f), e.f0 > 0.5f ? 16 : 8); break;
                case Bf.EvDmg:
                    floats.Add(new FloatText { p = ToU(e.ax, e.ay + 0.4f, e.az), text = e.i0.ToString(), t = 0.7f, head = e.f0 > 0.5f });
                    Play(clipHit, 0.35f);
                    break;
                case Bf.EvExplode:
                    Burst(ToU(e.ax, e.ay, e.az), new Color(1f, 0.55f, 0.2f), 14);
                    Play(clipBoom, 0.8f);
                    break;
                case Bf.EvGun:
                    Play(e.i0 == 1 ? clipSniper : clipGun, e.i0 >= 3 ? 0.28f : 0.45f);
                    break;
                case Bf.EvHurt: Play(clipHurt, 0.5f); break;
                case Bf.EvKill:
                    feed.Add((e.i0 != 0 ? "爆头击杀" : "击杀") + "  " + e.f0.ToString("0"));
                    if (feed.Count > 5) feed.RemoveAt(0);
                    break;
            }
        }
    }

    void SpawnTracer(BfEvent e)
    {
        Vector3 a = ToU(e.ax, e.ay, e.az), b = ToU(e.bx, e.by, e.bz);
        Vector3 dir = b - a;
        Battlefield3D.Combat.GunshotFx.Muzzle(a, dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward);
    }

    void Burst(Vector3 p, Color c, int count)
    {
        var mat = Battlefield3D.Core.FxPool.UnlitColor(c);
        for (int i = 0; i < count; i++)
        {
            var r = Battlefield3D.Core.FxPool.Spawn(PrimitiveType.Sphere, mat, p, Quaternion.identity,
                Vector3.one * UnityEngine.Random.Range(0.04f, 0.09f));
            flashes.Add(new Flash
            {
                go = r.gameObject,
                pooled = r,
                t = UnityEngine.Random.Range(0.25f, 0.5f),
                life = 0.5f,
                vel = UnityEngine.Random.insideUnitSphere * 3f + Vector3.up
            });
        }
    }

    void TickFx(float dt)
    {
        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            var f = flashes[i];
            f.t -= dt;
            if (f.go && f.vel.sqrMagnitude > 0.01f)
            {
                f.vel += Vector3.down * 12f * dt;
                f.go.transform.position += f.vel * dt;
            }
            if (f.t <= 0f)
            {
                if (f.pooled) Battlefield3D.Core.FxPool.Release(f.pooled);
                else if (f.go) Destroy(f.go);
                flashes.RemoveAt(i);
            }
            else flashes[i] = f;
        }
        for (int i = floats.Count - 1; i >= 0; i--)
        {
            var d = floats[i];
            d.t -= dt;
            d.p += Vector3.up * dt * 1.5f;
            if (d.t <= 0f) floats.RemoveAt(i);
            else floats[i] = d;
        }
    }

    void EnsurePlayer()
    {
        // 1. 优先复用场景里已放置好的 Player（保证安卓/PC 打包后都带有完整 CharacterController、PerspectiveController 与角色模型）
        var scenePersp = FindFirstObjectByType<PerspectiveController>(FindObjectsInactive.Include);
        if (scenePersp)
        {
            if (!scenePersp.gameObject.activeSelf)
                scenePersp.gameObject.SetActive(true);
            var oldDriver = scenePersp.GetComponent<TownPlayDriver>();
            if (oldDriver) oldDriver.enabled = false;
            foreach (var c in scenePersp.GetComponentsInChildren<Camera>(true))
                if (c != cam) c.gameObject.SetActive(false);

            playerPerspective = scenePersp;
            playerMove = scenePersp.GetComponent<PlayerMovement>() ?? scenePersp.gameObject.AddComponent<PlayerMovement>();
            playerInput = scenePersp.GetComponent<PlayerInput>() ?? scenePersp.gameObject.AddComponent<PlayerInput>();
            playerLook = scenePersp.GetComponent<PlayerLook>() ?? scenePersp.gameObject.AddComponent<PlayerLook>();
        }
        else
        {
            playerMove = GetComponentInChildren<PlayerMovement>(true);
            if (!playerMove)
            {
                GameObject player = null;
#if UNITY_EDITOR
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab");
                if (prefab) player = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab);
#endif
                if (!player)
                {
                    player = new GameObject("Player");
                    player.AddComponent<CharacterController>();
                    player.AddComponent<PerspectiveController>();
                    player.AddComponent<PlayerInput>();
                    player.AddComponent<PlayerLook>();
                    player.AddComponent<PlayerMovement>();
                }
                player.transform.SetParent(transform, false);
                playerMove = player.GetComponent<PlayerMovement>();
            }
            playerInput = playerMove.GetComponent<PlayerInput>();
            playerLook = playerMove.GetComponent<PlayerLook>();
            playerPerspective = playerMove.GetComponent<PerspectiveController>();
        }
        playerWeapons = playerMove.GetComponent<WeaponController>();
        playerHud = playerMove.GetComponent<CombatHud>();
        if (playerPerspective)
        {
            playerCharCtrl = playerPerspective.GetComponent<CharacterController>();
            playerHealth = playerPerspective.GetComponent<HealthComponent>();
        }
        if (!PauseMenuController.Instance && !GetComponent<PauseMenuController>())
            gameObject.AddComponent<PauseMenuController>();
        if (playerPerspective) playerPerspective.SetExternalDriven(true, cam);
    }

    void PoseCamera()
    {
        if (playerPerspective)
        {
            Vector3 feet = ToU(frame.px, frame.py, frame.pz);
            float yawDeg = -frame.yaw * Mathf.Rad2Deg;
            float pitchDeg = -frame.pitch * Mathf.Rad2Deg;
            bool crouched = false;
            try { crouched = BfNative.bf_player_eye() < 1.4f; } catch { }
            float fov = playerWeapons ? playerWeapons.TargetFov : (frame.fov > 1f ? frame.fov : 74f);
            playerPerspective.ApplyCamera(cam, feet, yawDeg, pitchDeg, crouched, fov);
            return;
        }
        if (playerLook) playerLook.Apply(cam, frame);
    }

    void PoseGun()
    {
        if (playerWeapons && playerWeapons.CurrentWeapon != null)
        {
            if (viewGun) { Destroy(viewGun.gameObject); viewGun = null; }
            return;
        }
        if (frame.weapon != viewWeapon)
        {
            viewWeapon = frame.weapon;
            if (viewGun) Destroy(viewGun.gameObject);
            viewGun = null;
            if (viewWeapon >= 0) viewGun = BuildGun(viewWeapon);
        }
        if (!viewGun) return;
        viewGun.gameObject.SetActive(frame.hideGun == 0 && frame.state == Bf.StatePlay);
        bool aim = frame.ads != Bf.AdsHip;
        Vector3 hip = new Vector3(0.24f, -0.24f, 0.5f);
        Vector3 ads = new Vector3(0.08f, -0.18f, 0.38f);
        Vector3 pos = aim ? ads : hip;
        if (frame.moving != 0)
        {
            float bob = Mathf.Sin(Time.time * (frame.sprinting != 0 ? 12f : 8f));
            pos += new Vector3(bob * 0.008f, Mathf.Abs(bob) * 0.012f, 0f);
        }
        if (frame.reloading != 0) pos += new Vector3(0f, -0.12f, 0.05f);
        viewGun.localPosition = Vector3.Lerp(viewGun.localPosition, pos, 0.3f);
        viewGun.localRotation = Quaternion.Euler(-frame.recoil * 20f * Mathf.Rad2Deg, 4f, frame.reloading != 0 ? 18f : 0f);
    }

    Transform BuildGun(int wi)
    {
        bool smg = wi == 1 || wi == 4 || wi == 5 || wi == 6;
        bool sniper = wi == 2 || wi == 8;
        var g = new GameObject("gun").transform;
        g.SetParent(cam.transform, false);
        if (AttachGun(g, wi, sniper ? 0.82f : smg ? 0.48f : 0.66f))
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return g;
        }
        float barrel = sniper ? 0.72f : smg ? 0.34f : 0.48f;
        AddPart(g, new Vector3(0.055f, 0.07f, 0.28f), new Vector3(0f, -0.02f, 0.05f), VisualLook.GunDark());
        AddPart(g, new Vector3(0.018f, 0.018f, barrel), new Vector3(0f, 0.012f, 0.22f + barrel * 0.45f), VisualLook.GunMetal());
        AddPart(g, new Vector3(0.028f, 0.028f, 0.06f), new Vector3(0f, 0.012f, 0.22f + barrel), VisualLook.GunDark());
        AddPart(g, new Vector3(0.04f, 0.11f, 0.045f), new Vector3(0f, -0.09f, -0.02f), VisualLook.GunWood());
        AddPart(g, new Vector3(0.045f, 0.05f, 0.16f), new Vector3(0f, -0.01f, -0.16f), VisualLook.GunWood());
        AddPart(g, new Vector3(0.03f, 0.12f, 0.04f), new Vector3(0f, -0.08f, 0.06f), VisualLook.GunMetal());
        if (sniper) AddPart(g, new Vector3(0.03f, 0.04f, 0.18f), new Vector3(0f, 0.05f, 0.02f), VisualLook.GunDark());
        return g;
    }

    static Material GunPaletteMat(int wi)
    {
        return LootCatalog.GetGunMaterial(wi == 8);
    }

    static bool AttachGun(Transform parent, int wi, float length)
    {
        bool smg = wi == 1 || wi == 4 || wi == 5 || wi == 6;
        GameObject prefab = null;
        bool usePalette = false;
        if (wi >= 0 && wi < GunAsset.Length)
        {
            prefab = Resources.Load<GameObject>(GunAsset[wi]);
            usePalette = prefab != null;
        }
        if (!prefab)
            prefab = Resources.Load<GameObject>(smg ? "Guns/pistol" : "Guns/rifle");
        if (!prefab) return false;
        var go = Instantiate(prefab, parent);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        foreach (var col in go.GetComponentsInChildren<Collider>()) Destroy(col);
        var pal = usePalette ? GunPaletteMat(wi) : null;
        float longest = 0.01f;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (pal) r.sharedMaterial = pal;
            longest = Mathf.Max(longest, r.bounds.size.x, r.bounds.size.y, r.bounds.size.z);
        }
        go.transform.localScale *= length / longest;
        return true;
    }

    static void BuildSoldier(Transform root, Color uniform)
    {
        var body = Resources.Load<GameObject>("Characters/soldier") ?? Resources.Load<GameObject>("Characters/swat");
        if (body)
        {
            var go = Instantiate(body, root);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            foreach (var animator in go.GetComponentsInChildren<Animator>(true))
                animator.enabled = false;

            bool hasBounds = false;
            Bounds totalBounds = default;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                foreach (var col in r.GetComponents<Collider>()) Destroy(col);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                if (!hasBounds) { totalBounds = r.bounds; hasBounds = true; }
                else totalBounds.Encapsulate(r.bounds);
                foreach (var mat in r.materials)
                {
                    string n = mat.name.ToLowerInvariant();
                    if (n.Contains("skin") || n.Contains("body") || n.Contains("shoe")
                        || n.Contains("hair") || n.Contains("eye") || n.Contains("lash")) continue;
                    if (mat.HasProperty("_Color")) mat.color = Color.Lerp(mat.color, uniform, 0.25f);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.Lerp(mat.GetColor("_BaseColor"), uniform, 0.25f));
                }
            }
            if (hasBounds && totalBounds.size.y > 0.05f)
            {
                float scale = 1.78f / totalBounds.size.y;
                go.transform.localScale *= scale;
                float footOffset = (root.position.y - totalBounds.min.y) * scale;
                go.transform.localPosition = new Vector3(0f, footOffset, 0f);
            }
            var anim = root.gameObject.AddComponent<SoldierAnim>();
            anim.Bind();
            if (AttachGun(root, 0, 0.72f) && root.childCount > 0)
            {
                var gunTr = root.GetChild(root.childCount - 1);
                gunTr.name = "ActorGun";
                gunTr.localPosition = new Vector3(0.18f, 1.02f, 0.32f);
            }
            return;
        }
        var cloth = VisualLook.Cloth(uniform);
        var dark = VisualLook.Cloth(uniform * 0.55f);
        Part(root, new Vector3(0.34f, 0.42f, 0.18f), new Vector3(0f, 1.22f, 0f), cloth);
        Part(root, new Vector3(0.36f, 0.08f, 0.16f), new Vector3(0f, 1.00f, 0f), dark);
        var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.transform.SetParent(root, false);
        head.transform.localPosition = new Vector3(0f, 1.62f, 0.02f);
        head.transform.localScale = Vector3.one * 0.22f;
        Destroy(head.GetComponent<Collider>());
        head.GetComponent<Renderer>().sharedMaterial = VisualLook.Skin();
        Part(root, new Vector3(0.24f, 0.10f, 0.26f), new Vector3(0f, 1.72f, 0.02f), dark);
        Part(root, new Vector3(0.26f, 0.30f, 0.10f), new Vector3(0f, 1.24f, -0.13f), dark);

        var limbs = root.gameObject.AddComponent<SoldierAnim>();
        limbs.legL = Limb(root, new Vector3(0.11f, 0.74f, 0.11f), new Vector3(-0.09f, 0.96f, 0f), cloth);
        limbs.legR = Limb(root, new Vector3(0.11f, 0.74f, 0.11f), new Vector3(0.09f, 0.96f, 0f), cloth);
        limbs.armL = Limb(root, new Vector3(0.09f, 0.50f, 0.09f), new Vector3(-0.22f, 1.40f, 0f), cloth);
        limbs.armR = Limb(root, new Vector3(0.09f, 0.50f, 0.09f), new Vector3(0.22f, 1.40f, 0f), cloth);
        Part(limbs.legL, new Vector3(0.13f, 0.08f, 0.20f), new Vector3(0f, -0.74f, 0.04f), dark);
        Part(limbs.legR, new Vector3(0.13f, 0.08f, 0.20f), new Vector3(0f, -0.74f, 0.04f), dark);
        Part(limbs.armR, new Vector3(0.035f, 0.045f, 0.46f), new Vector3(0.02f, -0.26f, 0.18f), VisualLook.GunDark());
    }

    static Transform Limb(Transform parent, Vector3 scale, Vector3 pivot, Material mat)
    {
        var hinge = new GameObject("hinge").transform;
        hinge.SetParent(parent, false);
        hinge.localPosition = pivot;
        var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mesh.transform.SetParent(hinge, false);
        mesh.transform.localScale = scale;
        mesh.transform.localPosition = new Vector3(0f, -scale.y * 0.5f, 0f);
        Destroy(mesh.GetComponent<Collider>());
        mesh.GetComponent<Renderer>().sharedMaterial = mat;
        return hinge;
    }

    static void Part(Transform parent, Vector3 scale, Vector3 local, Material mat)
    {
        var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
        p.transform.SetParent(parent, false);
        p.transform.localScale = scale;
        p.transform.localPosition = local;
        Destroy(p.GetComponent<Collider>());
        p.GetComponent<Renderer>().sharedMaterial = mat;
    }

    static void AddPart(Transform parent, Vector3 scale, Vector3 local, Material mat)
    {
        Part(parent, scale, local, mat);
    }

    void EnsureGuiStyles()
    {
        if (guiTitleStyle != null) return;
        guiTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        guiTitleStyle.normal.textColor = Color.white;
        guiBodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
        guiBodyStyle.normal.textColor = new Color(0.85f, 0.9f, 0.95f);
        guiSmallStyle = new GUIStyle(GUI.skin.label) { fontSize = 14 };
        guiSmallStyle.normal.textColor = Color.white;
        guiShadowStyle = new GUIStyle(guiSmallStyle);
        guiShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.75f);
        guiBigStyle = new GUIStyle(guiSmallStyle) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
        guiBigStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        bool useNewHud = playerHud != null && playerHud.isActiveAndEnabled;
        // 常规 UI Toolkit 战斗帧无需任何 IMGUI 绘制时直接短路，彻底消除每帧 2 次 OnGUI 回调的 GUIStyle/布局 GC
        if (string.IsNullOrEmpty(fail))
        {
            if (!match || frame.state == 0) return;
            if (useNewHud
                && frame.hurt <= 0f
                && !(frame.hp < 35f && frame.state == Bf.StatePlay)
                && frame.ads != Bf.AdsScope
                && frame.ads != Bf.AdsDot
                && floats.Count == 0
                && frame.noticeT <= 0f
                && frame.state != Bf.StatePause && frame.state != Bf.StateDead && frame.state != Bf.StateWin)
            {
                return;
            }
        }

        EnsureGuiStyles();
        var title = guiTitleStyle;
        var body = guiBodyStyle;
        var small = guiSmallStyle;
        var shadow = guiShadowStyle;

        if (!string.IsNullOrEmpty(fail))
        {
            GUI.Label(new Rect(0, Screen.height * 0.4f, Screen.width, 80), fail, title);
            return;
        }
        if (!match || frame.state == 0)
            return;

        if (frame.hurt > 0f) DrawFill(new Color(0.6f, 0f, 0f, 0.45f * Mathf.Clamp01(frame.hurt)));
        if (frame.hp < 35f && frame.state == Bf.StatePlay)
            DrawFill(new Color(0.4f, 0f, 0f, 0.25f + 0.15f * Mathf.Sin(Time.time * 6f)));
        if (frame.ads == Bf.AdsScope) GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), scopeTex);
        if (frame.ads == Bf.AdsDot)
        {
            float s = 10f;
            GUI.color = new Color(1f, 0.15f, 0.1f, 0.95f);
            GUI.DrawTexture(new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f - s * 0.5f, s, s), pixel);
            GUI.color = Color.white;
        }
        else if (!useNewHud && frame.ads != Bf.AdsScope && frame.state == Bf.StatePlay)
            DrawCross(frame.hitmark == 2);

        if (!useNewHud)
        {
            DrawHud(small, shadow);
            DrawMinimap();
        }
        DrawFloats(small);

        if (frame.noticeT > 0f)
        {
            string notice = NoticeText();
            if (notice.Length > 0)
            {
                body.normal.textColor = new Color(1f, 0.9f, 0.7f);
                GUI.Label(new Rect(0, Screen.height * 0.32f, Screen.width, 36), notice, body);
            }
        }

        if (frame.state == Bf.StatePause || frame.state == Bf.StateDead || frame.state == Bf.StateWin)
            DrawEnd(title, body);
    }

    void DrawMenu(GUIStyle title, GUIStyle body)
    {
        GUI.Label(new Rect(0, 70, Screen.width, 48), "BATTLEFIELD  战地", title);
        mapId = Bf.MapMaze;
        float y = 160;
        GUI.Label(new Rect(0, y, Screen.width, 32), "战术城镇", title);
        y += 48;
        if (GUI.Button(new Rect(Screen.width * 0.5f - 120, y, 240, 42), "开始游戏")) StartMatch();
    }

    void DrawHud(GUIStyle small, GUIStyle shadow)
    {
        float hp = Mathf.Clamp01(frame.maxHp > 0 ? frame.hp / frame.maxHp : 0);
        DrawRect(new Rect(24, Screen.height - 58, 220, 16), new Color(0, 0, 0, 0.55f));
        DrawRect(new Rect(24, Screen.height - 58, 220 * hp, 16), hp < 0.35f ? new Color(0.85f, 0.25f, 0.2f) : new Color(0.35f, 0.8f, 0.32f));
        Label(shadow, small, new Rect(24, Screen.height - 40, 220, 20), "HP " + Mathf.CeilToInt(frame.hp));

        string gun = frame.weapon >= 0 && frame.weapon < GunName.Length ? GunName[frame.weapon] : "空手";
        if (frame.optic >= 0 && frame.optic < OpticZh.Length) gun += "  [" + OpticZh[frame.optic] + "]";
        string ammo = frame.weapon >= 0 ? frame.mag + " / " + frame.reserve : "-";
        if (frame.reloading != 0) ammo = "换弹中";
        Label(shadow, small, new Rect(Screen.width - 280, Screen.height - 72, 250, 22), gun);
        GUI.Label(new Rect(Screen.width - 280, Screen.height - 48, 250, 36), ammo, guiBigStyle);

        Label(shadow, small, new Rect(24, 16, 360, 22), "击杀 " + frame.kills + "    得分 " + frame.score + "    敌军 " + frame.enemiesAlive);
        Label(shadow, small, new Rect(Screen.width * 0.5f - 80, 12, 160, 20), Mathf.RoundToInt(fps) + " FPS");
        if (frame.mapId == Bf.MapAssault)
        {
            int sec = Mathf.Max(0, Mathf.CeilToInt(frame.assaultTime));
            string t = (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
            GUI.Label(new Rect(Screen.width * 0.5f - 80, 34, 160, 28), t, guiBigStyle);
        }
        DrawSlots(small);
        float fy = 200;
        for (int i = feed.Count - 1; i >= 0; i--)
        {
            Label(shadow, small, new Rect(Screen.width - 220, fy, 200, 20), feed[i]);
            fy += 18;
        }
        Label(shadow, small, new Rect(24, 40, 280, 20), "1  你   " + Mathf.CeilToInt(frame.hp));
        for (int i = 0; i < actorCount; i++)
        {
            if (actorBuf[i].kind != Bf.ActorAlly) continue;
            int idx = actorBuf[i].aux;
            if (idx < 0 || idx > 1) continue;
            bool down = (actorBuf[i].flags & Bf.FlagDead) != 0;
            Label(shadow, small, new Rect(24, 60 + idx * 18, 280, 20),
                (idx + 2) + "  " + AllyName[idx] + "   " + (down ? "阵亡" : Mathf.CeilToInt(actorBuf[i].hp).ToString()));
        }
        Label(shadow, small, new Rect(24, 100, 280, 20), "手雷 " + frame.grenades + "    医 " + frame.invMed + "  弹 " + frame.invAmmo + "  镜 " + frame.invSight);
    }

    void DrawSlots(GUIStyle small)
    {
        for (int s = 0; s < 2; s++)
        {
            int wi = s == 0 ? frame.slot0 : frame.slot1;
            var r = new Rect(Screen.width * 0.5f - 170 + s * 180, Screen.height - 78, 160, 48);
            DrawRect(r, s == frame.activeSlot ? new Color(0.25f, 0.45f, 0.8f, 0.75f) : new Color(0, 0, 0, 0.5f));
            GUI.Label(new Rect(r.x + 8, r.y + 4, 144, 20), (s + 1) + "  " + (wi >= 0 ? GunZh[wi] : "空"), small);
        }
    }

    void DrawMinimap()
    {
        float size = 170f;
        float x0 = Screen.width - size - 18f;
        float y0 = 18f;
        DrawRect(new Rect(x0, y0, size, size), new Color(0.05f, 0.08f, 0.06f, 0.72f));
        float span = frame.mapId == Bf.MapRuins ? 90f : frame.mapId == Bf.MapAssault ? 22f : 220f;
        float sc = (size * 0.5f - 8f) / span;
        float ox = 0f;
        float oz = 0f;
        Vector2 P(float x, float z) { return new Vector2(x0 + size * 0.5f + (x - ox) * sc, y0 + size * 0.5f - (z - oz) * sc); }
        GUI.color = new Color(0.65f, 0.62f, 0.5f, 0.9f);
        for (int i = 0; i < solidCount; i++)
        {
            var s = solids[i];
            if (s.kind == Bf.SolidProp || s.kind == Bf.SolidRamp) continue;
            if (s.cy - s.hy > 2.2f) continue;
            var c = P(s.cx, s.cz);
            float w = Mathf.Max(2f, s.hx * 2f * sc);
            float h = Mathf.Max(2f, s.hz * 2f * sc);
            GUI.DrawTexture(new Rect(c.x - w * 0.5f, c.y - h * 0.5f, w, h), pixel);
        }
        for (int i = 0; i < actorCount; i++)
        {
            var a = actorBuf[i];
            if (a.kind == Bf.ActorEnemy)
            {
                if ((a.flags & Bf.FlagSeen) == 0) continue;
                GUI.color = (a.flags & Bf.FlagDead) != 0 ? new Color(0.4f, 0.4f, 0.4f) : new Color(1f, 0.35f, 0.3f);
            }
            else if (a.kind == Bf.ActorAlly) GUI.color = new Color(0.45f, 0.9f, 0.5f);
            else continue;
            var p = P(a.x, a.z);
            GUI.DrawTexture(new Rect(p.x - 3, p.y - 3, 6, 6), pixel);
        }
        GUI.color = new Color(0.5f, 0.8f, 1f);
        var me = P(frame.px, frame.pz);
        GUI.DrawTexture(new Rect(me.x - 4, me.y - 4, 8, 8), pixel);
        GUI.color = Color.white;
    }

    void DrawFloats(GUIStyle small)
    {
        foreach (var d in floats)
        {
            Vector3 sp = cam.WorldToScreenPoint(d.p);
            if (sp.z < 0f) continue;
            var st = new GUIStyle(small) { fontSize = d.head ? 22 : 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            st.normal.textColor = d.head ? new Color(1f, 0.35f, 0.25f) : new Color(1f, 0.88f, 0.55f);
            GUI.Label(new Rect(sp.x - 40, Screen.height - sp.y - 20, 80, 24), d.text, st);
        }
    }

    void DrawEnd(GUIStyle title, GUIStyle body)
    {
        DrawFill(new Color(0, 0, 0, 0.45f));
        string h = frame.state == Bf.StateWin ? (frame.mapId == Bf.MapAssault ? "坚守成功" : "任务完成")
            : frame.state == Bf.StateDead ? "你阵亡了" : "已暂停";
        title.normal.textColor = frame.state == Bf.StateDead ? new Color(1f, 0.45f, 0.4f)
            : frame.state == Bf.StateWin ? new Color(0.5f, 1f, 0.6f) : Color.white;
        GUI.Label(new Rect(0, Screen.height * 0.32f, Screen.width, 48), h, title);
        GUI.Label(new Rect(0, Screen.height * 0.32f + 52, Screen.width, 28),
            "击杀 " + frame.kills + "    得分 " + frame.score, body);
        if (frame.state == Bf.StatePause)
        {
            if (GUI.Button(new Rect(Screen.width * 0.5f - 110, Screen.height * 0.5f, 220, 40), "继续"))
            {
                var input = new BfInput { actions = Bf.ActPause };
                BfNative.bf_tick(0.01f, ref input);
                BfNative.bf_get_frame(out frame);
            }
        }
        if (GUI.Button(new Rect(Screen.width * 0.5f - 110, Screen.height * 0.5f + 52, 220, 40),
            frame.state == Bf.StatePause ? "重新部署" : "再战一局"))
            StartMatch();
        if (GUI.Button(new Rect(Screen.width * 0.5f - 110, Screen.height * 0.5f + 100, 220, 36), "返回选图"))
            match = false;
    }

    string NoticeText()
    {
        int a = frame.noticeA, b = frame.noticeB;
        switch (frame.noticeCode)
        {
            case Bf.NoteIntro:
                return "";
            case Bf.NotePick: return "拾取 " + GunName[a];
            case Bf.NoteResupply: return GunZh[a] + " 已补给";
            case Bf.NoteSwitch: return "切到 " + GunZh[a];
            case Bf.NoteOpticNeed: return "空手：先拿一把能装镜的武器";
            case Bf.NoteOpticBad: return "当前武器无法安装 " + OpticZh[a] + " 镜";
            case Bf.NoteOpticHave: return OpticZh[a] + " 镜已安装";
            case Bf.NoteOpticOn: return "已安装 " + OpticZh[a] + " 镜到 " + GunZh[b];
            case Bf.NoteInvFull: return ItemName[a] + " · 背包已满";
            case Bf.NoteGotItem: return "拾取 " + ItemName[a];
            case Bf.NoteNoItem: return "背包没有 " + ItemName[Mathf.Clamp(a, 0, 2)];
            case Bf.NoteHpFull: return "生命值已满";
            case Bf.NoteHeal: return "医疗包 +30 HP";
            case Bf.NoteNoGun: return "当前没有主武器";
            case Bf.NoteAmmoFull: return "当前武器弹药已满";
            case Bf.NoteAmmo: return "弹药 +" + a;
            case Bf.NoteSightBad: return "当前武器无法安装红点瞄准镜";
            case Bf.NoteSightHave: return "该武器已装红点瞄准镜";
            case Bf.NoteSightOn: return "红点瞄准镜已装到 " + GunZh[Mathf.Clamp(a, 0, 8)];
            case Bf.NoteNade: return "手雷 ×" + a;
            case Bf.NoteAlly: return AllyName[Mathf.Clamp(a, 0, 1)] + " 倒下了";
            case Bf.NoteWave: return "敌军第 " + a + " 波来袭";
            default: return "";
        }
    }

    string PickupText()
    {
        if (frame.pickupKind == Bf.PickGun)
        {
            string n = frame.pickupAux >= 0 && frame.pickupAux < GunName.Length ? GunName[frame.pickupAux] : "武器";
            bool perm = (frame.pickupFlags & 1) != 0;
            bool had = (frame.pickupFlags & 2) != 0;
            return "F  " + (perm ? "开启武器箱 · " : "拾取 ") + n + (had ? "（已持有）" : "");
        }
        if (frame.pickupKind == Bf.PickOptic)
        {
            string n = OpticZh[Mathf.Clamp(frame.pickupAux, 0, 3)];
            bool can = (frame.pickupFlags & 1) != 0;
            bool already = (frame.pickupFlags & 2) != 0;
            if (!can) return "F  当前武器不能装 " + n + " 镜";
            if (already) return "F  该武器已装 " + n + " 镜";
            return "F  拾取并安装 " + n + " 镜";
        }
        string item = ItemName[Mathf.Clamp(frame.pickupAux, 0, 2)];
        return "F  拾取 " + item + ((frame.pickupFlags & 1) != 0 ? "（已满）" : "");
    }

    void DrawCross(bool head)
    {
        float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
        Color c = head ? new Color(1f, 0.3f, 0.25f) : new Color(1f, 1f, 1f, 0.9f);
        GUI.color = c;
        GUI.DrawTexture(new Rect(cx - 1, cy - 9, 2, 18), pixel);
        GUI.DrawTexture(new Rect(cx - 9, cy - 1, 18, 2), pixel);
        GUI.color = Color.white;
    }

    void DrawFill(Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), pixel);
        GUI.color = Color.white;
    }

    void DrawRect(Rect r, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(r, pixel);
        GUI.color = Color.white;
    }

    static void Label(GUIStyle shadow, GUIStyle text, Rect r, string s)
    {
        GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), s, shadow);
        GUI.Label(r, s, text);
    }

    static Vector3 ToU(float x, float y, float z) { return new Vector3(x, y, -z); }

    static Color LootColor(int aux)
    {
        if (aux == Bf.LootMed) return new Color(1f, 0.42f, 0.37f);
        if (aux == Bf.LootAmmo) return new Color(1f, 0.78f, 0.34f);
        if (aux == Bf.LootSight) return new Color(0.33f, 0.82f, 1f);
        if (aux >= Bf.LootOptic0) return new Color(0.55f, 0.85f, 1f);
        int wi = aux - Bf.LootGun0;
        if (wi == 1) return new Color(0.29f, 0.56f, 0.83f);
        if (wi == 2) return new Color(0.85f, 0.7f, 0.35f);
        return new Color(0.47f, 0.7f, 0.36f);
    }

    static Texture2D MakeScope()
    {
        const int n = 256;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        float c = (n - 1) * 0.5f;
        float rad = n * 0.46f;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
            if (d < rad - 2f) t.SetPixel(x, y, new Color(0, 0, 0, 0));
            else if (d < rad + 3f) t.SetPixel(x, y, new Color(0.05f, 0.05f, 0.05f, 0.95f));
            else t.SetPixel(x, y, new Color(0, 0, 0, 0.96f));
        }
        t.Apply();
        return t;
    }

    static AudioClip MakeNoise(float dur, float freq, float vol)
    {
        int rate = 22050;
        int samples = Mathf.Max(1, (int)(rate * dur));
        var data = new float[samples];
        var rnd = new System.Random(freq.GetHashCode());
        for (int i = 0; i < samples; i++)
        {
            float env = 1f - (float)i / samples;
            env *= env;
            float n = (float)(rnd.NextDouble() * 2.0 - 1.0);
            float tone = Mathf.Sin(i * freq * 2f * Mathf.PI / rate);
            data[i] = (n * 0.7f + tone * 0.3f) * env * vol;
        }
        var clip = AudioClip.Create("n", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void Play(AudioClip clip, float vol)
    {
        if (audioSrc && clip) audioSrc.PlayOneShot(clip, vol);
    }
}
