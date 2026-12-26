using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace Failsafe.Enemies.Nemesis.Editor
{
    [InitializeOnLoad]
    public static class NemesisAssetBuilder
    {
        static NemesisAssetBuilder()
        {
            EditorApplication.delayCall += EnsureCloakMaterialBoundToPrefab;
        }

        private static void EnsureCloakMaterialBoundToPrefab()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AgentPrefabPath);
            if (prefab == null)
                return;

            NemesisCloakController cloak = prefab.GetComponent<NemesisCloakController>();
            if (cloak == null)
                return;

            var so = new SerializedObject(cloak);
            SerializedProperty matProp = so.FindProperty("_stealthCloakMaterial");
            bool needsCloakMat = matProp != null && matProp.objectReferenceValue == null;
            bool needsHeadLook = prefab.GetComponent<NemesisHeadLookController>() == null;
            if (!needsCloakMat && !needsHeadLook)
                return;

            Material cloakMat = needsCloakMat ? EnsureCloakMaterialAsset() : null;
            using (var scope = new PrefabUtility.EditPrefabContentsScope(AgentPrefabPath))
            {
                GameObject root = scope.prefabContentsRoot;
                if (needsCloakMat)
                {
                    NemesisCloakController rootCloak = root.GetComponent<NemesisCloakController>();
                    if (rootCloak != null)
                        SetSerializedObjectRef(rootCloak, "_stealthCloakMaterial", cloakMat);
                }

                if (needsHeadLook)
                {
                    NemesisHeadLookController headLook = root.GetComponent<NemesisHeadLookController>() ?? root.AddComponent<NemesisHeadLookController>();
                    NemesisAgent rootAgent = root.GetComponent<NemesisAgent>();
                    if (rootAgent != null)
                        SetSerializedObjectRef(rootAgent, "_headLook", headLook);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[NemesisAssetBuilder] Auto-updated Nemesis.prefab with Nemesis_StealthCloak.mat and NemesisHeadLookController.");
        }
        public const string RootDir = "Assets/Failsafe/Enemies/Nemesis";
        public const string RigFbxPath = RootDir + "/Import/Nemesis_CSM9X_Rigged.fbx";
        public const string AnimDir = RootDir + "/Animation";
        public const string ConfigAssetPath = RootDir + "/NemesisConfig.asset";
        public const string ControllerAssetPath = AnimDir + "/Nemesis.controller";
        public const string UpperBodyMaskAssetPath = AnimDir + "/NemesisUpperBody.mask";
        public const string AgentPrefabPath = RootDir + "/Nemesis.prefab";
        public const string DirectorPrefabPath = RootDir + "/NemesisDirector.prefab";
        public const string CloakMaterialPath = RootDir + "/Materials/Nemesis_StealthCloak.mat";
        private const string CloakBaseTexPath = RootDir + "/Textures/Nemesis_CloakHex_BaseColor.png";
        private const string CloakNormalTexPath = RootDir + "/Textures/Nemesis_CloakHex_Normal.png";

        private const int EnemyLayer = 10;
        private const int PlayerTargetLayerMask = (1 << 6) | (1 << 15); // Player | PlayerHead (32832)
        private const int ObstacleLayerMask = (1 << 8) | (1 << 12);     // Walls | floor (4352)

        private readonly struct ClipEventSpec
        {
            public readonly int Frame;
            public readonly string FunctionName;

            public ClipEventSpec(int frame, string functionName)
            {
                Frame = frame;
                FunctionName = functionName;
            }
        }

        private readonly struct ClipSpec
        {
            public readonly string StateName;
            public readonly string FbxFileName;
            public readonly bool Loop;
            public readonly ClipEventSpec[] Events;

            public ClipSpec(string stateName, string fbxFileName, bool loop, params ClipEventSpec[] events)
            {
                StateName = stateName;
                FbxFileName = fbxFileName;
                Loop = loop;
                Events = events ?? Array.Empty<ClipEventSpec>();
            }
        }

        private static readonly ClipSpec[] ClipSpecs =
        {
            new ClipSpec("Nemesis_Idle_Recon", "Nemesis_Idle_Recon.fbx", true),
            new ClipSpec("Nemesis_Walk_Stalk", "Nemesis_Walk_Stalk.fbx", true),
            new ClipSpec("Nemesis_Stealth_Enter", "Nemesis_Stealth_Enter.fbx", false,
                new ClipEventSpec(54, nameof(NemesisAnimator.OnStealthCloakStart)),
                new ClipEventSpec(74, nameof(NemesisAnimator.OnStealthEnterFinished))),
            new ClipSpec("Nemesis_Stealth_Exit", "Nemesis_Stealth_Exit.fbx", false,
                new ClipEventSpec(53, nameof(NemesisAnimator.OnStealthExitFinished))),
            new ClipSpec("Nemesis_Flash_Charge", "Nemesis_Flash_Charge.fbx", false,
                new ClipEventSpec(71, nameof(NemesisAnimator.OnFlashChargeFinished))),
            new ClipSpec("Nemesis_Flash_Fire", "Nemesis_Flash_Fire.fbx", false,
                new ClipEventSpec(8, nameof(NemesisAnimator.OnFlashFireDetonate)),
                new ClipEventSpec(47, nameof(NemesisAnimator.OnFlashFireFinished))),
            new ClipSpec("Nemesis_Transform_ToCombat", "Nemesis_Transform_ToCombat.fbx", false,
                new ClipEventSpec(65, nameof(NemesisAnimator.OnTransformFinished))),
            new ClipSpec("Nemesis_Idle_Combat", "Nemesis_Idle_Combat.fbx", true),
            new ClipSpec("Nemesis_Run_Chase", "Nemesis_Run_Chase.fbx", true),
            new ClipSpec("Nemesis_Attack_Impale", "Nemesis_Attack_Impale.fbx", false,
                new ClipEventSpec(15, nameof(NemesisAnimator.OnMeleeHitWindowOpen)),
                new ClipEventSpec(24, nameof(NemesisAnimator.OnMeleeHitWindowClose)),
                new ClipEventSpec(44, nameof(NemesisAnimator.OnMeleeAttackFinished))),
            new ClipSpec("Nemesis_Attack_SlashCombo", "Nemesis_Attack_SlashCombo.fbx", false,
                new ClipEventSpec(13, nameof(NemesisAnimator.OnMeleeHitWindowOpen)),
                new ClipEventSpec(19, nameof(NemesisAnimator.OnMeleeHitWindowClose)),
                new ClipEventSpec(27, nameof(NemesisAnimator.OnMeleeHitWindowOpen)),
                new ClipEventSpec(34, nameof(NemesisAnimator.OnMeleeHitWindowClose)),
                new ClipEventSpec(53, nameof(NemesisAnimator.OnMeleeAttackFinished))),
            new ClipSpec("Nemesis_Stun_FlashBurnout", "Nemesis_Stun_FlashBurnout.fbx", false,
                new ClipEventSpec(18, nameof(NemesisAnimator.OnBurnoutBladesStowed)),
                new ClipEventSpec(74, nameof(NemesisAnimator.OnBurnoutFinished)))
        };

        [MenuItem("Tools/Failsafe/Enemies/Build Nemesis Assets & Prefabs")]
        public static void BuildAll()
        {
            Avatar rigAvatar = ConfigureRigAvatar();
            Dictionary<string, AnimationClip> clips = ConfigureAnimationClips(rigAvatar);
            NemesisConfig config = EnsureConfigAsset();
            AvatarMask upperBodyMask = BuildUpperBodyAvatarMask();
            AnimatorController controller = BuildAnimatorController(clips, upperBodyMask);
            GameObject agentPrefab = BuildAgentPrefab(rigAvatar, controller, config);
            BuildDirectorPrefab(config, agentPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[NemesisAssetBuilder] Successfully built NemesisConfig, 12 configured clips, NemesisUpperBody.mask, 2-layer Nemesis.controller, Nemesis.prefab, and NemesisDirector.prefab.");
        }

        /// <summary>
        /// In-place rebuild of NemesisUpperBody.mask + 2-layer Nemesis.controller (preserves controller GUID & prefab refs).
        /// </summary>
        [MenuItem("Tools/Failsafe/Enemies/Rebuild Nemesis UpperBody Mask & Controller")]
        public static void RebuildControllerWithUpperBodySplit()
        {
            Dictionary<string, AnimationClip> clips = LoadExistingClips();
            AvatarMask upperBodyMask = BuildUpperBodyAvatarMask();
            BuildAnimatorController(clips, upperBodyMask);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[NemesisAssetBuilder] Rebuilt NemesisUpperBody.mask and 2-layer Nemesis.controller in-place.");
        }

        private static Dictionary<string, AnimationClip> LoadExistingClips()
        {
            var result = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
            foreach (ClipSpec spec in ClipSpecs)
            {
                string fbxPath = $"{AnimDir}/{spec.FbxFileName}";
                AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
                if (clip == null)
                    throw new InvalidOperationException($"Missing AnimationClip in {fbxPath}. Run BuildAll first.");
                result[spec.StateName] = clip;
            }
            return result;
        }

        private static AvatarMask BuildUpperBodyAvatarMask()
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RigFbxPath);
            if (fbxAsset == null)
                throw new InvalidOperationException($"Missing rig FBX at {RigFbxPath}");

            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMaskAssetPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, UpperBodyMaskAssetPath);
            }

            // Disable all Humanoid body parts (Generic rig uses transform paths exclusively)
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);

            Transform root = fbxAsset.transform;
            Transform[] allTransforms = fbxAsset.GetComponentsInChildren<Transform>(true);

            var entries = new List<(string path, bool active)>(allTransforms.Length);
            entries.Add((string.Empty, false));

            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == root)
                    continue;

                string relPath = AnimationUtility.CalculateTransformPath(t, root);
                bool isUpper = IsUpperBodyTransform(t, root);
                entries.Add((relPath, isUpper));
            }

            mask.transformCount = entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                mask.SetTransformPath(i, entries[i].path);
                mask.SetTransformActive(i, entries[i].active);
            }

            EditorUtility.SetDirty(mask);
            int activeCount = entries.Count(e => e.active);
            Debug.Log($"[NemesisAssetBuilder] Built {UpperBodyMaskAssetPath}: total={entries.Count}, upperBodyActive={activeCount}. Active sample: " +
                      string.Join(", ", entries.Where(e => e.active).Select(e => e.path).Take(16)));
            return mask;
        }

        private static bool IsUpperBodyTransform(Transform t, Transform root)
        {
            // Upper body starts at Spine (includes Spine, Thorax, Neck, Head, and all 4 blade arms/hands)
            // while excluding Root, Pelvis, COG, Thigh, Shin, Foot, Toe, and Mesh objects!
            Transform cur = t;
            while (cur != null && cur != root)
            {
                string n = cur.name;
                if (string.Equals(n, "Spine", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "Thorax", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "Chest", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "Neck", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "Head", StringComparison.OrdinalIgnoreCase) ||
                    n.IndexOf("Shoulder", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("UpperArm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Forearm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Blade", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                cur = cur.parent;
            }

            return false;
        }

        private static Avatar ConfigureRigAvatar()
        {
            var importer = AssetImporter.GetAtPath(RigFbxPath) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException($"Missing rig FBX at {RigFbxPath}");

            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Generic)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                changed = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }

            if (changed)
                importer.SaveAndReimport();

            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(RigFbxPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null)
                throw new InvalidOperationException($"Failed to extract Avatar from {RigFbxPath}");

            Debug.Log($"[NemesisAssetBuilder] Rig Avatar ready: {avatar.name} (valid={avatar.isValid})");
            return avatar;
        }

        private static Dictionary<string, AnimationClip> ConfigureAnimationClips(Avatar rigAvatar)
        {
            var result = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);

            foreach (ClipSpec spec in ClipSpecs)
            {
                string fbxPath = $"{AnimDir}/{spec.FbxFileName}";
                var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                    throw new InvalidOperationException($"Missing animation FBX at {fbxPath}");

                importer.animationType = ModelImporterAnimationType.Generic;
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = rigAvatar;
                importer.importAnimation = true;

                ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
                if (defaults == null || defaults.Length == 0)
                    throw new InvalidOperationException($"No clip animations found in {fbxPath}");

                ModelImporterClipAnimation clipDef = defaults[0];
                clipDef.name = spec.StateName;
                clipDef.loopTime = spec.Loop;
                clipDef.loopPose = spec.Loop;

                float frameSpan = Mathf.Max(1f, clipDef.lastFrame - clipDef.firstFrame);
                var events = new AnimationEvent[spec.Events.Length];
                for (int i = 0; i < spec.Events.Length; i++)
                {
                    float normTime = Mathf.Clamp01((spec.Events[i].Frame - clipDef.firstFrame) / frameSpan);
                    events[i] = new AnimationEvent
                    {
                        time = normTime,
                        functionName = spec.Events[i].FunctionName
                    };
                }

                clipDef.events = events;
                importer.clipAnimations = new[] { clipDef };
                importer.SaveAndReimport();

                AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));

                if (clip == null)
                    throw new InvalidOperationException($"Failed to load AnimationClip from {fbxPath}");

                string evtLog = string.Join(", ", clip.events.Select(e => $"{e.functionName}@{e.time:F3}s"));
                Debug.Log($"[NemesisAssetBuilder] Clip '{clip.name}': length={clip.length:F2}s, loop={clip.isLooping}, events=[{evtLog}]");
                result[spec.StateName] = clip;
            }

            return result;
        }

        private static NemesisConfig EnsureConfigAsset()
        {
            NemesisConfig config = AssetDatabase.LoadAssetAtPath<NemesisConfig>(ConfigAssetPath);
            if (config != null)
                return config;

            config = ScriptableObject.CreateInstance<NemesisConfig>();
            AssetDatabase.CreateAsset(config, ConfigAssetPath);
            EditorUtility.SetDirty(config);
            return config;
        }

        private static AnimatorController BuildAnimatorController(Dictionary<string, AnimationClip> clips, AvatarMask upperBodyMask)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerAssetPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerAssetPath);

            // Clear existing layers (beyond Base Layer) and parameters in-place so the controller GUID never changes!
            while (controller.layers.Length > 1)
                controller.RemoveLayer(controller.layers.Length - 1);
            while (controller.parameters.Length > 0)
                controller.RemoveParameter(controller.parameters.Length - 1);

            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "LocomotionSpeed",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "ActionSpeed",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });

            AnimatorStateMachine rootSm = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState existing in rootSm.states)
                rootSm.RemoveState(existing.state);

            AnimatorState defaultState = null;

            for (int i = 0; i < ClipSpecs.Length; i++)
            {
                ClipSpec spec = ClipSpecs[i];
                int col = i % 4;
                int row = i / 4;
                Vector3 pos = new Vector3(260f + col * 240f, row * 80f, 0f);

                AnimatorState state = rootSm.AddState(spec.StateName, pos);
                state.motion = clips[spec.StateName];
                state.writeDefaultValues = false;

                if (spec.StateName == "Nemesis_Walk_Stalk" || spec.StateName == "Nemesis_Run_Chase")
                {
                    state.speedParameterActive = true;
                    state.speedParameter = "LocomotionSpeed";
                }
                else if (!spec.Loop)
                {
                    state.speedParameterActive = true;
                    state.speedParameter = "ActionSpeed";
                }

                if (spec.StateName == "Nemesis_Idle_Recon")
                    defaultState = state;
            }

            if (defaultState != null)
                rootSm.defaultState = defaultState;

            // Layer 1: UpperBody masked Override layer for moving melee attacks (Impale / SlashCombo)
            var upperSm = new AnimatorStateMachine
            {
                name = "UpperBody",
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(upperSm, controller);

            AnimatorState emptyState = upperSm.AddState("UpperBody_Empty", new Vector3(260f, 0f, 0f));
            emptyState.motion = null;
            emptyState.writeDefaultValues = false;
            upperSm.defaultState = emptyState;

            AnimatorState upperImpale = upperSm.AddState("Nemesis_Attack_Impale", new Vector3(520f, 0f, 0f));
            upperImpale.motion = clips["Nemesis_Attack_Impale"];
            upperImpale.writeDefaultValues = false;
            upperImpale.speedParameterActive = true;
            upperImpale.speedParameter = "ActionSpeed";

            AnimatorState upperSlash = upperSm.AddState("Nemesis_Attack_SlashCombo", new Vector3(520f, 90f, 0f));
            upperSlash.motion = clips["Nemesis_Attack_SlashCombo"];
            upperSlash.writeDefaultValues = false;
            upperSlash.speedParameterActive = true;
            upperSlash.speedParameter = "ActionSpeed";

            var upperLayer = new AnimatorControllerLayer
            {
                name = "UpperBody",
                stateMachine = upperSm,
                avatarMask = upperBodyMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f,
                syncedLayerIndex = -1
            };
            controller.AddLayer(upperLayer);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static GameObject BuildAgentPrefab(Avatar rigAvatar, AnimatorController controller, NemesisConfig config)
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RigFbxPath);
            if (fbxAsset == null)
                throw new InvalidOperationException($"Failed to load FBX prefab at {RigFbxPath}");

            GameObject root = new GameObject("Nemesis");
            try
            {
                root.layer = EnemyLayer;

                // Instantiate rigged FBX model as nested child so future Blender FBX updates flow cleanly.
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                SetLayerRecursive(model, EnemyLayer);

                Transform[] allBones = model.GetComponentsInChildren<Transform>(true);
                Debug.Log($"[NemesisAssetBuilder] Model transform count={allBones.Length}. Sample bones: " +
                          string.Join(", ", allBones.Select(t => t.name).Where(n => n.Contains("DEF") || n.Contains("Blade") || n.Contains("blade") || n.Contains("Head") || n.Contains("Chest") || n.Contains("spine") || n.Contains("hand") || n.Contains("forearm")).Take(24)));

                // Animator + NemesisAnimator live on the SAME GameObject (Model) so Animation Events always fire directly.
                Animator unityAnimator = model.GetComponent<Animator>();
                if (unityAnimator == null)
                    unityAnimator = model.AddComponent<Animator>();
                unityAnimator.runtimeAnimatorController = controller;
                unityAnimator.avatar = rigAvatar;
                unityAnimator.applyRootMotion = false;
                unityAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                NemesisAnimator nemesisAnimator = model.AddComponent<NemesisAnimator>();
                SetSerializedObjectRef(nemesisAnimator, "_animator", unityAnimator);

                // Root physics / navigation / stasis
                CapsuleCollider bodyCollider = root.AddComponent<CapsuleCollider>();
                bodyCollider.center = new Vector3(0f, 1.15f, 0f);
                bodyCollider.radius = 0.42f;
                bodyCollider.height = 2.30f;

                NavMeshAgent navAgent = root.AddComponent<NavMeshAgent>();
                navAgent.radius = 0.45f;
                navAgent.height = 2.30f;
                navAgent.speed = config.StalkCloseSpeed;
                navAgent.angularSpeed = 360f;
                navAgent.acceleration = 14f;
                navAgent.stoppingDistance = 0.2f;
                navAgent.updateRotation = false;

                root.AddComponent<Stasisable>();

                // Locate key bones (matching Nemesis_CSM9X_Rigged.fbx 4-arm chassis hierarchy)
                Transform chestBone = FindBone(allBones, "Spine", "Chest", "DEF-spine.003");
                Transform headBone = FindBone(allBones, "Head", "Neck", "DEF-head");
                Transform bladeRUp = FindBone(allBones, "Blade_R_Up", "Hand_R_Up");
                Transform bladeLUp = FindBone(allBones, "Blade_L_Up", "Hand_L_Up");
                Transform bladeRLo = FindBone(allBones, "Blade_R_Lo", "Hand_R_Lo");
                Transform bladeLLo = FindBone(allBones, "Blade_L_Lo", "Hand_L_Lo");

                // Chest flash emitter + light
                GameObject chestEmitterGo = new GameObject("ChestFlashEmitter");
                chestEmitterGo.transform.SetParent(chestBone != null ? chestBone : root.transform, false);
                chestEmitterGo.transform.localPosition = chestBone != null ? new Vector3(0f, 0.12f, 0.22f) : new Vector3(0f, 1.48f, 0.28f);
                chestEmitterGo.layer = EnemyLayer;

                Light flashLight = chestEmitterGo.AddComponent<Light>();
                flashLight.type = LightType.Point;
                flashLight.color = new Color(0.92f, 0.96f, 1f);
                flashLight.range = 16f;
                flashLight.intensity = 0f;
                flashLight.enabled = false;

                // Gaze visibility sample points (Chest + Head)
                Transform gazeChest = CreateMarker("GazeSample_Chest", chestBone != null ? chestBone : root.transform,
                    chestBone != null ? Vector3.zero : new Vector3(0f, 1.45f, 0f));
                Transform gazeHead = CreateMarker("GazeSample_Head", headBone != null ? headBone : root.transform,
                    headBone != null ? Vector3.zero : new Vector3(0f, 2.08f, 0f));

                // Quad-blade MeleeHitboxes bound directly to the 4 animated blade bones
                var hitboxes = new List<UnityEngine.Object>
                {
                    CreateBladeHitbox("MeleeHitbox_R_Up", bladeRUp != null ? bladeRUp : root.transform,
                        bladeRUp != null ? new Vector3(0f, 0.28f, 0f) : new Vector3(0.45f, 1.45f, 0.55f)),
                    CreateBladeHitbox("MeleeHitbox_L_Up", bladeLUp != null ? bladeLUp : root.transform,
                        bladeLUp != null ? new Vector3(0f, 0.28f, 0f) : new Vector3(-0.45f, 1.45f, 0.55f)),
                    CreateBladeHitbox("MeleeHitbox_R_Lo", bladeRLo != null ? bladeRLo : root.transform,
                        bladeRLo != null ? new Vector3(0f, 0.28f, 0f) : new Vector3(0.40f, 1.15f, 0.55f)),
                    CreateBladeHitbox("MeleeHitbox_L_Lo", bladeLLo != null ? bladeLLo : root.transform,
                        bladeLLo != null ? new Vector3(0f, 0.28f, 0f) : new Vector3(-0.40f, 1.15f, 0.55f))
                };

                // Cloak controller + hexagonal HDRP stealth material
                Material cloakMat = EnsureCloakMaterialAsset();
                NemesisCloakController cloak = root.AddComponent<NemesisCloakController>();
                Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
                SetSerializedArray(cloak, "_renderers", renderers);
                SetSerializedObjectRef(cloak, "_chestFlashLight", flashLight);
                SetSerializedObjectRef(cloak, "_stealthCloakMaterial", cloakMat);

                // Player gaze sensor
                PlayerGazeSensor gaze = root.AddComponent<PlayerGazeSensor>();
                SetSerializedArray(gaze, "_visibilitySamplePoints", new UnityEngine.Object[] { gazeChest, gazeHead });

                // Head camera look & cover-peek lean controller
                NemesisHeadLookController headLook = root.AddComponent<NemesisHeadLookController>();

                // NemesisAgent root coordinator
                NemesisAgent agent = root.AddComponent<NemesisAgent>();
                SetSerializedObjectRef(agent, "_config", config);
                SetSerializedObjectRef(agent, "_navMeshAgent", navAgent);
                SetSerializedObjectRef(agent, "_animator", nemesisAnimator);
                SetSerializedObjectRef(agent, "_cloak", cloak);
                SetSerializedObjectRef(agent, "_gaze", gaze);
                SetSerializedObjectRef(agent, "_headLook", headLook);
                SetSerializedArray(agent, "_meleeHitboxes", hitboxes.ToArray());
                SetSerializedObjectRef(agent, "_chestEmitterTransform", chestEmitterGo.transform);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, AgentPrefabPath);
                if (saved == null)
                    throw new InvalidOperationException($"Failed to save prefab at {AgentPrefabPath}");

                Debug.Log($"[NemesisAssetBuilder] Saved {AgentPrefabPath} (chest={chestBone?.name ?? "fallback"}, head={headBone?.name ?? "fallback"}, blades=[{bladeRUp?.name ?? "fb"},{bladeLUp?.name ?? "fb"},{bladeRLo?.name ?? "fb"},{bladeLLo?.name ?? "fb"}], renderers={renderers.Length})");
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildDirectorPrefab(NemesisConfig config, GameObject agentPrefab)
        {
            GameObject root = new GameObject("NemesisDirector");
            try
            {
                NemesisDirector director = root.AddComponent<NemesisDirector>();
                SetSerializedObjectRef(director, "_config", config);
                SetSerializedObjectRef(director, "_nemesisPrefab", agentPrefab.GetComponent<NemesisAgent>());
                PrefabUtility.SaveAsPrefabAsset(root, DirectorPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static Material EnsureCloakMaterialAsset()
        {
            if (!AssetDatabase.IsValidFolder(RootDir + "/Materials"))
                AssetDatabase.CreateFolder(RootDir, "Materials");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(CloakMaterialPath);
            if (mat == null)
            {
                Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, CloakMaterialPath);
            }

            NemesisCloakController.ConfigureTransparentHdrpLit(mat);

            Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(CloakBaseTexPath);
            Texture2D normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(CloakNormalTexPath);
            if (baseTex != null)
            {
                mat.SetTexture("_BaseColorMap", baseTex);
                mat.SetTexture("_EmissiveColorMap", baseTex);
                mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }
            if (normTex != null)
            {
                mat.SetTexture("_NormalMap", normTex);
                mat.SetFloat("_NormalScale", 1.25f);
                mat.EnableKeyword("_NORMALMAP");
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Transform CreateMarker(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.layer = EnemyLayer;
            return go.transform;
        }

        private static MeleeHitbox CreateBladeHitbox(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.layer = EnemyLayer;

            CapsuleCollider col = go.AddComponent<CapsuleCollider>();
            col.isTrigger = true;
            col.enabled = false;
            col.radius = 0.14f;
            col.height = 0.95f;
            col.direction = 1; // Y-axis along bone/blade

            MeleeHitbox hitbox = go.AddComponent<MeleeHitbox>();
            var so = new SerializedObject(hitbox);
            so.FindProperty("_targetLayers").intValue = PlayerTargetLayerMask;
            so.FindProperty("_obstacleLayers").intValue = ObstacleLayerMask;
            so.ApplyModifiedPropertiesWithoutUndo();
            return hitbox;
        }

        private static Transform FindBone(Transform[] transforms, params string[] preferredNames)
        {
            for (int p = 0; p < preferredNames.Length; p++)
            {
                string key = preferredNames[p];
                Transform exact = transforms.FirstOrDefault(t => string.Equals(t.name, key, StringComparison.OrdinalIgnoreCase));
                if (exact != null)
                    return exact;
            }

            for (int p = 0; p < preferredNames.Length; p++)
            {
                string key = preferredNames[p];
                Transform partial = transforms.FirstOrDefault(t => t.name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
                if (partial != null)
                    return partial;
            }

            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        private static void SetSerializedObjectRef(UnityEngine.Object target, string propertyName, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
                throw new InvalidOperationException($"Property '{propertyName}' not found on {target.GetType().Name}");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetSerializedArray(UnityEngine.Object target, string propertyName, UnityEngine.Object[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
                throw new InvalidOperationException($"Array property '{propertyName}' not found on {target.GetType().Name}");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
