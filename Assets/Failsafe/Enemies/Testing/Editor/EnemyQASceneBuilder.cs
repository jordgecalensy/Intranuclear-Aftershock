using System;
using System.Collections.Generic;
using Failsafe.Enemies.Nemesis;
using Failsafe.Enemies.Nemesis.Editor;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Failsafe.Enemies.Testing.Editor
{
    [InitializeOnLoad]
    public static class EnemyQASceneBuilder
    {
        public const string ScenePath = "Assets/Failsafe/Scenes_New/Test_Scenes/Enemy_AI_QA_Sandbox.unity";
        public const string NavMeshAssetPath = "Assets/Failsafe/Enemies/Testing/Enemy_AI_QA_Sandbox_NavMesh.asset";
        public const string VolumeProfileAssetPath = "Assets/Failsafe/Enemies/Testing/QA_VolumeProfile.asset";
        private const string MaterialsDir = "Assets/Failsafe/Enemies/Testing/Materials";

        private const string GameSceneScopePrefabPath = "Assets/Failsafe/AllYouNeedToMakeNewScene/GameSceneLifetimeScope Variant.prefab";
        private const string SignalManagerPrefabPath = "Assets/Failsafe/AllYouNeedToMakeNewScene/SignalManager.prefab";
        private const string PlayerPrefabPath = "Assets/Failsafe/Player/Player 1.prefab";

        private const string MastiffPrefabPath = "Assets/Failsafe/Enemies/Mastiff/Mastiff.prefab";
        private const string BorzoiPrefabPath = "Assets/Failsafe/Enemies/Borzoi/Borzoi.prefab";
        private const string WalkerPrefabPath = "Assets/Failsafe/Enemies/Walker_Patrol_Bot_1/Walker_Patrol_Bot_1 1 (1).prefab";
        private const string SpiderPrefabPath = "Assets/Failsafe/Enemies/Spider_Enemy/Spider_enemy.prefab";

        private const int WallsLayer = 8;
        private const int FloorLayer = 12;

        static EnemyQASceneBuilder()
        {
            EditorApplication.delayCall += AutoUpgradeLegacyQaSceneIfOpen;
        }

        private static void AutoUpgradeLegacyQaSceneIfOpen()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            Scene active = SceneManager.GetActiveScene();
            if (!string.Equals(active.path, ScenePath, StringComparison.OrdinalIgnoreCase))
                return;

            // Upgrade once automatically if the open QA scene still uses an older lighting setup or old Player Variant.
            bool hasCalibratedVolume = GameObject.Find("QA_GlobalVolume_AutoExp") != null;
            bool hasUpdatedPlayer = GameObject.Find("Player 1") != null;
            if (hasCalibratedVolume && hasUpdatedPlayer)
                return;

            Debug.Log("[EnemyQASceneBuilder] Auto-upgrading open Enemy_AI_QA_Sandbox.unity to Player 1.prefab and Automatic Exposure lighting...");
            BuildScene(openInEditor: true);
        }

        [MenuItem("Tools/Failsafe/Enemies/Build & Open Enemy QA Sandbox Scene")]
        public static void BuildAndOpenScene()
        {
            BuildScene(openInEditor: true);
        }

        public static void BuildSceneBatchmode()
        {
            BuildScene(openInEditor: false);
        }

        public static void BuildScene(bool openInEditor)
        {
            EnsureMaterialsFolder();
            Material floorMat = CreateOrLoadHdrpMat("QA_Floor.mat", new Color(0.28f, 0.30f, 0.33f), 0.15f);
            Material wallMat = CreateOrLoadHdrpMat("QA_Wall.mat", new Color(0.18f, 0.20f, 0.24f), 0.1f);
            Material coverMat = CreateOrLoadHdrpMat("QA_Cover.mat", new Color(0.45f, 0.36f, 0.24f), 0.2f);
            Material accentMat = CreateOrLoadHdrpMat("QA_Accent.mat", new Color(0.22f, 0.44f, 0.62f), 0.25f);
            Material triggerMat = CreateOrLoadHdrpMat("QA_NemesisZone.mat", new Color(0.75f, 0.18f, 0.22f), 0.3f);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Core project scene services & calibrated neutral HDRP lighting (no whiteout / no dense bunker fog)
            InstantiateRequiredPrefab(GameSceneScopePrefabPath, "GameSceneLifetimeScope", Vector3.zero, Quaternion.identity);
            InstantiateRequiredPrefab(SignalManagerPrefabPath, "SignalManager", Vector3.zero, Quaternion.identity);

            VolumeProfile qaProfile = CreateOrUpdateQaVolumeProfile();
            GameObject volumeGo = new GameObject("QA_GlobalVolume_AutoExp");
            Volume globalVolume = volumeGo.AddComponent<Volume>();
            globalVolume.isGlobal = true;
            globalVolume.priority = 100f;
            globalVolume.sharedProfile = qaProfile;

            // Key sunlight (add HDAdditionalLightData BEFORE setting intensity so HDRP preserves exact Lux value)
            GameObject sunGo = new GameObject("QA_SunLight");
            sunGo.transform.rotation = Quaternion.Euler(50f, -32f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sunGo.AddComponent<HDAdditionalLightData>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.98f, 0.95f);
            sun.shadows = LightShadows.Soft;
            sun.lightUnit = LightUnit.Lux;
            sun.intensity = 12000f;

            // Soft opposite fill directional light (no shadows) so dark enemy armor is clearly readable from every angle
            GameObject fillGo = new GameObject("QA_FillLight");
            fillGo.transform.rotation = Quaternion.Euler(35f, 148f, 0f);
            Light fill = fillGo.AddComponent<Light>();
            fillGo.AddComponent<HDAdditionalLightData>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.84f, 0.91f, 1f);
            fill.shadows = LightShadows.None;
            fill.lightUnit = LightUnit.Lux;
            fill.intensity = 3500f;

            // 2. Arena Geometry Root (60 x 60 m tactical greybox)
            GameObject arenaRoot = new GameObject("QA_Arena_Geometry");

            // Main floor (60 x 1 x 60, top surface at y = 0)
            CreateBox("Floor_Main", arenaRoot.transform, new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f), FloorLayer, floorMat, isStatic: true);

            // Perimeter walls (height 5m)
            CreateBox("Wall_North", arenaRoot.transform, new Vector3(0f, 2.5f, 30f), new Vector3(61f, 5f, 1f), WallsLayer, wallMat, isStatic: true);
            CreateBox("Wall_South", arenaRoot.transform, new Vector3(0f, 2.5f, -30f), new Vector3(61f, 5f, 1f), WallsLayer, wallMat, isStatic: true);
            CreateBox("Wall_East", arenaRoot.transform, new Vector3(30f, 2.5f, 0f), new Vector3(1f, 5f, 61f), WallsLayer, wallMat, isStatic: true);
            CreateBox("Wall_West", arenaRoot.transform, new Vector3(-30f, 2.5f, 0f), new Vector3(1f, 5f, 61f), WallsLayer, wallMat, isStatic: true);

            // Central LoS pillars & L-shaped tactical cover (great for testing Search, Cover, Borzoi Retreat, Gaze break)
            CreateBox("Pillar_Center_NW", arenaRoot.transform, new Vector3(-6f, 1.75f, 6f), new Vector3(2.2f, 3.5f, 2.2f), WallsLayer, coverMat, isStatic: true);
            CreateBox("Pillar_Center_NE", arenaRoot.transform, new Vector3(6f, 1.75f, 6f), new Vector3(2.2f, 3.5f, 2.2f), WallsLayer, coverMat, isStatic: true);
            CreateBox("Pillar_Center_SW", arenaRoot.transform, new Vector3(-6f, 1.75f, -6f), new Vector3(2.2f, 3.5f, 2.2f), WallsLayer, coverMat, isStatic: true);
            CreateBox("Pillar_Center_SE", arenaRoot.transform, new Vector3(6f, 1.75f, -6f), new Vector3(2.2f, 3.5f, 2.2f), WallsLayer, coverMat, isStatic: true);

            // Low cover barriers (1.15m crouch cover)
            CreateBox("LowCover_Center", arenaRoot.transform, new Vector3(0f, 0.575f, -1f), new Vector3(5.5f, 1.15f, 0.8f), WallsLayer, accentMat, isStatic: true);
            CreateBox("LowCover_North", arenaRoot.transform, new Vector3(0f, 0.575f, 13f), new Vector3(7f, 1.15f, 0.8f), WallsLayer, accentMat, isStatic: true);

            // L-wall sightline blocker (for testing Lost Target -> Searching & Borzoi flash grenades)
            CreateBox("LWall_West_A", arenaRoot.transform, new Vector3(-13f, 1.6f, 3f), new Vector3(0.9f, 3.2f, 9f), WallsLayer, coverMat, isStatic: true);
            CreateBox("LWall_West_B", arenaRoot.transform, new Vector3(-10f, 1.6f, 7.5f), new Vector3(6f, 3.2f, 0.9f), WallsLayer, coverMat, isStatic: true);

            // East Ambush / Charge Corridor (4.8m wide, 22m long — ideal for Nemesis Ambush & Mastiff Charge)
            CreateBox("Corridor_Wall_Inner", arenaRoot.transform, new Vector3(17.5f, 2.0f, 2f), new Vector3(0.8f, 4f, 22f), WallsLayer, wallMat, isStatic: true);
            CreateBox("Corridor_Wall_Outer", arenaRoot.transform, new Vector3(23.5f, 2.0f, 2f), new Vector3(0.8f, 4f, 22f), WallsLayer, wallMat, isStatic: true);

            // West Observation Balcony (y = 2.4m) + walkable ramp (~16 deg slope) for vertical navigation & top-down QA viewing
            CreateBox("Balcony_Deck", arenaRoot.transform, new Vector3(-22f, 1.2f, -14f), new Vector3(8f, 2.4f, 8f), FloorLayer, accentMat, isStatic: true);
            GameObject ramp = CreateBox("Balcony_Ramp", arenaRoot.transform, new Vector3(-22f, 1.05f, -5.8f), new Vector3(4.5f, 0.4f, 9.2f), FloorLayer, floorMat, isStatic: true);
            ramp.transform.rotation = Quaternion.Euler(15.5f, 0f, 0f);

            // 3. Bake NavMeshSurface across entire arena & persist NavMeshData asset
            NavMeshSurface navSurface = arenaRoot.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.All;
            navSurface.layerMask = (1 << FloorLayer) | (1 << WallsLayer);
            navSurface.BuildNavMesh();
            if (navSurface.navMeshData != null)
            {
                if (AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(NavMeshAssetPath) != null)
                    AssetDatabase.DeleteAsset(NavMeshAssetPath);

                UnityEngine.AI.NavMeshData persisted = UnityEngine.Object.Instantiate(navSurface.navMeshData);
                AssetDatabase.CreateAsset(persisted, NavMeshAssetPath);
                navSurface.RemoveData();
                navSurface.navMeshData = persisted;
                navSurface.AddData();
            }

            // 4. Patrol Route Markers (6 waypoints circling center arena)
            GameObject patrolRoot = new GameObject("QA_PatrolRoute");
            Vector3[] patrolCoords =
            {
                new Vector3(-10f, 0f, -10f),
                new Vector3(10f, 0f, -10f),
                new Vector3(11f, 0f, 2f),
                new Vector3(10f, 0f, 15f),
                new Vector3(-10f, 0f, 15f),
                new Vector3(-15f, 0f, 2f)
            };
            var patrolPoints = new Transform[patrolCoords.Length];
            for (int i = 0; i < patrolCoords.Length; i++)
            {
                GameObject wp = new GameObject($"PatrolPoint_{i + 1}");
                wp.transform.SetParent(patrolRoot.transform, false);
                wp.transform.position = patrolCoords[i];
                patrolPoints[i] = wp.transform;

                // Visual marker disc (no collider)
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name = "Marker";
                marker.transform.SetParent(wp.transform, false);
                marker.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.03f, 0.6f);
                UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
                marker.GetComponent<Renderer>().sharedMaterial = accentMat;
            }

            // 5. Arena 4-Enemy Preset Spawn Points
            GameObject spawnRoot = new GameObject("QA_ArenaSpawnPoints");
            Transform[] arenaSpawns =
            {
                CreatePoint("Spawn_Mastiff", spawnRoot.transform, new Vector3(-8f, 0f, 2f)),
                CreatePoint("Spawn_Borzoi", spawnRoot.transform, new Vector3(8f, 0f, 4f)),
                CreatePoint("Spawn_Walker", spawnRoot.transform, new Vector3(-3f, 0f, 11f)),
                CreatePoint("Spawn_Spider", spawnRoot.transform, new Vector3(4f, 0f, 12f))
            };

            // 6. Player Teleport Markers
            GameObject playerMarkers = new GameObject("QA_PlayerWaypoints");
            Transform playerEntrance = CreatePoint("Player_Entrance", playerMarkers.transform, new Vector3(0f, 1.05f, -20f));
            Transform playerCorridor = CreatePoint("Player_Corridor", playerMarkers.transform, new Vector3(20.5f, 1.05f, -7f));
            Transform playerBalcony = CreatePoint("Player_Balcony", playerMarkers.transform, new Vector3(-22f, 3.5f, -14f));
            playerBalcony.rotation = Quaternion.Euler(0f, 42f, 0f);

            // 7. Actual Player (Assets/Failsafe/Player/Player 1.prefab) + EventSystem
            InstantiateRequiredPrefab(PlayerPrefabPath, "Player 1", playerEntrance.position, Quaternion.identity);

            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }

            // 8. Nemesis Director + Visual Trigger Zone Pad
            GameObject directorObj = InstantiateRequiredPrefab(NemesisAssetBuilder.DirectorPrefabPath, "NemesisDirector", Vector3.zero, Quaternion.identity);
            NemesisDirector director = directorObj.GetComponent<NemesisDirector>();

            GameObject triggerZoneGo = new GameObject("Nemesis_Recon_TriggerZone");
            triggerZoneGo.layer = 2; // Ignore Raycast
            triggerZoneGo.transform.position = new Vector3(0f, 1.2f, -12f);
            BoxCollider triggerCol = triggerZoneGo.AddComponent<BoxCollider>();
            triggerCol.isTrigger = true;
            triggerCol.size = new Vector3(6f, 2.4f, 4f);
            NemesisTriggerZone triggerZone = triggerZoneGo.AddComponent<NemesisTriggerZone>();
            SetObjectRef(triggerZone, "_directorOverride", director);

            GameObject padVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            padVisual.name = "TriggerZone_FloorPad";
            padVisual.transform.SetParent(triggerZoneGo.transform, false);
            padVisual.transform.localPosition = new Vector3(0f, -1.18f, 0f);
            padVisual.transform.localScale = new Vector3(6f, 0.04f, 4f);
            UnityEngine.Object.DestroyImmediate(padVisual.GetComponent<Collider>());
            padVisual.GetComponent<Renderer>().sharedMaterial = triggerMat;

            // 9. EnemyTestSandboxController (F1 Debug Menu)
            GameObject sandboxGo = new GameObject("EnemyQASandbox_DebugMenu");
            EnemyTestSandboxController controller = sandboxGo.AddComponent<EnemyTestSandboxController>();

            SetObjectRef(controller, "_mastiffPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(MastiffPrefabPath));
            SetObjectRef(controller, "_borzoiPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(BorzoiPrefabPath));
            SetObjectRef(controller, "_walkerPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath));
            SetObjectRef(controller, "_spiderPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(SpiderPrefabPath));
            SetObjectRef(controller, "_nemesisDirector", director);
            SetObjectRef(controller, "_nemesisTriggerZone", triggerZone);
            SetArrayRef(controller, "_patrolRoutePoints", patrolPoints);
            SetArrayRef(controller, "_arenaSpawnPoints", arenaSpawns);
            SetObjectRef(controller, "_playerCenterSpawn", playerEntrance);
            SetObjectRef(controller, "_playerCorridorSpawn", playerCorridor);
            SetObjectRef(controller, "_playerBalconySpawn", playerBalcony);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (openInEditor)
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            Debug.Log($"[EnemyQASceneBuilder] Saved Enemy QA Sandbox scene with baked NavMesh at {ScenePath}");
        }

        private static GameObject InstantiateRequiredPrefab(string assetPath, string name, Vector3 position, Quaternion rotation)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
                throw new InvalidOperationException($"Required prefab not found at '{assetPath}'.");

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = name;
            instance.transform.SetPositionAndRotation(position, rotation);
            return instance;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, int layer, Material mat, bool isStatic)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.layer = layer;
            go.isStatic = isStatic;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static Transform CreatePoint(string name, Transform parent, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go.transform;
        }

        private static void EnsureMaterialsFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Failsafe/Enemies/Testing"))
                AssetDatabase.CreateFolder("Assets/Failsafe/Enemies", "Testing");
            if (!AssetDatabase.IsValidFolder(MaterialsDir))
                AssetDatabase.CreateFolder("Assets/Failsafe/Enemies/Testing", "Materials");
        }

        private static VolumeProfile CreateOrUpdateQaVolumeProfile()
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfileAssetPath) != null)
                AssetDatabase.DeleteAsset(VolumeProfileAssetPath);

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfileAssetPath);

            // Automatic Exposure with instant adaptation guarantees balanced daylight brightness (never whiteout, never pitch black).
            Exposure exposure = profile.Add<Exposure>(overrides: true);
            exposure.mode.Override(ExposureMode.Automatic);
            exposure.adaptationMode.Override(AdaptationMode.Fixed);
            exposure.limitMin.Override(-4f);
            exposure.limitMax.Override(16f);
            exposure.compensation.Override(0.6f);
            AssetDatabase.AddObjectToAsset(exposure, profile);

            VisualEnvironment visualEnv = profile.Add<VisualEnvironment>(overrides: true);
            visualEnv.skyType.Override((int)SkyType.Gradient);
            visualEnv.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            AssetDatabase.AddObjectToAsset(visualEnv, profile);

            GradientSky gradientSky = profile.Add<GradientSky>(overrides: true);
            gradientSky.top.Override(new Color(0.42f, 0.54f, 0.72f));
            gradientSky.middle.Override(new Color(0.70f, 0.76f, 0.84f));
            gradientSky.bottom.Override(new Color(0.32f, 0.34f, 0.38f));
            gradientSky.skyIntensityMode.Override(SkyIntensityMode.Exposure);
            gradientSky.exposure.Override(11f);
            AssetDatabase.AddObjectToAsset(gradientSky, profile);

            Tonemapping tonemapping = profile.Add<Tonemapping>(overrides: true);
            tonemapping.mode.Override(TonemappingMode.ACES);
            AssetDatabase.AddObjectToAsset(tonemapping, profile);

            Fog fog = profile.Add<Fog>(overrides: true);
            fog.enabled.Override(false);
            AssetDatabase.AddObjectToAsset(fog, profile);

            Bloom bloom = profile.Add<Bloom>(overrides: true);
            bloom.intensity.Override(0.05f);
            AssetDatabase.AddObjectToAsset(bloom, profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static Material CreateOrLoadHdrpMat(string fileName, Color color, float smoothness)
        {
            string path = $"{MaterialsDir}/{fileName}";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void SetObjectRef(UnityEngine.Object target, string propName, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
                throw new InvalidOperationException($"Property '{propName}' not found on {target.GetType().Name}");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArrayRef(UnityEngine.Object target, string propName, Transform[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
                throw new InvalidOperationException($"Array property '{propName}' not found on {target.GetType().Name}");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
