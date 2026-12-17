using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using BloodAndGold.CameraRig;
using BloodAndGold.Controls;
using BloodAndGold.Player;
using BloodAndGold.UI;

namespace BloodAndGold.EditorTools
{
    /// <summary>
    /// One-click setup for Jack's core movement test:
    ///   1. configures the animation clips (loop, root settings, clean names)
    ///   2. builds Jack.controller with every clip
    ///   3. builds the Jack_Player prefab (CharacterController + input + controller)
    ///   4. builds the Playground scene (floor, light, camera, joystick UI) and puts it first in Build Settings
    /// Menu: Blood and Gold > Build Jack Playground. Runs once automatically the first time the project compiles it.
    /// </summary>
    public static class JackPlaygroundBuilder
    {
        public const string AnimFbxPath = "Assets/Animations/Player/human_animations.fbx";
        public const string JackFbxPath = "Assets/Models/Jack/jack_character_mobile.fbx";
        public const string TexturesFolder = "Assets/Models/Jack/Textures";
        public const string ControllerPath = "Assets/Animations/Player/Jack.controller";
        public const string MaterialsFolder = "Assets/Materials";
        public const string JackMaterialPath = "Assets/Models/Jack/M_Jack.mat";
        public const string PrefabFolder = "Assets/Prefabs";
        public const string PrefabPath = "Assets/Prefabs/Jack_Player.prefab";
        public const string ScenePath = "Assets/Scenes/Playground.unity";
        public const string ReportPath = "Logs/JackSetupReport.txt";

        private static readonly string[] LoopingClips = { "Walk", "Run", "Sword_Walk", "Sword_Run", "Idle", "Sword_Idle" };

        private static StringBuilder report;

        [MenuItem("Blood and Gold/Build Jack Playground")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void Build()
        {
            report = new StringBuilder();
            Log($"Jack playground setup  {System.DateTime.Now}  Unity {Application.unityVersion}");
            try
            {
                Dictionary<string, AnimationClip> clips = ConfigureAnimationClips();
                Avatar jackAvatar = ConfigureJackModel();
                Material jackMaterial = CreateJackMaterial();
                MeasureClipSpeeds(clips, jackAvatar);
                AnimatorController controller = BuildAnimatorController(clips);
                float attackLength = clips.TryGetValue("Sword_Attack", out var atk) ? atk.length : 1f;
                GameObject prefab = BuildPrefab(controller, jackAvatar, jackMaterial, clips, attackLength);
                BuildScene(prefab);
                ConfigureMobilePlayerSettings();
                AssetDatabase.SaveAssets();
                Log("RESULT: OK. Open Assets/Scenes/Playground.unity and press Play.");
                Debug.Log("[Jack Setup] Done. Playground scene is ready: " + ScenePath);
            }
            catch (System.Exception e)
            {
                Log("RESULT: FAILED  " + e);
                Debug.LogError("[Jack Setup] Failed: " + e);
            }
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
                File.WriteAllText(ReportPath, report.ToString());
            }
        }

        private static void Log(string line) => report?.AppendLine(line);

        // ------------------------------------------------------------------ 1. Clips
        private static Dictionary<string, AnimationClip> ConfigureAnimationClips()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(AnimFbxPath);
            if (importer == null) throw new System.Exception("Animation FBX not found at " + AnimFbxPath);

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;

            // Always start from the takes in the file, so new animations added in Blender are picked up.
            ModelImporterClipAnimation[] source = importer.defaultClipAnimations;

            foreach (ModelImporterClipAnimation clip in source)
            {
                string cleanName = CleanClipName(clip.name);
                clip.name = cleanName;
                bool loop = LoopingClips.Contains(cleanName);
                clip.loopTime = loop;
                clip.loopPose = false;
                // In-place animation: the CharacterController moves Jack, not root motion.
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootPositionXZ = false;
                clip.keepOriginalPositionXZ = true;
                bool isJump = cleanName.Contains("Jump");
                // Locomotion keeps its natural bob; jumps let physics provide the height.
                clip.lockRootHeightY = !isJump;
                clip.keepOriginalPositionY = true;
                clip.heightFromFeet = false;
            }
            importer.clipAnimations = source;
            importer.SaveAndReimport();

            var clips = new Dictionary<string, AnimationClip>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(AnimFbxPath))
            {
                if (o is AnimationClip c && !c.name.StartsWith("__preview__"))
                {
                    clips[c.name] = c;
                    Log($"clip: {c.name,-14} length={c.length:F2}s loop={c.isLooping} humanoid={c.humanMotion} avgSpeed={c.averageSpeed.magnitude:F2}m/s");
                }
                if (o is Avatar a) Log($"animation avatar: valid={a.isValid} human={a.isHuman}");
            }
            if (clips.Count == 0) throw new System.Exception("No animation clips found in " + AnimFbxPath);
            return clips;
        }

        private static string CleanClipName(string name)
        {
            int bar = name.LastIndexOf('|');
            return bar >= 0 ? name.Substring(bar + 1) : name;
        }

        // ------------------------------------------------------------------ 2. Model
        private static Avatar ConfigureJackModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(JackFbxPath);
            if (importer == null) throw new System.Exception("Jack model not found at " + JackFbxPath);
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.SaveAndReimport();
            }
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(JackFbxPath).OfType<Avatar>().FirstOrDefault();
            Log($"Jack avatar: {(avatar ? $"valid={avatar.isValid} human={avatar.isHuman}" : "MISSING")}");
            return avatar;
        }

        private static Material CreateJackMaterial()
        {
            Texture2D albedo = LoadTexture("T_Jack_Albedo", false, false);
            Texture2D normal = LoadTexture("T_Jack_Normal", true, false);
            Texture2D metallic = LoadTexture("T_Jack_MetallicSmoothness", false, true);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) { Log("URP Lit shader not found, keeping imported materials."); return null; }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(JackMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "M_Jack" };
                AssetDatabase.CreateAsset(mat, JackMaterialPath);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", Color.white);
            if (albedo) mat.SetTexture("_BaseMap", albedo);
            if (normal)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (metallic)
            {
                mat.SetTexture("_MetallicGlossMap", metallic);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Metallic", 1f);
                mat.SetFloat("_Smoothness", 1f);
            }
            EditorUtility.SetDirty(mat);
            Log($"material M_Jack: albedo={(bool)albedo} normal={(bool)normal} metallicSmoothness={(bool)metallic}");
            return mat;
        }

        private static Texture2D LoadTexture(string name, bool isNormal, bool linear)
        {
            string path = AssetDatabase.FindAssets(name + " t:Texture2D", new[] { TexturesFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
            if (path == null) return null;

            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            bool changed = false;
            if (isNormal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (linear && ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
            if (changed) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ 3. Animator controller
        private static AnimatorController BuildAnimatorController(Dictionary<string, AnimationClip> clips)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
                AssetDatabase.DeleteAsset(ControllerPath);

            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Armed", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            AnimatorControllerParameter[] ps = ctrl.parameters;
            foreach (var p in ps) if (p.name == "Grounded") p.defaultBool = true;
            ctrl.parameters = ps;

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            sm.anyStatePosition = new Vector3(-250, 300, 0);
            sm.entryPosition = new Vector3(-250, 0, 0);
            sm.exitPosition = new Vector3(900, 0, 0);

            AnimationClip Get(string n) => clips.TryGetValue(n, out var c) ? c : null;
            AnimationClip walk = Get("Walk"), run = Get("Run");
            AnimationClip swordWalk = Get("Sword_Walk") ?? walk, swordRun = Get("Sword_Run") ?? run;

            // --- Unarmed ---
            AnimatorState idle = MakeIdleState(sm, "Idle", Get("Idle"), walk, new Vector3(0, 0, 0));
            AnimatorState loco = MakeLocomotion(ctrl, sm, "Locomotion", walk, run, new Vector3(0, 120, 0));
            // --- Armed (sword) ---
            AnimatorState armedIdle = MakeIdleState(sm, "Sword_Idle", Get("Sword_Idle"), swordWalk, new Vector3(450, 0, 0));
            AnimatorState armedLoco = MakeLocomotion(ctrl, sm, "Sword_Locomotion", swordWalk, swordRun, new Vector3(450, 120, 0));
            sm.defaultState = idle;

            // Idle <-> moving
            Link(idle, loco, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            Link(loco, idle, 0.2f).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            Link(armedIdle, armedLoco, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            Link(armedLoco, armedIdle, 0.2f).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            // Draw / sheathe
            Link(idle, armedIdle, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Armed");
            Link(armedIdle, idle, 0.2f).AddCondition(AnimatorConditionMode.IfNot, 0, "Armed");
            Link(loco, armedLoco, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Armed");
            Link(armedLoco, loco, 0.2f).AddCondition(AnimatorConditionMode.IfNot, 0, "Armed");

            // Jumps
            AnimatorState jump = AddOneShot(sm, "Jump", Get("Jump"), new Vector3(0, 300, 0));
            AnimatorState runJump = AddOneShot(sm, "Run_Jump", Get("Run_Jump") ?? Get("Jump"), new Vector3(225, 300, 0));
            AnimatorState swordJump = AddOneShot(sm, "Sword_Jump", Get("Sword_Jump") ?? Get("Jump"), new Vector3(450, 300, 0));
            AnimatorState attack = AddOneShot(sm, "Sword_Attack", Get("Sword_Attack"), new Vector3(675, 300, 0));

            if (jump != null)
            {
                var t = AnyTo(sm, jump);
                t.AddCondition(AnimatorConditionMode.If, 0, "Jump");
                t.AddCondition(AnimatorConditionMode.IfNot, 0, "Armed");
                t.AddCondition(AnimatorConditionMode.Less, 1.5f, "Speed");
                BackTo(jump, idle, 0.9f);
            }
            if (runJump != null)
            {
                var t = AnyTo(sm, runJump);
                t.AddCondition(AnimatorConditionMode.If, 0, "Jump");
                t.AddCondition(AnimatorConditionMode.IfNot, 0, "Armed");
                t.AddCondition(AnimatorConditionMode.Greater, 1.5f, "Speed");
                BackTo(runJump, loco, 0.85f);
            }
            if (swordJump != null)
            {
                var t = AnyTo(sm, swordJump);
                t.AddCondition(AnimatorConditionMode.If, 0, "Jump");
                t.AddCondition(AnimatorConditionMode.If, 0, "Armed");
                BackTo(swordJump, armedIdle, 0.9f);
            }
            if (attack != null)
            {
                AnyTo(sm, attack).AddCondition(AnimatorConditionMode.If, 0, "Attack");
                BackTo(attack, armedIdle, 0.9f);
            }

            // Anything that is in the file but not used above still gets a state so every clip is in the controller.
            var used = new HashSet<string> { "Idle", "Walk", "Run", "Sword_Idle", "Sword_Walk", "Sword_Run", "Jump", "Run_Jump", "Sword_Jump", "Sword_Attack" };
            int extra = 0;
            foreach (var kv in clips.Where(kv => !used.Contains(kv.Key)))
            {
                var s = sm.AddState(kv.Key, new Vector3(900, 120 + 70 * extra++, 0));
                s.motion = kv.Value;
                Log($"extra clip added as unconnected state: {kv.Key}");
            }

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Log($"controller: {ControllerPath} states={sm.states.Length}");
            return ctrl;
        }

        private static AnimatorState MakeIdleState(AnimatorStateMachine sm, string name, AnimationClip idleClip, AnimationClip fallback, Vector3 pos)
        {
            AnimatorState s = sm.AddState(name, pos);
            if (idleClip != null)
            {
                s.motion = idleClip;
            }
            else
            {
                // No idle animation yet: hold the first frame of the walk as a placeholder pose.
                s.motion = fallback;
                s.speed = 0f;
                Log($"NOTE: no '{name}' clip found, {name} state holds a frozen frame of '{(fallback ? fallback.name : "none")}' as a placeholder.");
            }
            return s;
        }

        private static AnimatorState MakeLocomotion(AnimatorController ctrl, AnimatorStateMachine sm, string name, AnimationClip walk, AnimationClip run, Vector3 pos)
        {
            var tree = new BlendTree
            {
                name = name,
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            var children = new List<ChildMotion>();
            if (walk) children.Add(new ChildMotion { motion = walk, threshold = 1f, timeScale = PlaybackScale(walk, TargetWalkSpeed), directBlendParameter = "Speed" });
            if (run) children.Add(new ChildMotion { motion = run, threshold = 2f, timeScale = PlaybackScale(run, TargetRunSpeed), directBlendParameter = "Speed" });
            tree.children = children.ToArray();

            AnimatorState s = sm.AddState(name, pos);
            s.motion = tree;
            return s;
        }

        private static AnimatorState AddOneShot(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos)
        {
            if (clip == null) return null;
            AnimatorState s = sm.AddState(name, pos);
            s.motion = clip;
            return s;
        }

        private static AnimatorStateTransition Link(AnimatorState from, AnimatorState to, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            return t;
        }

        private static AnimatorStateTransition AnyTo(AnimatorStateMachine sm, AnimatorState to)
        {
            AnimatorStateTransition t = sm.AddAnyStateTransition(to);
            t.hasExitTime = false;
            t.duration = 0.1f;
            t.canTransitionToSelf = false;
            return t;
        }

        private static void BackTo(AnimatorState from, AnimatorState to, float exitTime)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = 0.2f;
        }

        // ------------------------------------------------------------------ Foot-speed matching
        // Desired game speeds (m/s). Each locomotion clip is sped up (at most MaxPlaybackScale)
        // toward these, and Jack's actual move speed is set to what the feet really do,
        // so the feet never slide. Faster runs need a longer stride / quicker cadence in Blender.
        public const float TargetWalkSpeed = 1.4f;
        public const float TargetRunSpeed = 4.5f;
        private const float MaxPlaybackScale = 1.5f;
        private static readonly Dictionary<AnimationClip, float> groundSpeeds = new Dictionary<AnimationClip, float>();
        private static float matchedWalkSpeed = TargetWalkSpeed;
        private static float matchedRunSpeed = TargetRunSpeed;

        private static float PlaybackScale(AnimationClip clip, float targetSpeed)
        {
            if (clip == null || !groundSpeeds.TryGetValue(clip, out float natural) || natural < 0.2f) return 1f;
            float scale = Mathf.Clamp(targetSpeed / natural, 0.75f, MaxPlaybackScale);
            Log($"playback {clip.name}: feet move {natural:F2} m/s -> x{scale:F2} = {natural * scale:F2} m/s (wanted {targetSpeed:F2})");
            return scale;
        }

        private static void MeasureClipSpeeds(Dictionary<string, AnimationClip> clips, Avatar avatar)
        {
            groundSpeeds.Clear();
            matchedWalkSpeed = TargetWalkSpeed;
            matchedRunSpeed = TargetRunSpeed;
            var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(JackFbxPath));
            try
            {
                Animator anim = model.GetComponent<Animator>();
                if (anim == null) anim = model.AddComponent<Animator>();
                if (avatar != null) anim.avatar = avatar;
                Transform lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot), rf = anim.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform lt = anim.GetBoneTransform(HumanBodyBones.LeftToes), rt = anim.GetBoneTransform(HumanBodyBones.RightToes);
                if (lf == null || rf == null) return;

                foreach (string n in new[] { "Walk", "Run", "Sword_Walk", "Sword_Run" })
                    if (clips.TryGetValue(n, out AnimationClip clip))
                        groundSpeeds[clip] = MeasureGroundSpeed(model, clip, lf, rf, lt, rt);

                if (clips.TryGetValue("Walk", out var w) && groundSpeeds.TryGetValue(w, out var ws) && ws > 0.2f)
                    matchedWalkSpeed = ws * Mathf.Clamp(TargetWalkSpeed / ws, 0.75f, MaxPlaybackScale);
                if (clips.TryGetValue("Run", out var r) && groundSpeeds.TryGetValue(r, out var rs) && rs > 0.2f)
                    matchedRunSpeed = rs * Mathf.Clamp(TargetRunSpeed / rs, 0.75f, MaxPlaybackScale);
            }
            finally { Object.DestroyImmediate(model); }
        }

        // Ground speed = median backward speed of whichever foot is lower (the planted one),
        // measured at the ball of the foot so heel/toe roll doesn't skew it.
        private static float MeasureGroundSpeed(GameObject model, AnimationClip clip, Transform lf, Transform rf, Transform lt, Transform rt)
        {
            int n = Mathf.Max(60, Mathf.RoundToInt(clip.length * 120f));
            float step = clip.length / n;
            Vector3 prevL = Vector3.zero, prevR = Vector3.zero;
            var speeds = new List<float>();
            for (int i = 0; i <= n; i++)
            {
                clip.SampleAnimation(model, clip.length * i / n);
                Vector3 l = lt ? (lf.position + lt.position) * 0.5f : lf.position;
                Vector3 r = rt ? (rf.position + rt.position) * 0.5f : rf.position;
                l = model.transform.InverseTransformPoint(l);
                r = model.transform.InverseTransformPoint(r);
                if (i > 0)
                {
                    bool leftPlanted = l.y <= r.y;
                    float dz = leftPlanted ? prevL.z - l.z : prevR.z - r.z;
                    speeds.Add(dz / step);
                }
                prevL = l; prevR = r;
            }
            speeds.Sort();
            return Mathf.Abs(speeds[speeds.Count / 2]);
        }

        // ------------------------------------------------------------------ 4. Prefab
        private static GameObject BuildPrefab(AnimatorController ctrl, Avatar avatar, Material jackMaterial,
            Dictionary<string, AnimationClip> clips, float attackLength)
        {
            EnsureFolder(PrefabFolder);
            var jackModel = AssetDatabase.LoadAssetAtPath<GameObject>(JackFbxPath);

            var root = new GameObject("Jack");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(jackModel);
            model.name = "JackModel";
            model.transform.SetParent(root.transform, false);

            Animator anim = model.GetComponent<Animator>();
            if (anim == null) anim = model.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            if (avatar != null) anim.avatar = avatar;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Material: only replace slots that came in without a texture.
            if (jackMaterial != null)
            {
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] == null || !mats[i].HasProperty("_BaseMap") || mats[i].GetTexture("_BaseMap") == null)
                            mats[i] = jackMaterial;
                    r.sharedMaterials = mats;
                }
            }

            // Size: measure the real skinned mesh in the Idle pose (renderer bounds are padded and unreliable).
            if (clips.TryGetValue("Idle", out var idleClip)) idleClip.SampleAnimation(model, 0f);
            Bounds b = MeasureBounds(model);
            float height = b.size.y;
            Log($"Jack raw height: {height:F3} m");
            if (height < 1.4f || height > 2.4f)
            {
                Log($"NOTE: Jack is {height:F2} m tall in the FBX; consider fixing the export scale in Blender.");
                float s = 1.8f / Mathf.Max(0.0001f, height);
                model.transform.localScale *= s;
                b = MeasureBounds(model);
                height = b.size.y;
                Log($"Jack rescaled x{s:F3} -> {height:F2} m");
            }
            // Stand the feet on the root's origin.
            model.transform.localPosition += Vector3.up * (root.transform.position.y - b.min.y);

            var cc = root.AddComponent<CharacterController>();
            cc.height = height;
            cc.radius = Mathf.Clamp(height * 0.17f, 0.2f, 0.5f);
            cc.center = new Vector3(0f, height * 0.5f + 0.02f, 0f);
            cc.stepOffset = Mathf.Min(0.3f, height * 0.25f);
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;

            var reader = root.AddComponent<PlayerInputReader>();
            var jc = root.AddComponent<JackController>();
            var so = new SerializedObject(jc);
            so.FindProperty("input").objectReferenceValue = reader;
            so.FindProperty("animator").objectReferenceValue = anim;
            so.FindProperty("attackDuration").floatValue = attackLength * 0.9f;
            so.FindProperty("walkSpeed").floatValue = matchedWalkSpeed;
            so.FindProperty("runSpeed").floatValue = matchedRunSpeed;
            so.ApplyModifiedPropertiesWithoutUndo();
            Log($"speeds: walk={so.FindProperty("walkSpeed").floatValue:F2} run={so.FindProperty("runSpeed").floatValue:F2} m/s");

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Log("prefab: " + PrefabPath);
            return prefab;
        }

        private static Bounds MeasureBounds(GameObject go)
        {
            bool any = false;
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            void Add(Vector3 p) { if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }

            foreach (SkinnedMeshRenderer smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                foreach (Vector3 v in baked.vertices) Add(smr.transform.TransformPoint(v));
                Object.DestroyImmediate(baked);
            }
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null)
                    foreach (Vector3 v in mf.sharedMesh.vertices) Add(mf.transform.TransformPoint(v));

            if (!any) b = new Bounds(go.transform.position + Vector3.up * 0.9f, Vector3.one * 1.8f);
            return b;
        }

        // ------------------------------------------------------------------ 5. Scene
        private static void BuildScene(GameObject jackPrefab)
        {
            EnsureFolder(MaterialsFolder);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.sun = light;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.66f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.25f, 0.25f);

            // Floor (grey cube) + a few markers so movement is easy to read
            Material floorMat = MakeColorMaterial("M_Floor", new Color(0.5f, 0.5f, 0.5f));
            Material markerMat = MakeColorMaterial("M_Marker", new Color(0.33f, 0.33f, 0.35f));
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(200f, 1f, 200f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;
            floor.isStatic = true;

            var markers = new GameObject("Markers (delete freely)");
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                var m = GameObject.CreatePrimitive(PrimitiveType.Cube);
                m.name = "Marker_" + i;
                float h = 0.5f + (i % 3) * 0.75f;
                m.transform.SetParent(markers.transform);
                m.transform.position = new Vector3(Mathf.Cos(a) * 14f, h * 0.5f, Mathf.Sin(a) * 14f);
                m.transform.localScale = new Vector3(1f, h, 1f);
                m.GetComponent<Renderer>().sharedMaterial = markerMat;
                m.isStatic = true;
            }

            // Player
            var jack = (GameObject)PrefabUtility.InstantiatePrefab(jackPrefab, scene);
            jack.transform.position = Vector3.zero;

            // Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.fieldOfView = 55f;
            camGo.AddComponent<AudioListener>();
            var follow = camGo.AddComponent<FollowCamera>();
            follow.Target = jack.transform;
            camGo.transform.position = new Vector3(0f, 3.7f, -6f);
            camGo.transform.rotation = Quaternion.Euler(22f, 0f, 0f);

            // UI
            BuildTouchUI(out VirtualJoystick stick, out TouchButton jumpBtn, out TouchButton attackBtn, out TouchButton swordBtn);

            var reader = jack.GetComponent<PlayerInputReader>();
            var so = new SerializedObject(reader);
            so.FindProperty("joystick").objectReferenceValue = stick;
            so.FindProperty("jumpButton").objectReferenceValue = jumpBtn;
            so.FindProperty("attackButton").objectReferenceValue = attackBtn;
            so.FindProperty("swordButton").objectReferenceValue = swordBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            var jcSo = new SerializedObject(jack.GetComponent<JackController>());
            jcSo.FindProperty("cameraTransform").objectReferenceValue = camGo.transform;
            jcSo.ApplyModifiedPropertiesWithoutUndo();

            EnsureFolder("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Log("scene: " + ScenePath + " (first in Build Settings)");
        }

        private static void BuildTouchUI(out VirtualJoystick stick, out TouchButton jumpBtn, out TouchButton attackBtn, out TouchButton swordBtn)
        {
            var esGo = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("TouchControls", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            Sprite circle = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Joystick: left 45% of the screen is the touch zone, stick floats to the thumb.
            RectTransform zone = NewRect("JoystickZone", canvasGo.transform, new Vector2(0f, 0f), new Vector2(0.45f, 0.75f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var zoneImg = zone.gameObject.AddComponent<Image>();
            zoneImg.color = new Color(0f, 0f, 0f, 0f);
            RectTransform bg = NewRect("Background", zone, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(260f, 240f), new Vector2(280f, 280f));
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.sprite = circle; bgImg.color = new Color(1f, 1f, 1f, 0.35f); bgImg.raycastTarget = false;
            RectTransform knob = NewRect("Handle", bg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 120f));
            var knobImg = knob.gameObject.AddComponent<Image>();
            knobImg.sprite = circle; knobImg.color = new Color(1f, 1f, 1f, 0.9f); knobImg.raycastTarget = false;
            stick = zone.gameObject.AddComponent<VirtualJoystick>();
            stick.Setup(bg, knob, 120f);

            Text hint = NewText("Hint", zone, font, "push far to run", 26, new Color(1f, 1f, 1f, 0.55f));
            var hintRt = (RectTransform)hint.transform;
            hintRt.anchorMin = hintRt.anchorMax = Vector2.zero;
            hintRt.pivot = new Vector2(0.5f, 0.5f);
            hintRt.anchoredPosition = new Vector2(260f, 70f);
            hintRt.sizeDelta = new Vector2(300f, 40f);

            jumpBtn = NewButton("JumpButton", canvasGo.transform, circle, font, "JUMP", new Vector2(-110f, 110f), 210f);
            attackBtn = NewButton("AttackButton", canvasGo.transform, circle, font, "ATTACK", new Vector2(-360f, 100f), 160f);
            swordBtn = NewButton("SwordButton", canvasGo.transform, circle, font, "SWORD", new Vector2(-140f, 360f), 140f);
        }

        private static TouchButton NewButton(string name, Transform parent, Sprite sprite, Font font, string label, Vector2 pos, float size)
        {
            RectTransform rt = NewRect(name, parent, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), pos, new Vector2(size, size));
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = new Color(1f, 1f, 1f, 0.45f);
            Text t = NewText("Label", rt, font, label, Mathf.RoundToInt(size * 0.17f), new Color(0.1f, 0.1f, 0.1f, 0.9f));
            var trt = (RectTransform)t.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            return rt.gameObject.AddComponent<TouchButton>();
        }

        private static Text NewText(string name, Transform parent, Font font, string value, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.raycastTarget = false;
            return t;
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return rt;
        }

        private static Material MakeColorMaterial(string name, Color color)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.15f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ 6. Mobile settings
        private static void ConfigureMobilePlayerSettings()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            Log("player settings: landscape left/right only");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>Runs the builder once, the first time the editor loads these scripts.</summary>
    [InitializeOnLoad]
    internal static class JackPlaygroundAutoRun
    {
        static JackPlaygroundAutoRun()
        {
            if (Application.isBatchMode || File.Exists(JackPlaygroundBuilder.ReportPath)) return;
            EditorApplication.update += TryRun;
        }

        private static void TryRun()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= TryRun;
            if (File.Exists(JackPlaygroundBuilder.ReportPath)) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                File.WriteAllText(JackPlaygroundBuilder.ReportPath, "Skipped: scene save was cancelled. Use Blood and Gold > Build Jack Playground.");
                return;
            }
            JackPlaygroundBuilder.Build();
        }
    }
}
