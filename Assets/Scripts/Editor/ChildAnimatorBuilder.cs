using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

// CardChild.fbx의 클립으로 ChildAnimator.controller를 만들고 SummonManager.childAnimator에 연결한다
// Controller가 없으면 에디터가 로드될 때 자동으로 만든다. 다시 만들려면 Tools > Build Child Animator
[InitializeOnLoad]
public static class ChildAnimatorBuilder
{
    private const string ModelPath = "Assets/Masses/Models/CardChild.fbx";
    private const string ControllerPath = "Assets/Masses/Animators/ChildAnimator.controller";

    // ChildBehavior의 상태 이름과 같다. Child_Rig|Card_Pose_*는 Blender 내보내기 중복이라 쓰지 않는다
    private static readonly string[] Poses = { "CardFace", "Kneel", "LongSit" };
    private const string UpperBodyLayerName = "UpperBody";
    // UpperBody 레이어의 상태 이름. 클립은 Child_Rig|<상태 이름>
    private static readonly string[] UpperBodyStates = { "UpperBody_Clap", "UpperBody_Bend" };
    // UpperBody 레이어가 덮어쓰는 뼈. 이 경로와 그 아래 뼈들(가슴, 목, 머리, 팔)만 움직인다
    private const string UpperBodyRootPath = "Child_Rig/root/hips/spine";
    // Attention 레이어: 카드를 접었을 때 팔만 차렷 자세로 덮어쓴다. 상태 이름 = 클립 이름(Child_Rig|UpperBody_Attention)
    private const string AttentionLayerName = "Attention";
    private const string AttentionState = "UpperBody_Attention";
    // Attention 레이어가 덮어쓰는 뼈. 양쪽 어깨와 그 아래(팔, 손)
    private static readonly string[] ArmRootPaths =
    {
        "Child_Rig/root/hips/spine/chest/shoulder.L",
        "Child_Rig/root/hips/spine/chest/shoulder.R",
    };

    static ChildAnimatorBuilder()
    {
        EditorApplication.delayCall += EnsureBuilt;
    }

    // 클립 범위를 고치고, Controller가 없거나 빠진 레이어·상태·클립이 있으면 다시 만든다
    // 상태의 motion이 살아 있어도 실행용 클립 목록(animationClips)이 비어 있으면 실행 중에 아무 클립도 재생되지 않으므로 다시 만든다
    private static void EnsureBuilt()
    {
        FixClipRanges();

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null || controller.animationClips.Length == 0
            || !HasStates(controller, UpperBodyLayerName, UpperBodyStates) || !HasStates(controller, AttentionLayerName, new[] { AttentionState }))
            Build();
    }

    // layerName 레이어에 stateNames 상태가 모두 있고 클립도 연결되어 있는지
    private static bool HasStates(AnimatorController controller, string layerName, string[] stateNames)
    {
        AnimatorControllerLayer layer = controller.layers.FirstOrDefault(l => l.name == layerName);
        return layer != null && stateNames.All(name => layer.stateMachine.states.Any(s => s.state.name == name && s.state.motion != null));
    }

    // FBX를 다시 임포트하면 클립 객체가 새로 만들어진다. fileID가 같아 상태의 motion은 그대로 보여도
    // Controller의 실행용 클립 목록은 갱신되지 않아 모든 애니메이션이 멈추므로, 임포트될 때마다 Controller를 다시 채운다
    private class ModelPostprocessor : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (importedAssets.Contains(ModelPath))
                EditorApplication.delayCall += Build;
        }
    }

    // Blender는 포즈를 1프레임짜리 take로 내보내는데, Unity 기본 클립 범위는 0-0프레임이라 커브가 없는 빈 클립이 된다
    // 클립 범위를 0-1프레임으로 늘려 다시 임포트한다. 클립 이름은 그대로라 Controller의 참조도 유지된다
    // 클립 목록을 한 번 저장한 뒤에는 FBX에 새로 생긴 take가 저절로 들어오지 않으므로, 빠진 take도 함께 더한다
    private static void FixClipRanges()
    {
        ModelImporter importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (importer == null) return;

        List<ModelImporterClipAnimation> clipAnimations = importer.clipAnimations.ToList();
        bool changed = false;
        foreach (ModelImporterClipAnimation take in importer.defaultClipAnimations)
        {
            if (clipAnimations.Any(clip => clip.takeName == take.takeName)) continue;
            clipAnimations.Add(take);
            changed = true;
        }
        foreach (ModelImporterClipAnimation clip in clipAnimations)
        {
            if (clip.lastFrame > clip.firstFrame) continue;
            clip.lastFrame = clip.firstFrame + 1f;
            changed = true;
        }
        if (!changed) return;

        importer.clipAnimations = clipAnimations.ToArray();
        importer.SaveAndReimport();
        Debug.Log($"[ChildAnimatorBuilder] Updated clip list of {ModelPath}");
    }

    [MenuItem("Tools/Build Child Animator")]
    public static void Build()
    {
        FixClipRanges();
        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath)
            .OfType<AnimationClip>()
            .Where(clip => !clip.name.StartsWith("__preview__"))
            .ToArray();

        // 지우고 새로 만들면 guid가 바뀌어 씬의 참조가 끊기므로, 있던 Controller는 레이어만 비우고 다시 채운다
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.RemoveLayer(0);
        }
        else
        {
            while (controller.layers.Length > 0)
                controller.RemoveLayer(0);
            foreach (AvatarMask oldMask in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<AvatarMask>())
                Object.DestroyImmediate(oldMask, true);
        }

        // Base 레이어: Pose_* (Child_Rig|Pose_*)
        controller.AddLayer("Body");
        AddStates(controller.layers[0].stateMachine, clips, "Pose_", "Child_Rig|Pose_");

        // Card 레이어: Card_Pose_* (Card|Card_Pose_*). 새 레이어의 기본 Weight는 0이므로 1로 둔다
        AnimatorControllerLayer cardLayer = new AnimatorControllerLayer
        {
            name = "Card",
            defaultWeight = 1f,
            stateMachine = new AnimatorStateMachine { name = "Card", hideFlags = HideFlags.HideInHierarchy },
        };
        AssetDatabase.AddObjectToAsset(cardLayer.stateMachine, controller);
        controller.AddLayer(cardLayer);
        AddStates(cardLayer.stateMachine, clips, "Card_Pose_", "Card|Card_Pose_");

        // 레이어 순서는 ChildBehavior의 레이어 번호와 같다. 박수·꺾기가 차렷보다 위에 와야 접은 채로도 박수를 칠 수 있다
        AddAttentionLayer(controller, clips);
        AddUpperBodyLayer(controller, clips);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        AssignToSummonManagers(controller);
        Debug.Log($"[ChildAnimatorBuilder] Built {ControllerPath}");
    }

    private static void AddStates(AnimatorStateMachine stateMachine, AnimationClip[] clips, string statePrefix, string clipPrefix)
    {
        for (int i = 0; i < Poses.Length; i++)
        {
            string clipName = clipPrefix + Poses[i];
            AnimationClip clip = clips.FirstOrDefault(c => c.name == clipName);
            if (clip == null)
                Debug.LogError($"[ChildAnimatorBuilder] No clip '{clipName}' in {ModelPath}.");

            AnimatorState state = stateMachine.AddState(statePrefix + Poses[i], new Vector3(300f, 60f * i, 0f));
            state.motion = clip;
            if (i == 0)
                stateMachine.defaultState = state;
        }
    }

    // Attention 레이어: 팔만 차렷 자세(UpperBody_Attention)로 덮어쓴다
    // 기본 Weight는 0이고, ChildBehavior가 카드를 접은 동안 1로 올린다
    private static void AddAttentionLayer(AnimatorController controller, AnimationClip[] clips)
    {
        AvatarMask mask = new AvatarMask { name = "ArmMask" };
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        mask.AddTransformPath(model.transform);
        for (int i = 0; i < mask.transformCount; i++)
        {
            string path = mask.GetTransformPath(i);
            mask.SetTransformActive(i, ArmRootPaths.Any(root => path == root || path.StartsWith(root + "/")));
        }
        AssetDatabase.AddObjectToAsset(mask, controller);

        AnimatorControllerLayer layer = new AnimatorControllerLayer
        {
            name = AttentionLayerName,
            defaultWeight = 0f,
            avatarMask = mask,
            stateMachine = new AnimatorStateMachine { name = AttentionLayerName, hideFlags = HideFlags.HideInHierarchy },
        };
        AssetDatabase.AddObjectToAsset(layer.stateMachine, controller);
        controller.AddLayer(layer);

        string clipName = "Child_Rig|" + AttentionState;
        AnimationClip clip = clips.FirstOrDefault(c => c.name == clipName);
        if (clip == null)
            Debug.LogError($"[ChildAnimatorBuilder] No clip '{clipName}' in {ModelPath}.");

        // 자세 하나뿐이라 늘 이 상태에 머물고, 보이는 정도는 레이어 Weight로 정한다
        AnimatorState state = layer.stateMachine.AddState(AttentionState, new Vector3(300f, 0f, 0f));
        state.motion = clip;
        state.writeDefaultValues = false;
        layer.stateMachine.defaultState = state;
    }

    // UpperBody 레이어: UpperBody_Clap, UpperBody_Bend. 박수 클립은 다리가 무릎 꿇은 자세로 고정되어 있어 상체만 덮어쓰도록 마스크를 씌운다
    // 기본 Weight는 0이고, ChildBehavior가 상체 동작을 재생하는 동안에만 1로 올린다
    private static void AddUpperBodyLayer(AnimatorController controller, AnimationClip[] clips)
    {
        AvatarMask mask = new AvatarMask { name = "UpperBodyMask" };
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        mask.AddTransformPath(model.transform);
        for (int i = 0; i < mask.transformCount; i++)
        {
            string path = mask.GetTransformPath(i);
            mask.SetTransformActive(i, path == UpperBodyRootPath || path.StartsWith(UpperBodyRootPath + "/"));
        }
        AssetDatabase.AddObjectToAsset(mask, controller);

        AnimatorControllerLayer layer = new AnimatorControllerLayer
        {
            name = UpperBodyLayerName,
            defaultWeight = 0f,
            avatarMask = mask,
            stateMachine = new AnimatorStateMachine { name = UpperBodyLayerName, hideFlags = HideFlags.HideInHierarchy },
        };
        AssetDatabase.AddObjectToAsset(layer.stateMachine, controller);
        controller.AddLayer(layer);

        // 박수를 치지 않을 때 머무는 빈 상태. Write Defaults를 끄지 않으면 상체를 기본 자세로 덮어쓴다
        AnimatorState empty = layer.stateMachine.AddState("Empty", new Vector3(300f, 0f, 0f));
        empty.writeDefaultValues = false;
        layer.stateMachine.defaultState = empty;

        for (int i = 0; i < UpperBodyStates.Length; i++)
        {
            string clipName = "Child_Rig|" + UpperBodyStates[i];
            AnimationClip clip = clips.FirstOrDefault(c => c.name == clipName);
            if (clip == null)
                Debug.LogError($"[ChildAnimatorBuilder] No clip '{clipName}' in {ModelPath}.");

            AnimatorState state = layer.stateMachine.AddState(UpperBodyStates[i], new Vector3(300f, 60f * (i + 1), 0f));
            state.motion = clip;
            state.writeDefaultValues = false;
        }
    }

    // 열린 씬의 SummonManager에 연결하고 씬을 dirty로 표시한다
    private static void AssignToSummonManagers(AnimatorController controller)
    {
        foreach (SummonManager manager in Object.FindObjectsByType<SummonManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            SerializedObject serialized = new SerializedObject(manager);
            serialized.FindProperty("childAnimator").objectReferenceValue = controller;
            if (serialized.ApplyModifiedProperties())
                EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        }
    }
}
