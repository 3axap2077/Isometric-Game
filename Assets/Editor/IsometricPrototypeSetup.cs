using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class IsometricPrototypeSetup
{
    private const string UalPath = "Assets/Universal Animation Library[Standard]/Unity/UAL1_Standard.fbx";
    private const string MannequinGlbPath = "Assets/Models/ue_mannequin_retopology.glb";
    private const string ControllerPath = "Assets/Animations/PlayerAnimator.controller";
    private const string AvatarPath = "Assets/Animations/MannequinAvatar.asset";
    private const string NormalizedMeshPath = "Assets/Animations/MannequinNormalizedMesh.asset";
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";

    static IsometricPrototypeSetup()
    {
        EditorApplication.delayCall += TryAutoSetupOnLoad;
    }

    private static void TryAutoSetupOnLoad()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;

        var activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || activeScene.path != ScenePath)
            return;

        var existingPlayer = UnityEngine.Object.FindAnyObjectByType<Player_Script>();
        Transform modelRoot = existingPlayer != null ? existingPlayer.transform.Find("MannequinModel") : null;
        // Re-run automatically if the normalized scale-1 Pelvis hierarchy isn't present yet
        bool needsNormalizedRig = modelRoot == null
                               || modelRoot.Find("Bip001 Pelvis_03") == null
                               || !File.Exists(NormalizedMeshPath);
        bool missingManager = GameObject.Find("CombatManager") == null;

        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        bool brokenController = ctrl == null || ctrl.layers == null || ctrl.layers.Length == 0;

        if (needsNormalizedRig || missingManager || brokenController)
        {
            SetupSampleScene();
        }
    }

    [MenuItem("Tools/Isometric Prototype/Setup SampleScene")]
    public static void SetupSampleScene()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[IsometricPrototypeSetup] Exit Play Mode before running Setup SampleScene.");
            return;
        }

        Directory.CreateDirectory("Assets/Animations");

        EnsureGlbImportedByGltfast();
        EnsureUalConfigured();

        var controller = BuildAnimatorController();

        var activeScene = SceneManager.GetActiveScene();
        if (File.Exists(ScenePath) && activeScene.path != ScenePath)
        {
            activeScene = EditorSceneManager.OpenScene(ScenePath);
        }

        EnsureGround();
        var player = EnsurePlayer(controller);
        EnsureCamera(player.transform);
        EnsureManagers(player);
        EnsureTestEnemies();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);

        Debug.Log("[IsometricPrototypeSetup] SampleScene upgraded with normalized scale-1 T-pose Mannequin rig and UAL animations!");
    }

    private static void EnsureGlbImportedByGltfast()
    {
        if (!File.Exists(MannequinGlbPath)) return;

        var importer = AssetImporter.GetAtPath(MannequinGlbPath);
        if (importer == null || importer.GetType().Name == "DefaultImporter")
        {
            string metaPath = MannequinGlbPath + ".meta";
            if (File.Exists(metaPath)) File.Delete(metaPath);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(MannequinGlbPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }
    }

    private static void EnsureUalConfigured()
    {
        var importer = AssetImporter.GetAtPath(UalPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[IsometricPrototypeSetup] Could not find {UalPath}.");
            return;
        }

        bool changed = false;

        if (!importer.bakeAxisConversion)
        {
            importer.bakeAxisConversion = true;
            changed = true;
        }

        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            changed = true;
        }

        // UAL1_Standard.fbx root bone is Armature/root
        if (importer.motionNodeName != "Armature/root")
        {
            importer.motionNodeName = "Armature/root";
            changed = true;
        }

        var sourceClips = importer.clipAnimations;
        if (sourceClips == null || sourceClips.Length == 0)
        {
            sourceClips = importer.defaultClipAnimations;
            changed = true;
        }

        if (sourceClips != null && sourceClips.Length > 0)
        {
            foreach (var clip in sourceClips)
            {
                bool shouldLoop = clip.name.EndsWith("_Loop", StringComparison.OrdinalIgnoreCase);
                if (clip.loopTime != shouldLoop)
                {
                    clip.loopTime = shouldLoop;
                    clip.loopPose = shouldLoop;
                    changed = true;
                }
            }
            if (changed)
            {
                importer.clipAnimations = sourceClips;
            }
        }

        if (changed)
        {
            importer.SaveAndReimport();
        }
    }

    private static AnimatorController BuildAnimatorController()
    {
        if (File.Exists(ControllerPath))
        {
            AssetDatabase.DeleteAsset(ControllerPath);
        }

        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("IsDashing", AnimatorControllerParameterType.Bool);
        controller.AddParameter("IsParrying", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Dash", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("AttackMelee", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("AttackRanged", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("CastSpell", AnimatorControllerParameterType.Trigger);

        var clips = AssetDatabase.LoadAllAssetsAtPath(UalPath)
            .OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__"))
            .ToArray();

        AnimationClip FindClip(params string[] keywords)
        {
            foreach (var kw in keywords)
            {
                var exact = clips.FirstOrDefault(c =>
                    c.name.Equals(kw, StringComparison.OrdinalIgnoreCase) ||
                    c.name.EndsWith("|" + kw, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;

                var partial = clips.FirstOrDefault(c => c.name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                if (partial != null) return partial;
            }
            return clips.FirstOrDefault();
        }

        var sm = controller.layers[0].stateMachine;

        var idleState = sm.AddState("Idle");
        idleState.motion = FindClip("Idle_Loop", "Idle");
        sm.defaultState = idleState;

        var runState = sm.AddState("Run");
        runState.motion = FindClip("Sprint_Loop", "Jog_Fwd_Loop", "Run", "Walk_Loop");

        var dashState = sm.AddState("Dash");
        dashState.motion = FindClip("Roll", "Jump_Start");

        var meleeState = sm.AddState("Melee");
        meleeState.motion = FindClip("Sword_Attack", "Punch_Cross", "Punch_Jab");

        var rangedState = sm.AddState("Ranged");
        rangedState.motion = FindClip("Pistol_Shoot", "Pistol_Aim_Neutral");

        var spellState = sm.AddState("Spell");
        spellState.motion = FindClip("Spell_Simple_Shoot", "Spell_Simple_Enter");

        var parryState = sm.AddState("Parry");
        parryState.motion = FindClip("Sword_Idle", "Pistol_Aim_Neutral", "Idle_Loop");

        var toRun = idleState.AddTransition(runState);
        toRun.hasExitTime = false;
        toRun.duration = 0.08f;
        toRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

        var toIdle = runState.AddTransition(idleState);
        toIdle.hasExitTime = false;
        toIdle.duration = 0.1f;
        toIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

        AddAnyTrigger(sm, dashState, "Dash", 0.04f);
        AddAnyTrigger(sm, meleeState, "AttackMelee", 0.04f);
        AddAnyTrigger(sm, rangedState, "AttackRanged", 0.04f);
        AddAnyTrigger(sm, spellState, "CastSpell", 0.04f);

        var toParry = sm.AddAnyStateTransition(parryState);
        toParry.hasExitTime = false;
        toParry.duration = 0.05f;
        toParry.canTransitionToSelf = false;
        toParry.AddCondition(AnimatorConditionMode.If, 0f, "IsParrying");

        var exitParry = parryState.AddTransition(idleState);
        exitParry.hasExitTime = false;
        exitParry.duration = 0.08f;
        exitParry.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsParrying");

        AddExitToIdle(dashState, idleState, 0.85f);
        AddExitToIdle(meleeState, idleState, 0.85f);
        AddExitToIdle(rangedState, idleState, 0.75f);
        AddExitToIdle(spellState, idleState, 0.85f);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void AddAnyTrigger(AnimatorStateMachine sm, AnimatorState target, string trigger, float duration)
    {
        var t = sm.AddAnyStateTransition(target);
        t.hasExitTime = false;
        t.duration = duration;
        t.canTransitionToSelf = true;
        t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
    }

    private static void AddExitToIdle(AnimatorState from, AnimatorState idle, float exitTime)
    {
        var t = from.AddTransition(idle);
        t.hasExitTime = true;
        t.exitTime = exitTime;
        t.duration = 0.1f;
    }

    private static void OrientMeshUpright(Transform rootTransform, Transform meshTransform)
    {
        var all = meshTransform.GetComponentsInChildren<Transform>(true);
        Transform FindBone(params string[] prefixes)
        {
            foreach (var p in prefixes)
            {
                var found = all.FirstOrDefault(t => t.name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }
            return null;
        }

        Transform head = FindBone("Bip001 Head_055", "Head");
        Transform lFoot = FindBone("Bip001 L Foot", "foot_l");
        Transform rFoot = FindBone("Bip001 R Foot", "foot_r");
        Transform lToe = FindBone("Bip001 L Toe0", "ball_l");

        if (head == null || lFoot == null) return;

        Vector3 feetMid = rFoot != null ? (lFoot.position + rFoot.position) * 0.5f : lFoot.position;
        Vector3 charUp = (head.position - feetMid).normalized;
        if (charUp.sqrMagnitude < 0.001f) return;

        Vector3 charFwd = Vector3.forward;
        if (lToe != null)
        {
            Vector3 toeVec = Vector3.ProjectOnPlane(lToe.position - lFoot.position, charUp);
            if (toeVec.sqrMagnitude > 0.0001f) charFwd = toeVec.normalized;
        }

        Quaternion currentBasis = Quaternion.LookRotation(charFwd, charUp);
        Quaternion targetBasis = Quaternion.LookRotation(rootTransform.forward, rootTransform.up);
        meshTransform.rotation = (targetBasis * Quaternion.Inverse(currentBasis)) * meshTransform.rotation;

        float lowestY = lToe != null ? Mathf.Min(lFoot.position.y, lToe.position.y) : lFoot.position.y;
        meshTransform.position += new Vector3(0f, rootTransform.position.y - lowestY, 0f);
    }

    /// <summary>
    /// Converts the 3ds Max Biped GLB (which has 0.0254 inch scaling, -1 nub scales, rotated wrappers,
    /// and thighs parented to Spine_04 instead of Pelvis) into a clean, scale-(1,1,1), identity-rotation
    /// T-pose Humanoid hierarchy directly under modelRoot, baking MannequinNormalizedMesh.asset + MannequinAvatar.asset.
    /// </summary>
    private static bool BuildNormalizedMannequinOnRoot(GameObject glbPrefab, GameObject modelRoot, out Avatar outAvatar)
    {
        outAvatar = null;

        // 1. Instantiate raw GLB at world origin, stand it upright, and pose its limbs into clean T-pose
        var rawHolder = new GameObject("__RawGlbTemp");
        rawHolder.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var rawInstance = UnityEngine.Object.Instantiate(glbPrefab, rawHolder.transform);
        OrientMeshUpright(rawHolder.transform, rawInstance.transform);

        try
        {
            var oldSmr = rawInstance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (oldSmr == null || oldSmr.sharedMesh == null || oldSmr.bones == null || oldSmr.bones.Length == 0)
                return false;

            var rawTransforms = rawInstance.GetComponentsInChildren<Transform>(true);
            Transform FindRaw(string prefix) =>
                rawTransforms.FirstOrDefault(t => t.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

            Transform rLUpper = FindRaw("Bip001 L UpperArm"), rLLower = FindRaw("Bip001 L Forearm"), rLHand = FindRaw("Bip001 L Hand");
            Transform rRUpper = FindRaw("Bip001 R UpperArm"), rRLower = FindRaw("Bip001 R Forearm"), rRHand = FindRaw("Bip001 R Hand");
            Transform rLThigh = FindRaw("Bip001 L Thigh"), rLCalf = FindRaw("Bip001 L Calf"), rLFoot = FindRaw("Bip001 L Foot");
            Transform rRThigh = FindRaw("Bip001 R Thigh"), rRCalf = FindRaw("Bip001 R Calf"), rRFoot = FindRaw("Bip001 R Foot");

            if (rLUpper == null || rRUpper == null || rLThigh == null || rRThigh == null)
                return false;

            Vector3 leftDir = (rLUpper.position.x < rRUpper.position.x) ? Vector3.left : Vector3.right;
            Vector3 rightDir = -leftDir;

            AlignBone(rLUpper, rLLower, leftDir);
            AlignBone(rLLower, rLHand, leftDir);
            AlignBone(rRUpper, rRLower, rightDir);
            AlignBone(rRLower, rRHand, rightDir);

            AlignBone(rLThigh, rLCalf, Vector3.down);
            AlignBone(rLCalf, rLFoot, Vector3.down);
            AlignBone(rRThigh, rRCalf, Vector3.down);
            AlignBone(rRCalf, rRFoot, Vector3.down);

            // 2. Bake the T-pose mesh in clean meter-scale world space
            var oldMesh = oldSmr.sharedMesh;
            var bakedMesh = new Mesh
            {
                name = "MannequinNormalizedMesh",
                indexFormat = oldMesh.indexFormat
            };
            oldSmr.BakeMesh(bakedMesh, true);

            // Transform baked vertices & normals from oldSmr local space into world (rawHolder = identity) space
            Matrix4x4 smrToWorld = Matrix4x4.TRS(oldSmr.transform.position, oldSmr.transform.rotation, Vector3.one);
            var verts = bakedMesh.vertices;
            for (int i = 0; i < verts.Length; i++)
                verts[i] = smrToWorld.MultiplyPoint3x4(verts[i]);
            bakedMesh.vertices = verts;

            var norms = bakedMesh.normals;
            if (norms != null && norms.Length == verts.Length)
            {
                for (int i = 0; i < norms.Length; i++)
                    norms[i] = smrToWorld.MultiplyVector(norms[i]).normalized;
                bakedMesh.normals = norms;
            }

            // Copy skinning bone weights losslessly from original mesh
            bakedMesh.SetBoneWeights(oldMesh.GetBonesPerVertex(), oldMesh.GetAllBoneWeights());

            // 3. Build a clean scale-(1,1,1), identity-rotation bone hierarchy directly under modelRoot (at origin temporarily)
            Vector3 savedRootPos = modelRoot.transform.position;
            Quaternion savedRootRot = modelRoot.transform.rotation;
            modelRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var oldBones = oldSmr.bones;
            var newBones = new Transform[oldBones.Length];
            var oldToNew = new Dictionary<Transform, Transform>(oldBones.Length);

            for (int i = 0; i < oldBones.Length; i++)
            {
                var ob = oldBones[i];
                var nbGo = new GameObject(ob.name);
                bool isNonDeformingRoot = ob.name.StartsWith("_rootJoint", StringComparison.OrdinalIgnoreCase)
                                       || ob.name.StartsWith("Bones_01", StringComparison.OrdinalIgnoreCase)
                                       || ob.name.StartsWith("Bip001 Footsteps", StringComparison.OrdinalIgnoreCase);

                nbGo.transform.position = isNonDeformingRoot ? Vector3.zero : ob.position;
                nbGo.transform.rotation = Quaternion.identity;
                nbGo.transform.localScale = Vector3.one;

                newBones[i] = nbGo.transform;
                oldToNew[ob] = nbGo.transform;
            }

            Transform FindNew(string prefix) =>
                newBones.FirstOrDefault(t => t.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

            Transform newPelvis = FindNew("Bip001 Pelvis");

            // Parent bones cleanly: Pelvis directly under modelRoot; Thighs reparented to Pelvis (fixing 3ds Max Biped waist split!)
            for (int i = 0; i < oldBones.Length; i++)
            {
                var ob = oldBones[i];
                var nb = newBones[i];

                if (nb == newPelvis)
                {
                    nb.SetParent(modelRoot.transform, true);
                }
                else if ((nb.name.StartsWith("Bip001 L Thigh", StringComparison.OrdinalIgnoreCase) ||
                          nb.name.StartsWith("Bip001 R Thigh", StringComparison.OrdinalIgnoreCase)) && newPelvis != null)
                {
                    nb.SetParent(newPelvis, true);
                }
                else if (ob.parent != null && oldToNew.TryGetValue(ob.parent, out var mappedParent))
                {
                    nb.SetParent(mappedParent, true);
                }
                else
                {
                    nb.SetParent(modelRoot.transform, true);
                }

                nb.localScale = Vector3.one;
            }

            // Create clean SkinnedMeshRenderer child under modelRoot
            var meshGo = new GameObject("MannequinMesh");
            meshGo.transform.SetParent(modelRoot.transform, false);
            meshGo.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            meshGo.transform.localScale = Vector3.one;

            var bindposes = new Matrix4x4[newBones.Length];
            for (int i = 0; i < newBones.Length; i++)
            {
                bindposes[i] = newBones[i].worldToLocalMatrix * meshGo.transform.localToWorldMatrix;
            }
            bakedMesh.bindposes = bindposes;
            bakedMesh.RecalculateBounds();

            if (File.Exists(NormalizedMeshPath)) AssetDatabase.DeleteAsset(NormalizedMeshPath);
            AssetDatabase.CreateAsset(bakedMesh, NormalizedMeshPath);

            var newSmr = meshGo.AddComponent<SkinnedMeshRenderer>();
            newSmr.sharedMesh = bakedMesh;
            newSmr.bones = newBones;
            newSmr.rootBone = newPelvis != null ? newPelvis : newBones[0];
            newSmr.sharedMaterials = oldSmr.sharedMaterials;

            // 4. Build Humanoid Avatar on the clean scale-1, identity-rotation T-pose hierarchy
            var map = new (string humanName, Transform bone)[]
            {
                ("Hips", FindNew("Bip001 Pelvis")),
                ("Spine", FindNew("Bip001 Spine_04")),
                ("Chest", FindNew("Bip001 Spine1_05")),
                ("UpperChest", FindNew("Bip001 Neck_06")),
                ("Head", FindNew("Bip001 Head_055")),
                ("LeftShoulder", FindNew("Bip001 L Clavicle")),
                ("LeftUpperArm", FindNew("Bip001 L UpperArm")),
                ("LeftLowerArm", FindNew("Bip001 L Forearm")),
                ("LeftHand", FindNew("Bip001 L Hand")),
                ("RightShoulder", FindNew("Bip001 R Clavicle")),
                ("RightUpperArm", FindNew("Bip001 R UpperArm")),
                ("RightLowerArm", FindNew("Bip001 R Forearm")),
                ("RightHand", FindNew("Bip001 R Hand")),
                ("LeftUpperLeg", FindNew("Bip001 L Thigh")),
                ("LeftLowerLeg", FindNew("Bip001 L Calf")),
                ("LeftFoot", FindNew("Bip001 L Foot")),
                ("LeftToes", FindNew("Bip001 L Toe0_00")),
                ("RightUpperLeg", FindNew("Bip001 R Thigh")),
                ("RightLowerLeg", FindNew("Bip001 R Calf")),
                ("RightFoot", FindNew("Bip001 R Foot")),
                ("RightToes", FindNew("Bip001 R Toe0_064")),
            };

            var humanBones = new List<HumanBone>();
            foreach (var (humanName, bone) in map)
            {
                if (bone == null) continue;
                var hb = new HumanBone { humanName = humanName, boneName = bone.name };
                hb.limit.useDefaultValues = true;
                humanBones.Add(hb);
            }

            var allCleanTransforms = modelRoot.GetComponentsInChildren<Transform>(true);
            var skeletonBones = allCleanTransforms.Select(t => new SkeletonBone
            {
                name = t.name,
                position = t.localPosition,
                rotation = t.localRotation,
                scale = t.localScale
            }).ToArray();

            var desc = new HumanDescription
            {
                human = humanBones.ToArray(),
                skeleton = skeletonBones,
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false
            };

            var avatar = AvatarBuilder.BuildHumanAvatar(modelRoot, desc);
            modelRoot.transform.SetPositionAndRotation(savedRootPos, savedRootRot);

            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogWarning("[IsometricPrototypeSetup] Normalized GLB Avatar reported invalid; falling back to UAL mannequin.");
                return false;
            }

            avatar.name = "MannequinAvatar";
            if (File.Exists(AvatarPath)) AssetDatabase.DeleteAsset(AvatarPath);
            AssetDatabase.CreateAsset(avatar, AvatarPath);
            outAvatar = avatar;
            return true;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rawHolder);
        }
    }

    private static void AlignBone(Transform bone, Transform child, Vector3 worldDir)
    {
        if (bone == null || child == null) return;
        Vector3 cur = child.position - bone.position;
        if (cur.sqrMagnitude < 0.00001f) return;
        bone.rotation = Quaternion.FromToRotation(cur.normalized, worldDir.normalized) * bone.rotation;
    }

    private static void EnsureGround()
    {
        var ground = GameObject.Find("Plane");
        if (ground == null) ground = GameObject.Find("ArenaGround");
        if (ground == null)
        {
            ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "ArenaGround";
        }

        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(6f, 1f, 6f);

        var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Meterials/Base_Plane_Material.mat");
        if (mat != null) ground.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static GameObject EnsurePlayer(AnimatorController controller)
    {
        var existingScript = UnityEngine.Object.FindAnyObjectByType<Player_Script>();
        GameObject player = existingScript != null ? existingScript.gameObject : GameObject.FindGameObjectWithTag("Player");

        if (player == null)
        {
            player = new GameObject("Player_char");
        }

        player.tag = "Player";
        player.transform.position = new Vector3(0f, 0.02f, 0f);
        player.transform.rotation = Quaternion.identity;

        var oldCylinder = player.transform.Find("Cylinder");
        if (oldCylinder != null) UnityEngine.Object.DestroyImmediate(oldCylinder.gameObject);

        var oldModel = player.transform.Find("MannequinModel");
        if (oldModel != null) UnityEngine.Object.DestroyImmediate(oldModel.gameObject);

        var cc = player.GetComponent<CharacterController>();
        if (cc == null) cc = player.AddComponent<CharacterController>();
        cc.height = 1.85f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.925f, 0f);

        var playerScript = player.GetComponent<Player_Script>();
        if (playerScript == null) playerScript = player.AddComponent<Player_Script>();

        var styleMgr = player.GetComponent<StyleRankManager>();
        if (styleMgr == null) styleMgr = player.AddComponent<StyleRankManager>();

        var modelRoot = new GameObject("MannequinModel");
        modelRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        modelRoot.transform.localScale = Vector3.one;

        var anim = modelRoot.AddComponent<Animator>();
        anim.applyRootMotion = false;
        anim.runtimeAnimatorController = controller;

        GameObject glbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MannequinGlbPath);
        if (glbPrefab != null && BuildNormalizedMannequinOnRoot(glbPrefab, modelRoot, out Avatar glbAvatar))
        {
            anim.avatar = glbAvatar;
        }
        else
        {
            for (int i = modelRoot.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(modelRoot.transform.GetChild(i).gameObject);

            var ualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(UalPath);
            var ualAvatar = AssetDatabase.LoadAllAssetsAtPath(UalPath).OfType<Avatar>().FirstOrDefault();
            if (ualPrefab != null)
            {
                var meshInstance = UnityEngine.Object.Instantiate(ualPrefab, modelRoot.transform);
                meshInstance.name = "MannequinMesh";
                meshInstance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (ualAvatar != null) anim.avatar = ualAvatar;
            }
        }

        modelRoot.transform.SetParent(player.transform, false);
        modelRoot.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        var so = new SerializedObject(playerScript);
        so.FindProperty("animator").objectReferenceValue = anim;
        so.FindProperty("styleRank").objectReferenceValue = styleMgr;
        so.ApplyModifiedPropertiesWithoutUndo();

        return player;
    }

    private static void EnsureCamera(Transform playerTransform)
    {
        var cam = Camera.main;
        if (cam == null) return;

        cam.fieldOfView = 40f;
        var follow = cam.GetComponent<Camera_Player_Following_Script>();
        if (follow == null) follow = cam.gameObject.AddComponent<Camera_Player_Following_Script>();

        var so = new SerializedObject(follow);
        so.FindProperty("target").objectReferenceValue = playerTransform;
        so.FindProperty("pitchAngle").floatValue = 55f;
        so.FindProperty("yawAngle").floatValue = 0f;
        so.FindProperty("distanceFromTarget").floatValue = 17.2f;
        so.FindProperty("fieldOfView").floatValue = 40f;
        so.ApplyModifiedPropertiesWithoutUndo();

        Quaternion rot = Quaternion.Euler(55f, 0f, 0f);
        cam.transform.rotation = rot;
        cam.transform.position = (rot * new Vector3(0f, 0f, -17.2f)) + playerTransform.position;
    }

    private static void EnsureManagers(GameObject player)
    {
        var mgr = GameObject.Find("CombatManager");
        if (mgr == null) mgr = new GameObject("CombatManager");

        if (mgr.GetComponent<ProjectilePool>() == null) mgr.AddComponent<ProjectilePool>();
        var hud = mgr.GetComponent<MinimalCombatHUD>();
        if (hud == null) hud = mgr.AddComponent<MinimalCombatHUD>();

        var so = new SerializedObject(hud);
        so.FindProperty("player").objectReferenceValue = player.GetComponent<Player_Script>();
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureTestEnemies()
    {
        foreach (var old in UnityEngine.Object.FindObjectsByType<PrototypeEnemy>())
        {
            UnityEngine.Object.DestroyImmediate(old.gameObject);
        }

        SpawnEnemy("MeleeEnemy_1", EnemyArchetype.MeleeChaser, new Vector3(6f, 1f, 6f));
        SpawnEnemy("MeleeEnemy_2", EnemyArchetype.MeleeChaser, new Vector3(-6f, 1f, 6f));
        SpawnEnemy("RangedEnemy_1", EnemyArchetype.RangedShooter, new Vector3(8f, 1f, -4f));
        SpawnEnemy("RangedEnemy_2", EnemyArchetype.RangedShooter, new Vector3(-8f, 1f, -4f));
    }

    private static void SpawnEnemy(string name, EnemyArchetype type, Vector3 pos)
    {
        var go = GameObject.CreatePrimitive(type == EnemyArchetype.MeleeChaser ? PrimitiveType.Capsule : PrimitiveType.Cube);
        go.name = name;
        go.transform.position = pos;
        var enemy = go.AddComponent<PrototypeEnemy>();
        enemy.Configure(type);
    }
}
