using HarmonyLib;
using OWML.Common;
using OWML.ModHelper;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace SunProofHotshotReadout
{
    public class SunProofHotshotReadout : ModBehaviour
    {
        public static SunProofHotshotReadout Instance;

        public void Awake()
        {
            Instance = this;
            // You won't be able to access OWML's mod helper in Awake.
            // So you probably don't want to do anything here.
            // Use Start() instead.
        }

        public void Start()
        {
            // Starting here, you'll have access to OWML's mod helper.
            ModHelper.Console.WriteLine($"My mod {nameof(SunProofHotshotReadout)} is loaded!", MessageType.Success);

            new Harmony("dokaloop.SunProofHotshotReadout").PatchAll(Assembly.GetExecutingAssembly());

            // Example of accessing game code.
            OnCompleteSceneLoad(OWScene.TitleScreen, OWScene.TitleScreen); // We start on title screen
            LoadManager.OnCompleteSceneLoad += OnCompleteSceneLoad;
        }

        // Bloom 勾选框：每帧读取配置，应用到当前活动相机（即时生效）
        public void Update()
        {
            var owCam = Locator.GetActiveCamera();
            if (owCam != null && owCam.postProcessingSettings != null)
            {
                owCam.postProcessingSettings.bloomEnabled = GetBool("bloom_enabled");
            }
        }

        public void OnCompleteSceneLoad(OWScene previousScene, OWScene newScene)
        {
            if (newScene != OWScene.SolarSystem) return;
            ModHelper.Console.WriteLine("Loaded into solar system!", MessageType.Success);
        }

        // 读 hex 颜色：空或解析失败返回 false（=不覆盖，用游戏默认）；成功返回 true 并输出颜色
        public static bool TryGetColor(string key, out Color c)
        {
            c = Color.white;
            string hex = Instance.ModHelper.Config.GetSettingsValue<string>(key);
            if (string.IsNullOrWhiteSpace(hex)) return false;
            if (!hex.StartsWith("#")) hex = "#" + hex;
            return ColorUtility.TryParseHtmlString(hex, out c);
        }

        public static bool GetBool(string key) => Instance.ModHelper.Config.GetSettingsValue<bool>(key);
        public static float GetFloat(string key) => Instance.ModHelper.Config.GetSettingsValue<float>(key);
    }

    [HarmonyPatch]
    public static class ReferenceFrameGUIColorPatch
    {
        private static readonly FieldInfo _fOriented = AccessTools.Field(typeof(ReferenceFrameGUI), "_orientedRelativeVelocity");
        private static readonly FieldInfo _fCurrent = AccessTools.Field(typeof(ReferenceFrameGUI), "_currentReferenceFrame");
        private static readonly FieldInfo _fBody = AccessTools.Field(typeof(ReferenceFrameGUI), "_activeBody");
        private static readonly FieldInfo _fMap = AccessTools.Field(typeof(ReferenceFrameGUI), "_isMapView");
        private static readonly FieldInfo _fReticule1 = AccessTools.Field(typeof(ReferenceFrameGUI), "_reticule1");
        private static readonly FieldInfo _fReticule2 = AccessTools.Field(typeof(ReferenceFrameGUI), "_reticule2");
        private static readonly FieldInfo _fReadout = AccessTools.Field(typeof(LockOnReticule), "_readout");

        // 描边粗细：(1,-1) 细；(2,-2) 明显
        private static readonly Vector2 OutlineDistance = new Vector2(1f, -1f);

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ReferenceFrameGUI), "UpdateRelativeMotion")]
        public static void UpdateRelativeMotion_Postfix(ReferenceFrameGUI __instance)
        {
            if (_fMap != null && (bool)_fMap.GetValue(__instance)) return;

            ReferenceFrame current = (ReferenceFrame)_fCurrent.GetValue(__instance);
            OWRigidbody body = (OWRigidbody)_fBody.GetValue(__instance);
            if (current == null || body == null) return;

            LockOnReticule ret = GetLockedReticule(__instance);
            if (ret == null) return;

            float z = ((Vector3)_fOriented.GetValue(__instance)).z;
            float dist = Vector3.Distance(body.GetWorldCenterOfMass(), current.GetPosition());
            bool inside = dist < SunProofHotshotReadout.GetFloat("distance_threshold");

            string colorKey, outlineKey;
            if (z > 1f)        // 接近（正速度）
            {
                colorKey = inside ? "inside_approaching_color" : "outside_approaching_color";
                outlineKey = inside ? "inside_approaching_outline" : "outside_approaching_outline";
            }
            else if (z < -1f)  // 远离（负速度）
            {
                colorKey = inside ? "inside_departing_color" : "outside_departing_color";
                outlineKey = inside ? "inside_departing_outline" : "outside_departing_outline";
            }
            else
            {
                // 接近 0：保留游戏默认色，不描边
                SetOutline(ret, false);
                return;
            }

            // 颜色：填了才覆盖，空=游戏默认（与描边互不影响）
            if (SunProofHotshotReadout.TryGetColor(colorKey, out Color c))
            {
                ret.SetColorWithoutAlpha(c);
            }

            // 描边：独立开关
            SetOutline(ret, SunProofHotshotReadout.GetBool(outlineKey));
        }

        private static LockOnReticule GetLockedReticule(ReferenceFrameGUI gui)
        {
            LockOnReticule r1 = _fReticule1?.GetValue(gui) as LockOnReticule;
            if (r1 != null && r1.GetLockState() == LockOnReticule.LockState.LOCK) return r1;
            LockOnReticule r2 = _fReticule2?.GetValue(gui) as LockOnReticule;
            if (r2 != null && r2.GetLockState() == LockOnReticule.LockState.LOCK) return r2;
            return null;
        }

        private static void SetOutline(LockOnReticule reticule, bool on)
        {
            Text readout = _fReadout?.GetValue(reticule) as Text;
            if (readout == null) return;
            Outline o = readout.GetComponent<Outline>() ?? readout.gameObject.AddComponent<Outline>();
            o.effectColor = Color.black;
            o.effectDistance = OutlineDistance;
            o.enabled = on;
            readout.SetVerticesDirty();
        }
    }
}