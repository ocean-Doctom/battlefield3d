using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Battlefield3D.Core;
using Battlefield3D.UI;

namespace Battlefield3D.Menu
{
    /// <summary>
    /// 出战干员选择场景：冷灰整备室旋转台 + 底部英雄条。
    /// 只展示可出战干员，试用角色不进入此界面。
    /// </summary>
    public class CharacterSelectController : MonoBehaviour
    {
        struct HeroOption
        {
            public string Name;
            public string Role;
            public string Detail;
            public bool Unlocked;
            public string ResourceId;
        }

        static readonly HeroOption[] Heroes =
        {
            new HeroOption
            {
                Name = "干员01",
                Role = "突击",
                Detail = "一技能：近战 / 突击 / 压制 / 远程\n共享 1500 能量核心\n蜂医自疗血包",
                Unlocked = true,
                ResourceId = "hero01"
            },
            new HeroOption
            {
                Name = "干员02",
                Role = "改造者",
                Detail = "写实特战体型，来自 FPS Sample\n与现有干员共用四形态武器\n风格和二次元不统一时，后续再调整",
                Unlocked = true,
                ResourceId = "terraformer"
            },
            new HeroOption
            {
                Name = "干员03",
                Role = "机兵",
                Detail = "重装机体，来自 FPS Sample\n与现有干员共用四形态武器\n风格和二次元不统一时，后续再调整",
                Unlocked = true,
                ResourceId = "robot"
            },
            new HeroOption { Name = "干员04", Role = "未开放", Detail = "后续开放", Unlocked = false, ResourceId = "" }
        };

        static readonly string[] StageNames = { "南侧院落", "西侧民宅", "中心街区", "东侧仓库", "北侧教堂高地" };

        static readonly Color Glass = new Color(0.05f, 0.07f, 0.10f, 0.82f);
        static readonly Color GlassBorder = new Color(1f, 1f, 1f, 0.18f);
        static readonly Color Mint = new Color(0.098f, 0.961f, 0.573f, 1f);
        static readonly Color Gold = new Color(0.98f, 0.80f, 0.22f, 1f);
        static readonly Color Muted = new Color(0.70f, 0.76f, 0.82f, 1f);

        const string BattleScene = "TownMap_Whitebox";

        GameSettingsManager settings;
        UiDocumentHandle ui;
        Transform turntable;
        Transform heroAnchor;
        Label nameLabel;
        Label roleLabel;
        Label detailLabel;
        Label stageLabel;
        Label toastLabel;
        Label deployLabel;
        readonly VisualElement[] cards = new VisualElement[Heroes.Length];
        int selected;
        bool dragging;
        bool deploying;
        float toastTimer;
        float yaw = 180f;

        void Awake()
        {
            Time.timeScale = 1f;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            settings = GameSettingsManager.EnsureInstance();
            BuildStage();
            BuildUi();
            int start = 0;
            if (settings != null)
            {
                for (int i = 0; i < Heroes.Length; i++)
                {
                    if (Heroes[i].Unlocked && Heroes[i].ResourceId == settings.SelectedCharacterId)
                    {
                        start = i;
                        break;
                    }
                }
            }
            ShowHero(start);
        }

        void OnDestroy()
        {
            ui?.Dispose();
            ui = null;
        }

        void Update()
        {
            if (toastTimer > 0f)
            {
                toastTimer -= Time.deltaTime;
                if (toastTimer <= 0f && toastLabel != null)
                    toastLabel.style.display = DisplayStyle.None;
            }
            if (!dragging && turntable)
            {
                yaw += 12f * Time.deltaTime;
                turntable.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        void BuildStage()
        {
            var camGo = new GameObject("SelectCamera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.045f, 0.055f, 0.07f);
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 40f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(0f, 1.42f, -3.85f);
            camGo.transform.rotation = Quaternion.Euler(6f, 0f, 0f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = cam.backgroundColor;
            RenderSettings.fogStartDistance = 7f;
            RenderSettings.fogEndDistance = 18f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.20f, 0.26f);
            RenderSettings.ambientEquatorColor = new Color(0.10f, 0.12f, 0.15f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.05f, 0.06f);

            AddLight("KeyLight", new Vector3(28f, -36f, 0f), new Color(0.95f, 0.97f, 1f), 1.25f, true);
            AddLight("RimLight", new Vector3(16f, 150f, 0f), new Color(0.28f, 0.78f, 0.96f), 0.9f, false);
            AddLight("FillLight", new Vector3(10f, 48f, 0f), new Color(0.42f, 0.48f, 0.54f), 0.4f, false);

            var floorMat = Matte(new Color(0.11f, 0.13f, 0.16f));
            var podiumMat = Matte(new Color(0.16f, 0.18f, 0.22f));
            var ringMat = Matte(Mint);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "SelectFloor";
            floor.transform.localScale = new Vector3(4.5f, 1f, 4.5f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;
            StripColliders(floor);

            turntable = new GameObject("Turntable").transform;
            turntable.localRotation = Quaternion.Euler(0f, yaw, 0f);

            var podium = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            podium.name = "Podium";
            podium.transform.SetParent(turntable, false);
            podium.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            podium.transform.localScale = new Vector3(2.4f, 0.05f, 2.4f);
            podium.GetComponent<Renderer>().sharedMaterial = podiumMat;
            StripColliders(podium);

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "PodiumRing";
            ring.transform.SetParent(turntable, false);
            ring.transform.localPosition = new Vector3(0f, 0.012f, 0f);
            ring.transform.localScale = new Vector3(2.62f, 0.012f, 2.62f);
            ring.GetComponent<Renderer>().sharedMaterial = ringMat;
            StripColliders(ring);

            heroAnchor = new GameObject("HeroAnchor").transform;
            heroAnchor.SetParent(turntable, false);
            heroAnchor.localPosition = new Vector3(0f, 0.1f, 0f);
        }

        void BuildUi()
        {
            ui = new UiDocumentHandle("CharacterSelect_UIDocument", 60, 48, alwaysScaleWithScreen: true);
            var root = ui.Root;
            root.pickingMode = PickingMode.Ignore;

            var drag = new VisualElement();
            UiKit.FillParent(drag);
            drag.pickingMode = PickingMode.Position;
            drag.RegisterCallback<PointerDownEvent>(evt =>
            {
                dragging = true;
                drag.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            drag.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!drag.HasPointerCapture(evt.pointerId) || turntable == null) return;
                yaw += evt.deltaPosition.x * 0.45f;
                turntable.localRotation = Quaternion.Euler(0f, yaw, 0f);
            });
            drag.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (drag.HasPointerCapture(evt.pointerId)) drag.ReleasePointer(evt.pointerId);
                dragging = false;
            });
            root.Add(drag);

            var back = MakeButton("返回", BackToMap, 108, 40, Glass, Color.white, 15);
            back.style.position = Position.Absolute;
            back.style.left = 28;
            back.style.top = 22;
            UiKit.SetBorder(back, 1, GlassBorder);
            root.Add(back);

            int stage = settings ? Mathf.Clamp(settings.SelectedStage, 1, StageNames.Length) : 1;
            stageLabel = UiKit.Label($"第 {stage} 关 · {StageNames[stage - 1]}", 16, Gold, ui.SdfFont, true);
            stageLabel.style.position = Position.Absolute;
            stageLabel.style.right = 32;
            stageLabel.style.top = 30;
            root.Add(stageLabel);

            var dossier = new VisualElement();
            dossier.pickingMode = PickingMode.Ignore;
            dossier.style.position = Position.Absolute;
            dossier.style.left = 36;
            dossier.style.top = 110;
            dossier.style.width = 340;
            root.Add(dossier);

            nameLabel = UiKit.Label("", 40, Color.white, ui.SdfFont, true);
            dossier.Add(nameLabel);
            roleLabel = UiKit.Label("", 16, Mint, ui.SdfFont, true);
            roleLabel.style.marginTop = 4;
            dossier.Add(roleLabel);
            detailLabel = UiKit.Label("", 14, Muted, ui.SdfFont, false);
            detailLabel.style.whiteSpace = WhiteSpace.Normal;
            detailLabel.style.marginTop = 14;
            dossier.Add(detailLabel);

            toastLabel = UiKit.Label("", 15, Gold, ui.SdfFont, true);
            toastLabel.style.position = Position.Absolute;
            toastLabel.style.top = 78;
            toastLabel.style.left = 0;
            toastLabel.style.right = 0;
            toastLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            toastLabel.style.display = DisplayStyle.None;
            root.Add(toastLabel);

            var bar = new VisualElement();
            bar.style.position = Position.Absolute;
            bar.style.left = 0;
            bar.style.right = 0;
            bar.style.bottom = 0;
            bar.style.height = 196;
            bar.style.backgroundColor = new Color(0.03f, 0.045f, 0.06f, 0.88f);
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.paddingLeft = 28;
            bar.style.paddingRight = 28;
            bar.style.borderTopWidth = 1;
            bar.style.borderTopColor = GlassBorder;
            root.Add(bar);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.flexGrow = 1;
            bar.Add(row);

            for (int i = 0; i < Heroes.Length; i++)
            {
                int index = i;
                var card = new VisualElement();
                card.style.width = 138;
                card.style.height = 156;
                card.style.marginRight = 14;
                card.style.paddingLeft = 12;
                card.style.paddingRight = 12;
                card.style.paddingTop = 12;
                card.style.paddingBottom = 12;
                card.style.justifyContent = Justify.FlexEnd;
                UiKit.SetRadius(card, 6);
                card.RegisterCallback<ClickEvent>(evt =>
                {
                    OnHeroClicked(index);
                    evt.StopPropagation();
                });
                var role = UiKit.Label(Heroes[i].Role, 12, Heroes[i].Unlocked ? Mint : Muted, ui.SdfFont, true);
                card.Add(role);
                var nm = UiKit.Label(Heroes[i].Name, 18, Color.white, ui.SdfFont, true);
                nm.style.marginTop = 6;
                card.Add(nm);
                if (!Heroes[i].Unlocked)
                {
                    var lockLbl = UiKit.Label("未解锁", 12, new Color(0.55f, 0.60f, 0.66f), ui.SdfFont, false);
                    lockLbl.style.marginTop = 4;
                    card.Add(lockLbl);
                }
                cards[i] = card;
                row.Add(card);
            }

            var deploy = MakeButton("出击", ConfirmDeploy, 168, 64, Mint, new Color(0.04f, 0.06f, 0.07f), 22);
            UiKit.SetRadius(deploy, 8);
            bar.Add(deploy);
            deployLabel = deploy.Q<Label>();
        }

        void OnHeroClicked(int index)
        {
            if (!Heroes[index].Unlocked)
            {
                ShowToast("该干员尚未开放");
                return;
            }
            ShowHero(index);
        }

        void ShowHero(int index)
        {
            selected = index;
            var hero = Heroes[index];
            if (nameLabel != null) nameLabel.text = hero.Name;
            if (roleLabel != null) roleLabel.text = hero.Role;
            if (detailLabel != null) detailLabel.text = hero.Detail;
            PlaceHeroVisual(index);
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] == null) continue;
                bool on = i == index;
                cards[i].style.backgroundColor = on
                    ? new Color(0.08f, 0.16f, 0.13f, 0.96f)
                    : new Color(0.07f, 0.09f, 0.12f, Heroes[i].Unlocked ? 0.9f : 0.55f);
                UiKit.SetBorder(cards[i], on ? 2.5f : 1f, on ? Gold : GlassBorder);
            }
        }

        void PlaceHeroVisual(int index)
        {
            if (!heroAnchor) return;
            for (int c = heroAnchor.childCount - 1; c >= 0; c--)
                Destroy(heroAnchor.GetChild(c).gameObject);

            string id = Heroes[index].ResourceId;
            if (string.IsNullOrEmpty(id)) return;
            var hero = Resources.Load<GameObject>("Characters/" + id);
            if (!hero)
            {
                if (id != "hero01") ShowToast("该干员模型还在导入");
                return;
            }

            var visual = Instantiate(hero, heroAnchor);
            visual.name = "HeroPreview";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            foreach (var animator in visual.GetComponentsInChildren<Animator>(true))
                animator.enabled = false;
            if (FpsSampleLook.IsSampleCharacter(id))
                FpsSampleLook.ApplyCharacter(visual);
            StripColliders(visual);

            bool has = false;
            float minY = 0f, maxY = 0f;
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r || !r.enabled) continue;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer skin) mesh = skin.sharedMesh;
                else
                {
                    var filter = r.GetComponent<MeshFilter>();
                    if (filter) mesh = filter.sharedMesh;
                }
                if (!mesh) continue;
                Vector3 center = mesh.bounds.center;
                Vector3 ext = mesh.bounds.extents;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    Vector3 world = r.transform.TransformPoint(new Vector3(center.x + ix * ext.x, center.y + iy * ext.y, center.z + iz * ext.z));
                    float y = heroAnchor.InverseTransformPoint(world).y;
                    if (!has) { minY = maxY = y; has = true; }
                    else
                    {
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            float height = maxY - minY;
            if (has && height > 0.05f)
            {
                float scale = 1.72f / height;
                visual.transform.localScale = Vector3.one * scale;
                visual.transform.localPosition = new Vector3(0f, -minY * scale, 0f);
            }
        }

        void ConfirmDeploy()
        {
            if (deploying) return;
            if (!Heroes[selected].Unlocked)
            {
                ShowToast("请选择已开放的干员");
                return;
            }
            deploying = true;
            if (settings != null)
                settings.SetSelectedCharacter(Heroes[selected].ResourceId, Heroes[selected].Name);
            if (deployLabel != null) deployLabel.text = "进入战场";
            StartCoroutine(DeployRoutine());
        }

        IEnumerator DeployRoutine()
        {
            var op = SceneManager.LoadSceneAsync(BattleScene);
            while (op != null && !op.isDone)
                yield return null;
        }

        void BackToMap()
        {
            if (deploying) return;
            SceneManager.LoadScene("MainMenu");
        }

        void ShowToast(string msg)
        {
            if (toastLabel == null) return;
            toastLabel.text = msg;
            toastLabel.style.display = DisplayStyle.Flex;
            toastTimer = 1.8f;
        }

        VisualElement MakeButton(string text, System.Action onClick, float w, float h, Color bg, Color fg, int size)
        {
            var btn = new VisualElement();
            btn.style.width = w;
            btn.style.height = h;
            btn.style.backgroundColor = bg;
            btn.style.alignItems = Align.Center;
            btn.style.justifyContent = Justify.Center;
            UiKit.SetRadius(btn, 5);
            btn.Add(UiKit.Label(text, size, fg, ui.SdfFont, true));
            btn.RegisterCallback<ClickEvent>(evt =>
            {
                onClick?.Invoke();
                evt.StopPropagation();
            });
            return btn;
        }

        static void AddLight(string name, Vector3 euler, Color color, float intensity, bool shadows)
        {
            var go = new GameObject(name);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            go.transform.rotation = Quaternion.Euler(euler);
        }

        static Material Matte(Color color)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var mat = new Material(shader) { color = color };
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.06f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.06f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            return mat;
        }

        static void StripColliders(GameObject go)
        {
            var cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i]) Destroy(cols[i]);
            }
        }
    }
}
