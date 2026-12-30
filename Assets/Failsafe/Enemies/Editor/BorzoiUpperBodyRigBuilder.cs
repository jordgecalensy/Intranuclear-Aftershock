using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Failsafe.Enemies.Editor
{
    public static class BorzoiUpperBodyRigBuilder
    {
        public const string BorzoiPrefabPath = "Assets/Failsafe/Enemies/Borzoi/Borzoi.prefab";
        public const string BorzoiControllerPath = "Assets/Failsafe/Enemies/Borzoi/Animation/Borzoi.controller";
        public const string BorzoiMaskPath = "Assets/Failsafe/Enemies/Borzoi/Animation/BorzoiUpperBody.mask";
        public const string UpperBodyRootBoneName = "model:joint9_M";

        [MenuItem("Tools/Failsafe/Enemies/Build Borzoi UpperBody Mask & Controller")]
        public static void BuildMenu()
        {
            Build();
        }

        public static void Build()
        {
            AvatarMask mask = BuildOrUpdateUpperBodyMask();
            UpdateBorzoiController(mask);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[BorzoiUpperBodyRigBuilder] Successfully built BorzoiUpperBody.mask and updated Borzoi.controller with 2 layers (Base Layer + Melee).");
        }

        private static AvatarMask BuildOrUpdateUpperBodyMask()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BorzoiPrefabPath);
            if (prefab == null)
                throw new InvalidOperationException($"Borzoi prefab not found at '{BorzoiPrefabPath}'.");

            var entries = new List<(string path, bool active)>();
            CollectTransformPaths(prefab.transform, string.Empty, false, entries);

            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(BorzoiMaskPath);
            bool created = mask == null;
            if (created)
                mask = new AvatarMask();

            int bodyPartCount = (int)AvatarMaskBodyPart.LastBodyPart;
            for (int i = 0; i < bodyPartCount; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);

            mask.transformCount = entries.Count;
            int activeCount = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                mask.SetTransformPath(i, entries[i].path);
                mask.SetTransformActive(i, entries[i].active);
                if (entries[i].active)
                    activeCount++;
            }

            if (created)
                AssetDatabase.CreateAsset(mask, BorzoiMaskPath);
            else
                EditorUtility.SetDirty(mask);

            if (activeCount == 0)
                throw new InvalidOperationException($"No upper-body bones matched '{UpperBodyRootBoneName}' in '{BorzoiPrefabPath}'.");

            Debug.Log($"[BorzoiUpperBodyRigBuilder] Mask '{BorzoiMaskPath}': {entries.Count} transforms ({activeCount} upper-body active, {entries.Count - activeCount} lower-body/root excluded).");
            return mask;
        }

        private static void CollectTransformPaths(
            Transform current,
            string currentPath,
            bool insideUpperBody,
            List<(string path, bool active)> entries)
        {
            bool isUpper = insideUpperBody || string.Equals(current.name, UpperBodyRootBoneName, StringComparison.Ordinal);
            entries.Add((currentPath, isUpper));

            for (int i = 0; i < current.childCount; i++)
            {
                Transform child = current.GetChild(i);
                string childPath = string.IsNullOrEmpty(currentPath) ? child.name : $"{currentPath}/{child.name}";
                CollectTransformPaths(child, childPath, isUpper, entries);
            }
        }

        private static void UpdateBorzoiController(AvatarMask upperBodyMask)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(BorzoiControllerPath);
            if (controller == null)
            {
                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(BorzoiControllerPath))
                {
                    if (asset is AnimatorController ac)
                    {
                        controller = ac;
                        break;
                    }
                }
            }

            if (controller == null)
                throw new InvalidOperationException($"Borzoi AnimatorController not found at '{BorzoiControllerPath}'.");

            controller.hideFlags = HideFlags.None;

            // Capture all existing clips before reorganizing states so the builder is idempotent.
            Motion combatIdleMotion = FindMotionByStateName(controller, "CombatIdle");
            Motion attackMotion = FindMotionByStateName(controller, "Attack");
            Motion attackRecoilMotion = FindMotionByStateName(controller, "AttackRecoil") ?? attackMotion;
            Motion spinAttackMotion = FindMotionByStateName(controller, "SpinAttack");
            Motion spinAttackRecoilMotion = FindMotionByStateName(controller, "SpinAttackRecoil") ?? spinAttackMotion;
            Motion throwMotion = FindMotionByStateName(controller, "Throw");
            Motion reloadMotion = FindMotionByStateName(controller, "Reload");
            Motion reloadEndMotion = FindMotionByStateName(controller, "ReloadEnd");

            RequireMotion(combatIdleMotion, "CombatIdle");
            RequireMotion(attackMotion, "Attack");
            RequireMotion(spinAttackMotion, "SpinAttack");
            RequireMotion(throwMotion, "Throw");
            RequireMotion(reloadMotion, "Reload");
            RequireMotion(reloadEndMotion, "ReloadEnd");

            // 1. Clean Base Layer so it stays strictly on Locomotion (Idle), Stun, and Death.
            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            AnimatorState baseIdle = FindState(baseSm, "Idle");
            if (baseIdle == null)
                throw new InvalidOperationException("Base Layer is missing 'Idle' state.");

            // Remove Idle -> CombatIdle transitions so Base Layer legs never freeze during Throw/Reload/Melee.
            foreach (AnimatorStateTransition tr in baseIdle.transitions)
            {
                if (tr.destinationState != null && tr.destinationState.name == "CombatIdle")
                    baseIdle.RemoveTransition(tr);
            }

            string[] upperBodyStateNames =
            {
                "CombatIdle", "Attack", "AttackRecoil", "SpinAttack",
                "SpinAttackRecoil", "Throw", "Reload", "ReloadEnd"
            };
            foreach (string stateName in upperBodyStateNames)
            {
                AnimatorState st = FindState(baseSm, stateName);
                if (st != null)
                    baseSm.RemoveState(st);
            }

            baseSm.defaultState = baseIdle;

            // 2. Ensure Layer 1 ("Melee") exists with BorzoiUpperBody.mask and Override blending.
            int meleeLayerIndex = -1;
            for (int i = 1; i < controller.layers.Length; i++)
            {
                if (controller.layers[i].name == "Melee")
                {
                    meleeLayerIndex = i;
                    break;
                }
            }

            if (meleeLayerIndex < 0)
            {
                controller.AddLayer("Melee");
                meleeLayerIndex = controller.layers.Length - 1;
            }

            AnimatorControllerLayer[] layers = controller.layers;
            AnimatorControllerLayer meleeLayer = layers[meleeLayerIndex];
            meleeLayer.avatarMask = upperBodyMask;
            meleeLayer.blendingMode = AnimatorLayerBlendingMode.Override;
            meleeLayer.defaultWeight = 0f;
            meleeLayer.syncedLayerIndex = -1;
            meleeLayer.iKPass = false;
            layers[meleeLayerIndex] = meleeLayer;
            controller.layers = layers;

            AnimatorStateMachine meleeSm = controller.layers[meleeLayerIndex].stateMachine;
            ClearStateMachine(meleeSm);

            AnimatorState combatIdle = AddUpperState(meleeSm, "CombatIdle", combatIdleMotion, new Vector3(240f, 0f, 0f));
            AnimatorState attack = AddUpperState(meleeSm, "Attack", attackMotion, new Vector3(480f, -80f, 0f), tag: "Attack");
            attack.speedParameterActive = true;
            attack.speedParameter = "MeleeWindupSpeed";

            AnimatorState attackRecoil = AddUpperState(meleeSm, "AttackRecoil", attackRecoilMotion, new Vector3(720f, -80f, 0f), tag: "Attack", speed: -1f);
            AnimatorState spinAttack = AddUpperState(meleeSm, "SpinAttack", spinAttackMotion, new Vector3(480f, 20f, 0f), tag: "Attack");
            AnimatorState spinAttackRecoil = AddUpperState(meleeSm, "SpinAttackRecoil", spinAttackRecoilMotion, new Vector3(720f, 20f, 0f), tag: "Attack", speed: -1f);
            AnimatorState throwState = AddUpperState(meleeSm, "Throw", throwMotion, new Vector3(480f, 120f, 0f), tag: "Attack");
            AnimatorState reload = AddUpperState(meleeSm, "Reload", reloadMotion, new Vector3(480f, 220f, 0f), tag: "Reload");
            AnimatorState reloadEnd = AddUpperState(meleeSm, "ReloadEnd", reloadEndMotion, new Vector3(720f, 220f, 0f), tag: "Reload");

            meleeSm.defaultState = combatIdle;

            // CombatIdle -> Attack (Attack trigger && !GrenadesSpent)
            AnimatorStateTransition toAttack = CreateImmediateTransition(combatIdle, attack, 0.1f);
            toAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            toAttack.AddCondition(AnimatorConditionMode.IfNot, 0f, "GrenadesSpent");

            // CombatIdle -> SpinAttack (Attack trigger && GrenadesSpent)
            AnimatorStateTransition toSpinAttack = CreateImmediateTransition(combatIdle, spinAttack, 0.1f);
            toSpinAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            toSpinAttack.AddCondition(AnimatorConditionMode.If, 0f, "GrenadesSpent");

            // CombatIdle -> Throw (Throw trigger)
            AnimatorStateTransition toThrow = CreateImmediateTransition(combatIdle, throwState, 0.1f);
            toThrow.AddCondition(AnimatorConditionMode.If, 0f, "Throw");

            // CombatIdle -> Reload (IsReloading == true)
            AnimatorStateTransition toReload = CreateImmediateTransition(combatIdle, reload, 0.1f);
            toReload.AddCondition(AnimatorConditionMode.If, 0f, "IsReloading");

            // Return transitions on completion
            CreateExitTransition(attack, combatIdle, 0.1f);
            CreateExitTransition(spinAttack, combatIdle, 0.1f);
            CreateExitTransition(throwState, combatIdle, 0.1f);
            CreateExitTransition(reload, reloadEnd, 0.1f);

            AnimatorStateTransition reloadEndToCombatIdle = CreateExitTransition(reloadEnd, combatIdle, 0.1f);
            reloadEndToCombatIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsReloading");

            // Keep recoil states referenced cleanly
            _ = attackRecoil;
            _ = spinAttackRecoil;

            EditorUtility.SetDirty(baseSm);
            EditorUtility.SetDirty(meleeSm);
            EditorUtility.SetDirty(controller);
        }

        private static AnimatorState AddUpperState(
            AnimatorStateMachine sm,
            string name,
            Motion motion,
            Vector3 position,
            string tag = "",
            float speed = 1f)
        {
            AnimatorState state = sm.AddState(name, position);
            state.motion = motion;
            state.speed = speed;
            state.tag = tag;
            state.writeDefaultValues = false;
            return state;
        }

        private static AnimatorStateTransition CreateImmediateTransition(AnimatorState from, AnimatorState to, float duration)
        {
            AnimatorStateTransition tr = from.AddTransition(to);
            tr.hasExitTime = false;
            tr.exitTime = 1f;
            tr.hasFixedDuration = true;
            tr.duration = duration;
            tr.canTransitionToSelf = false;
            return tr;
        }

        private static AnimatorStateTransition CreateExitTransition(AnimatorState from, AnimatorState to, float duration)
        {
            AnimatorStateTransition tr = from.AddTransition(to);
            tr.hasExitTime = true;
            tr.exitTime = 1f;
            tr.hasFixedDuration = true;
            tr.duration = duration;
            tr.canTransitionToSelf = false;
            return tr;
        }

        private static void ClearStateMachine(AnimatorStateMachine sm)
        {
            ChildAnimatorState[] states = sm.states;
            for (int i = states.Length - 1; i >= 0; i--)
                sm.RemoveState(states[i].state);

            AnimatorStateTransition[] anyTransitions = sm.anyStateTransitions;
            for (int i = anyTransitions.Length - 1; i >= 0; i--)
                sm.RemoveAnyStateTransition(anyTransitions[i]);
        }

        private static Motion FindMotionByStateName(AnimatorController controller, string stateName)
        {
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                if (layer.stateMachine == null) continue;
                AnimatorState st = FindState(layer.stateMachine, stateName);
                if (st != null && st.motion != null)
                    return st.motion;
            }
            return null;
        }

        private static AnimatorState FindState(AnimatorStateMachine sm, string stateName)
        {
            foreach (ChildAnimatorState child in sm.states)
            {
                if (child.state != null && child.state.name == stateName)
                    return child.state;
            }
            return null;
        }

        private static void RequireMotion(Motion motion, string stateName)
        {
            if (motion == null)
                throw new InvalidOperationException($"Expected clip motion for state '{stateName}' in '{BorzoiControllerPath}'.");
        }
    }
}
