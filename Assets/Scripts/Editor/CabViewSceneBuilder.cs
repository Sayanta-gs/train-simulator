using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TrainCab.EditorTools
{
    /// <summary>
    /// Builds the greybox CabView scene (plan step S5): a modern first-person train cab with a
    /// wide windscreen, a sloped instrument panel (speedometer, brake gauge, screens), wraparound
    /// side consoles, a master controller and a brake lever, plus a static preview track so the
    /// framing can be judged. The preview track is replaced in step S6.
    ///
    /// Coordinates are metres. Rail top is y = 0 and the train faces +Z. Per decision D4 the cab
    /// never moves; the world will scroll toward -Z past it.
    ///
    /// Objects meant to be driven by scripts later (S12/S13):
    ///   Cab/Dashboard/InstrumentPanel/Speedometer/NeedlePivot   rotate local Z: 120 (0) .. -120 (max)
    ///   Cab/Dashboard/InstrumentPanel/BrakeGauge/NeedlePivot    same convention
    ///   Cab/Dashboard/MasterController/LeverPivot               rotate local X (forward = power)
    ///   Cab/Dashboard/BrakeController/LeverPivot                rotate local X
    ///
    /// Run from the menu (Tools > Train Cab > Build CabView Scene) or in batch mode:
    /// Unity -batchmode -quit -projectPath . -executeMethod TrainCab.EditorTools.CabViewSceneBuilder.Build
    /// </summary>
    public static class CabViewSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/CabView.unity";
        const string CabPrefabPath = "Assets/Prefabs/Cab.prefab";
        const string MaterialFolder = "Assets/Art/Materials";

        // Cab shell.
        const float HalfWidth = 1.4f;
        const float FloorY = 1.5f;
        const float RoofY = 3.7f;
        const float FrontZ = 1.6f;
        const float BackZ = -2.0f;
        const float Wall = 0.08f;

        // Front windscreen opening.
        const float WindscreenHalfWidth = 1.25f;
        const float WindscreenBottom = 2.45f;
        const float WindscreenTop = 3.4f;

        // Side window openings (both side walls).
        const float SideWindowRearZ = -0.6f;
        const float SideWindowFrontZ = 1.3f;
        const float SideWindowBottom = 2.45f;
        const float SideWindowTop = 3.3f;

        // Seated driver: eye 1.35 m above the cab floor, looking slightly down at the panel.
        // Everything on the console stays below the eye-to-windscreen-bottom sightline so the
        // track remains fully visible.
        static readonly Vector3 EyePosition = new Vector3(0f, FloorY + 1.35f, 0f);
        const float EyePitchDegrees = 8f;

        // Sloped instrument panel (faces the driver).
        static readonly Vector3 PanelCenter = new Vector3(0f, 2.37f, 1.05f);
        const float PanelTiltDegrees = 34f;   // tilt back from vertical
        const float PanelHalfWidth = 0.9f;
        const float PanelHeight = 0.38f;      // along the slope
        const float WingWidth = 0.46f;
        const float WingYawDegrees = 28f;     // side consoles wrap toward the driver

        // Lever shelf in front of the panel.
        const float ShelfTopY = 2.21f;
        const float ShelfFrontZ = 0.55f;
        const float LeverZ = 0.72f;
        const float LeverX = 0.55f;

        // Gauge dial sweep, clockwise from the zero mark.
        const float GaugeZeroAngle = -120f;
        const float GaugeSweep = 240f;

        // Preview track (standard gauge).
        const float RailHalfGauge = 0.7175f;
        const float RailHalfWidth = 0.035f;
        const float SleeperSpacing = 0.65f;

        [MenuItem("Tools/Train Cab/Build CabView Scene")]
        static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog(
                    "Rebuild CabView scene?",
                    $"{ScenePath} and {CabPrefabPath} will be overwritten.",
                    "Rebuild", "Cancel"))
                return;

            Build();
        }

        public static void Build()
        {
            EnsureFolder(MaterialFolder);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Scenes");

            var mats = new CabMaterials();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupLighting();

            GameObject cab = BuildCab(mats);
            PrefabUtility.SaveAsPrefabAssetAndConnect(cab, CabPrefabPath, InteractionMode.AutomatedAction);

            BuildPreviewTrack(mats);

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new IOException($"Could not save {ScenePath}");

            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[CabViewSceneBuilder] Built {ScenePath} and {CabPrefabPath}");
        }

        // ------------------------------------------------------------- shell

        static GameObject BuildCab(CabMaterials m)
        {
            var cab = new GameObject("Cab");
            BuildShell(cab.transform, m);
            BuildDashboard(cab.transform, m);
            BuildWindscreenDetails(cab.transform, m);

            // Soft interior fill so the cab is readable while the roof shadows the sun.
            var fill = new GameObject("CabFillLight");
            fill.transform.SetParent(cab.transform, false);
            fill.transform.localPosition = new Vector3(0f, RoofY - 0.25f, 0.3f);
            var fillLight = fill.AddComponent<Light>();
            fillLight.type = LightType.Point;
            fillLight.range = 4f;
            fillLight.intensity = 1.2f;
            fillLight.color = new Color(1f, 0.96f, 0.9f);
            fillLight.shadows = LightShadows.None;

            BuildCamera(cab.transform);
            return cab;
        }

        static void BuildShell(Transform cab, CabMaterials m)
        {
            Transform body = Group("Body", cab);

            BoxMinMax("Floor", body, new Vector3(-HalfWidth, FloorY - 0.1f, BackZ), new Vector3(HalfWidth, FloorY, FrontZ), m.Interior);
            BoxMinMax("Roof", body, new Vector3(-HalfWidth - Wall, RoofY, BackZ - Wall), new Vector3(HalfWidth + Wall, RoofY + 0.1f, FrontZ + Wall), m.Interior);
            BoxMinMax("BackWall", body, new Vector3(-HalfWidth, FloorY, BackZ - Wall), new Vector3(HalfWidth, RoofY, BackZ), m.Interior);
            BoxMinMax("Underframe", body, new Vector3(-HalfWidth, 0.9f, BackZ), new Vector3(HalfWidth, FloorY - 0.1f, FrontZ + Wall), m.Frame);

            // Front wall: four panels around one wide windscreen. No centre post: the driver
            // sits on the centreline, so a post would hide the track.
            Transform front = Group("FrontWall", body);
            BoxMinMax("Lower", front, new Vector3(-HalfWidth, FloorY, FrontZ), new Vector3(HalfWidth, WindscreenBottom, FrontZ + Wall), m.Interior);
            BoxMinMax("Upper", front, new Vector3(-HalfWidth, WindscreenTop, FrontZ), new Vector3(HalfWidth, RoofY, FrontZ + Wall), m.Interior);
            BoxMinMax("PillarLeft", front, new Vector3(-HalfWidth, WindscreenBottom, FrontZ), new Vector3(-WindscreenHalfWidth, WindscreenTop, FrontZ + Wall), m.Frame);
            BoxMinMax("PillarRight", front, new Vector3(WindscreenHalfWidth, WindscreenBottom, FrontZ), new Vector3(HalfWidth, WindscreenTop, FrontZ + Wall), m.Frame);

            BuildSideWall("LeftWall", body, -1f, m);
            BuildSideWall("RightWall", body, 1f, m);
        }

        static void BuildSideWall(string name, Transform parent, float side, CabMaterials m)
        {
            Transform wall = Group(name, parent);
            float xIn = side * HalfWidth;
            float xOut = side * (HalfWidth + Wall);
            float xMin = Mathf.Min(xIn, xOut);
            float xMax = Mathf.Max(xIn, xOut);
            float zFront = FrontZ + Wall;

            BoxMinMax("Lower", wall, new Vector3(xMin, FloorY, BackZ), new Vector3(xMax, SideWindowBottom, zFront), m.Interior);
            BoxMinMax("Upper", wall, new Vector3(xMin, SideWindowTop, BackZ), new Vector3(xMax, RoofY, zFront), m.Interior);
            BoxMinMax("Rear", wall, new Vector3(xMin, SideWindowBottom, BackZ), new Vector3(xMax, SideWindowTop, SideWindowRearZ), m.Interior);
            BoxMinMax("Front", wall, new Vector3(xMin, SideWindowBottom, SideWindowFrontZ), new Vector3(xMax, SideWindowTop, zFront), m.Frame);
        }

        static void BuildWindscreenDetails(Transform cab, CabMaterials m)
        {
            Transform details = Group("WindscreenDetails", cab);

            // Roller sun-visor housing across the top of the windscreen.
            BoxMinMax("SunVisorHousing", details,
                new Vector3(-WindscreenHalfWidth + 0.05f, WindscreenTop, FrontZ - 0.12f),
                new Vector3(WindscreenHalfWidth - 0.05f, WindscreenTop + 0.06f, FrontZ), m.Frame);

            // Two parked wipers on the outside of the glass.
            BoxLocal("WiperLeft", details, new Vector3(-0.62f, WindscreenBottom + 0.04f, FrontZ + Wall + 0.02f),
                new Vector3(0.9f, 0.015f, 0.012f), m.Frame, Quaternion.Euler(0f, 0f, 3f));
            BoxLocal("WiperRight", details, new Vector3(0.5f, WindscreenBottom + 0.04f, FrontZ + Wall + 0.02f),
                new Vector3(0.9f, 0.015f, 0.012f), m.Frame, Quaternion.Euler(0f, 0f, 3f));
        }

        // --------------------------------------------------------- dashboard

        static void BuildDashboard(Transform cab, CabMaterials m)
        {
            Transform dash = Group("Dashboard", cab);

            float tiltRad = PanelTiltDegrees * Mathf.Deg2Rad;
            float halfSlope = PanelHeight * 0.5f;
            float panelBottomY = PanelCenter.y - halfSlope * Mathf.Cos(tiltRad);
            float panelBottomZ = PanelCenter.z - halfSlope * Mathf.Sin(tiltRad);
            float panelTopZ = PanelCenter.z + halfSlope * Mathf.Sin(tiltRad);
            float glareShieldTop = WindscreenBottom - 0.01f;

            // Console body under and behind the sloped panel, and the glare shield that runs to the windscreen.
            BoxMinMax("ConsoleBody", dash, new Vector3(-PanelHalfWidth, FloorY, panelBottomZ), new Vector3(PanelHalfWidth, panelBottomY, FrontZ), m.Dashboard);
            BoxMinMax("GlareShield", dash, new Vector3(-HalfWidth, panelBottomY, panelTopZ), new Vector3(HalfWidth, glareShieldTop, FrontZ), m.PanelSurface);

            // Lever shelf in front of the panel, with a solid front down to the floor.
            BoxMinMax("Shelf", dash, new Vector3(-PanelHalfWidth, ShelfTopY - 0.04f, ShelfFrontZ), new Vector3(PanelHalfWidth, ShelfTopY, panelBottomZ), m.Dashboard);
            BoxMinMax("ShelfFront", dash, new Vector3(-PanelHalfWidth, FloorY, ShelfFrontZ + 0.05f), new Vector3(PanelHalfWidth, ShelfTopY - 0.04f, panelBottomZ), m.Dashboard);

            BuildInstrumentPanel(dash, m);
            BuildWing("LeftConsole", dash, -1f, m);
            BuildWing("RightConsole", dash, 1f, m);

            BuildLever("MasterController", dash, new Vector3(-LeverX, ShelfTopY, LeverZ), -15f, m.ControlGrip, m);
            BuildLever("BrakeController", dash, new Vector3(LeverX, ShelfTopY, LeverZ), 10f, m.Accent, m);
        }

        /// <summary>Main sloped panel. Local frame: +X right, +Y up the slope, -Z toward the driver.</summary>
        static void BuildInstrumentPanel(Transform dash, CabMaterials m)
        {
            Transform panel = Group("InstrumentPanel", dash);
            panel.localPosition = PanelCenter;
            panel.localRotation = Quaternion.Euler(PanelTiltDegrees, 0f, 0f);

            BoxLocal("Surface", panel, new Vector3(0f, 0f, 0.025f), new Vector3(PanelHalfWidth * 2f, PanelHeight, 0.05f), m.PanelSurface);

            BuildScreen("ScreenLeft", panel, new Vector2(-0.62f, 0f), new Vector2(0.33f, 0.22f), m);
            BuildGauge("Speedometer", panel, new Vector2(-0.2f, 0f), majorTicks: 13, minorPerMajor: 1, redFromFraction: 200f / 240f, m);
            BuildGauge("BrakeGauge", panel, new Vector2(0.2f, 0f), majorTicks: 11, minorPerMajor: 1, redFromFraction: 2f, m);
            BuildScreen("ScreenRight", panel, new Vector2(0.62f, 0f), new Vector2(0.33f, 0.22f), m);
        }

        /// <summary>Side console that wraps toward the driver from the edge of the main panel.</summary>
        static void BuildWing(string name, Transform dash, float side, CabMaterials m)
        {
            var pivot = new Vector3(side * PanelHalfWidth, PanelCenter.y, PanelCenter.z);
            float yaw = side * WingYawDegrees;

            // Sloped top surface, same tilt as the main panel.
            Transform wing = Group(name, dash);
            wing.localPosition = pivot;
            wing.localRotation = Quaternion.Euler(PanelTiltDegrees, yaw, 0f);
            BoxLocal("Surface", wing, new Vector3(side * WingWidth * 0.5f, 0f, 0.025f), new Vector3(WingWidth, PanelHeight, 0.05f), m.PanelSurface);

            // Body filling down to the floor (yaw only).
            Transform body = Group(name + "Body", dash);
            body.localPosition = pivot;
            body.localRotation = Quaternion.Euler(0f, yaw, 0f);
            float bodyTop = -PanelHeight * 0.5f * Mathf.Cos(PanelTiltDegrees * Mathf.Deg2Rad);
            BoxMinMax("Body", body,
                new Vector3(side > 0f ? 0f : -WingWidth, FloorY - PanelCenter.y, -0.1f),
                new Vector3(side > 0f ? WingWidth : 0f, bodyTop, 0.25f), m.Dashboard);

            if (side < 0f)
            {
                BuildScreen("Screen", wing, new Vector2(-0.23f, 0.05f), new Vector2(0.3f, 0.17f), m);
                BuildButton("ButtonGreen", wing, new Vector2(-0.33f, -0.12f), 0.03f, m.ButtonGreen);
                BuildButton("ButtonYellow", wing, new Vector2(-0.23f, -0.12f), 0.03f, m.ButtonYellow);
                BuildButton("ButtonWhite", wing, new Vector2(-0.13f, -0.12f), 0.03f, m.ButtonWhite);
            }
            else
            {
                Material[] grid = { m.ButtonGreen, m.ButtonWhite, m.ButtonYellow, m.ButtonWhite, m.ButtonGreen, m.ButtonWhite };
                for (int i = 0; i < grid.Length; i++)
                {
                    float x = 0.08f + (i % 3) * 0.08f;
                    float y = i < 3 ? 0.06f : -0.04f;
                    BuildButton($"Button_{i}", wing, new Vector2(x, y), 0.03f, grid[i]);
                }

                // Emergency stop: yellow collar with a red mushroom head.
                Transform estop = Group("EmergencyStop", wing);
                estop.localPosition = new Vector3(0.37f, 0.01f, 0f);
                CylinderLocal("Collar", estop, new Vector3(0f, 0f, -0.006f), 0.085f, 0.012f, FaceDriver, m.ButtonYellow);
                CylinderLocal("Head", estop, new Vector3(0f, 0f, -0.027f), 0.065f, 0.03f, FaceDriver, m.Accent);
            }
        }

        /// <summary>Analogue gauge with ticks and a needle. Needle angle: 120 at zero, -120 at full scale.</summary>
        static void BuildGauge(string name, Transform panel, Vector2 at, int majorTicks, int minorPerMajor, float redFromFraction, CabMaterials m)
        {
            const float bezelDiameter = 0.24f;
            const float faceDiameter = 0.21f;
            const float tickOuterRadius = 0.095f;

            Transform gauge = Group(name, panel);
            gauge.localPosition = new Vector3(at.x, at.y, 0f);

            CylinderLocal("Bezel", gauge, new Vector3(0f, 0f, -0.01f), bezelDiameter, 0.02f, FaceDriver, m.Bezel);
            CylinderLocal("Face", gauge, new Vector3(0f, 0f, -0.022f), faceDiameter, 0.004f, FaceDriver, m.GaugeFace);

            Transform ticks = Group("Ticks", gauge);
            int steps = (majorTicks - 1) * (minorPerMajor + 1);
            for (int i = 0; i <= steps; i++)
            {
                float fraction = (float)i / steps;
                bool major = i % (minorPerMajor + 1) == 0;
                float length = major ? 0.022f : 0.011f;
                float width = major ? 0.006f : 0.004f;
                float angle = GaugeZeroAngle + GaugeSweep * fraction;
                float radius = tickOuterRadius - length * 0.5f;
                float rad = angle * Mathf.Deg2Rad;

                BoxLocal($"Tick_{i:00}", ticks,
                    new Vector3(Mathf.Sin(rad) * radius, Mathf.Cos(rad) * radius, -0.0255f),
                    new Vector3(width, length, 0.002f),
                    fraction >= redFromFraction ? m.GaugeRed : m.GaugeTick,
                    Quaternion.Euler(0f, 0f, -angle));
            }

            // The pivot is what a speed script rotates; the needle hangs off it.
            Transform pivot = Group("NeedlePivot", gauge);
            pivot.localPosition = new Vector3(0f, 0f, -0.029f);
            pivot.localRotation = Quaternion.Euler(0f, 0f, -GaugeZeroAngle);
            BoxLocal("Needle", pivot, new Vector3(0f, 0.035f, 0f), new Vector3(0.006f, 0.1f, 0.003f), m.Needle);

            CylinderLocal("Cap", gauge, new Vector3(0f, 0f, -0.033f), 0.025f, 0.008f, FaceDriver, m.Bezel);
        }

        /// <summary>Display screen with a few glowing bars standing in for UI content.</summary>
        static void BuildScreen(string name, Transform parent, Vector2 at, Vector2 size, CabMaterials m)
        {
            Transform screen = Group(name, parent);
            screen.localPosition = new Vector3(at.x, at.y, 0f);

            BoxLocal("Bezel", screen, new Vector3(0f, 0f, -0.01f), new Vector3(size.x + 0.025f, size.y + 0.025f, 0.02f), m.Frame);
            BoxLocal("Display", screen, new Vector3(0f, 0f, -0.021f), new Vector3(size.x, size.y, 0.004f), m.Screen);

            float w = size.x;
            float h = size.y;
            BoxLocal("BarTop", screen, new Vector3(-w * 0.12f, h * 0.28f, -0.0235f), new Vector3(w * 0.6f, h * 0.07f, 0.001f), m.ScreenGreen);
            BoxLocal("BarMiddle", screen, new Vector3(-w * 0.2f, h * 0.05f, -0.0235f), new Vector3(w * 0.45f, h * 0.07f, 0.001f), m.ScreenAmber);
            BoxLocal("BarBottom", screen, new Vector3(-w * 0.05f, -h * 0.18f, -0.0235f), new Vector3(w * 0.75f, h * 0.07f, 0.001f), m.ScreenCyan);
        }

        static void BuildButton(string name, Transform parent, Vector2 at, float diameter, Material mat)
        {
            const float height = 0.015f;
            CylinderLocal(name, parent, new Vector3(at.x, at.y, -height * 0.5f), diameter, height, FaceDriver, mat);
        }

        /// <summary>Lever on the shelf: housing with slot, pivot, arm and a T-grip.</summary>
        static void BuildLever(string name, Transform parent, Vector3 shelfPoint, float tiltDegrees, Material gripMat, CabMaterials m)
        {
            Transform lever = Group(name, parent);
            lever.localPosition = shelfPoint;

            BoxLocal("Housing", lever, new Vector3(0f, 0.03f, 0f), new Vector3(0.12f, 0.06f, 0.24f), m.Frame);
            BoxLocal("Slot", lever, new Vector3(0f, 0.0605f, 0f), new Vector3(0.03f, 0.002f, 0.18f), m.PanelSurface);

            Transform pivot = Group("LeverPivot", lever);
            pivot.localPosition = new Vector3(0f, 0.06f, 0f);
            pivot.localRotation = Quaternion.Euler(tiltDegrees, 0f, 0f);
            BoxLocal("Arm", pivot, new Vector3(0f, 0.09f, 0f), new Vector3(0.022f, 0.18f, 0.022f), m.Bezel);
            CylinderLocal("Grip", pivot, new Vector3(0f, 0.19f, 0f), 0.035f, 0.13f, Quaternion.Euler(0f, 0f, 90f), gripMat);
        }

        static void BuildCamera(Transform cab)
        {
            Transform rig = Group("CameraRig", cab);
            rig.localPosition = EyePosition;
            rig.localRotation = Quaternion.Euler(EyePitchDegrees, 0f, 0f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rig, false);

            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 500f;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
        }

        // ------------------------------------------------------- environment

        static void SetupLighting()
        {
            var sunGo = new GameObject("Directional Light");
            sunGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");

            // Trilight ambient works without a lighting bake, which keeps the greybox predictable.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.70f, 0.80f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.47f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.23f, 0.20f);

            // Fog hides the far end of the track, where chunks will be recycled in S8.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 400f;
            RenderSettings.fogColor = new Color(0.75f, 0.82f, 0.90f);
        }

        static void BuildPreviewTrack(CabMaterials m)
        {
            Transform root = Group("Environment_Preview (replace in S6)", null);
            const float zStart = -50f;
            const float zEnd = 450f;

            BoxMinMax("Ground", root, new Vector3(-250f, -0.5f, zStart), new Vector3(250f, -0.4f, zEnd), m.Ground);
            BoxMinMax("Ballast", root, new Vector3(-1.6f, -0.4f, zStart), new Vector3(1.6f, -0.2f, zEnd), m.Ballast);
            BoxMinMax("RailLeft", root, new Vector3(-RailHalfGauge - RailHalfWidth, -0.15f, zStart), new Vector3(-RailHalfGauge + RailHalfWidth, 0f, zEnd), m.Rail);
            BoxMinMax("RailRight", root, new Vector3(RailHalfGauge - RailHalfWidth, -0.15f, zStart), new Vector3(RailHalfGauge + RailHalfWidth, 0f, zEnd), m.Rail);

            Transform sleepers = Group("Sleepers", root);
            int index = 0;
            for (float z = -5f; z < 160f; z += SleeperSpacing, index++)
            {
                BoxMinMax($"Sleeper_{index:000}", sleepers,
                    new Vector3(-1.3f, -0.25f, z - 0.12f), new Vector3(1.3f, -0.15f, z + 0.12f), m.Sleeper);
            }
        }

        // ----------------------------------------------------------- helpers

        /// <summary>Turns a Y-axis cylinder so its flat face points at the driver (along local Z).</summary>
        static readonly Quaternion FaceDriver = Quaternion.Euler(90f, 0f, 0f);

        static Transform Group(string name, Transform parent)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            return go.transform;
        }

        static GameObject BoxMinMax(string name, Transform parent, Vector3 min, Vector3 max, Material mat)
        {
            return BoxLocal(name, parent, (min + max) * 0.5f, max - min, mat);
        }

        static GameObject BoxLocal(string name, Transform parent, Vector3 center, Vector3 size, Material mat, Quaternion? rotation = null)
        {
            return Primitive(PrimitiveType.Cube, name, parent, center, size, rotation ?? Quaternion.identity, mat);
        }

        /// <summary>Unity's cylinder is 2 units tall and 1 unit wide, along its local Y axis.</summary>
        static GameObject CylinderLocal(string name, Transform parent, Vector3 center, float diameter, float height, Quaternion rotation, Material mat)
        {
            return Primitive(PrimitiveType.Cylinder, name, parent, center, new Vector3(diameter, height * 0.5f, diameter), rotation, mat);
        }

        static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 center, Vector3 scale, Quaternion rotation, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>()); // no physics needed for visuals
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void AddSceneToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>Greybox materials. Existing materials are reused untouched, so colour tweaks survive a rebuild.</summary>
        sealed class CabMaterials
        {
            public readonly Material Interior = GetOrCreate("M_CabInterior", new Color(0.55f, 0.57f, 0.60f), 0.2f, 0f);
            public readonly Material Frame = GetOrCreate("M_CabFrame", new Color(0.15f, 0.16f, 0.18f), 0.3f, 0f);
            public readonly Material Dashboard = GetOrCreate("M_Dashboard", new Color(0.25f, 0.27f, 0.30f), 0.25f, 0f);
            public readonly Material PanelSurface = GetOrCreate("M_PanelSurface", new Color(0.08f, 0.085f, 0.09f), 0.35f, 0f);
            public readonly Material Accent = GetOrCreate("M_ControlAccent", new Color(0.80f, 0.15f, 0.10f), 0.4f, 0f);
            public readonly Material ControlGrip = GetOrCreate("M_ControlGrip", new Color(0.05f, 0.05f, 0.05f), 0.2f, 0f);
            public readonly Material Bezel = GetOrCreate("M_GaugeBezel", new Color(0.62f, 0.64f, 0.67f), 0.65f, 0.3f);

            public readonly Material GaugeFace = GetOrCreate("M_GaugeFace", new Color(0.02f, 0.02f, 0.025f), 0.5f, 0f, new Color(0.01f, 0.012f, 0.02f));
            public readonly Material GaugeTick = GetOrCreate("M_GaugeTick", new Color(0.9f, 0.9f, 0.9f), 0.3f, 0f, new Color(0.9f, 0.9f, 0.9f));
            public readonly Material GaugeRed = GetOrCreate("M_GaugeRed", new Color(0.9f, 0.1f, 0.05f), 0.3f, 0f, new Color(1.2f, 0.1f, 0.05f));
            public readonly Material Needle = GetOrCreate("M_GaugeNeedle", new Color(1f, 0.45f, 0.05f), 0.3f, 0f, new Color(1.5f, 0.6f, 0.05f));

            public readonly Material Screen = GetOrCreate("M_Screen", new Color(0.02f, 0.05f, 0.1f), 0.8f, 0f, new Color(0.03f, 0.08f, 0.16f));
            public readonly Material ScreenGreen = GetOrCreate("M_ScreenGreen", new Color(0.1f, 0.8f, 0.3f), 0.5f, 0f, new Color(0.1f, 0.8f, 0.3f));
            public readonly Material ScreenAmber = GetOrCreate("M_ScreenAmber", new Color(1f, 0.6f, 0.1f), 0.5f, 0f, new Color(1f, 0.6f, 0.1f));
            public readonly Material ScreenCyan = GetOrCreate("M_ScreenCyan", new Color(0.2f, 0.7f, 1f), 0.5f, 0f, new Color(0.2f, 0.7f, 1f));

            public readonly Material ButtonGreen = GetOrCreate("M_ButtonGreen", new Color(0.1f, 0.7f, 0.2f), 0.5f, 0f, new Color(0.03f, 0.25f, 0.06f));
            public readonly Material ButtonYellow = GetOrCreate("M_ButtonYellow", new Color(0.95f, 0.8f, 0.1f), 0.5f, 0f, new Color(0.3f, 0.25f, 0.02f));
            public readonly Material ButtonWhite = GetOrCreate("M_ButtonWhite", new Color(0.85f, 0.85f, 0.85f), 0.5f, 0f, new Color(0.2f, 0.2f, 0.2f));

            public readonly Material Rail = GetOrCreate("M_Rail", new Color(0.45f, 0.45f, 0.47f), 0.6f, 0.5f);
            public readonly Material Sleeper = GetOrCreate("M_Sleeper", new Color(0.35f, 0.25f, 0.18f), 0.1f, 0f);
            public readonly Material Ballast = GetOrCreate("M_Ballast", new Color(0.42f, 0.39f, 0.35f), 0.05f, 0f);
            public readonly Material Ground = GetOrCreate("M_Ground", new Color(0.30f, 0.45f, 0.20f), 0.05f, 0f);

            static Material GetOrCreate(string name, Color color, float smoothness, float metallic, Color? emission = null)
            {
                string path = $"{MaterialFolder}/{name}.mat";
                var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing != null)
                    return existing;

                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    throw new System.InvalidOperationException("URP Lit shader not found. Is URP installed and active?");

                var mat = new Material(shader) { name = name };
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                mat.SetFloat("_Metallic", metallic);
                if (emission.HasValue)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emission.Value);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                AssetDatabase.CreateAsset(mat, path);
                return mat;
            }
        }
    }
}
