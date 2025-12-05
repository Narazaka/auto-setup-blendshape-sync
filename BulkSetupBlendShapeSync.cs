using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using nadena.dev.modular_avatar.core;

namespace Narazaka.VRChat.BulkSetupBlendShapeSync
{
    public class BulkSetupBlendShapeSync : EditorWindow
    {
        [MenuItem("GameObject/[Bulk] Setup BlendShapeSync", false)]
        public static void TrySetupOrWindow()
        {
            GetWindow<BulkSetupBlendShapeSync>("[Bulk] Setup BlendShapeSync");
        }

        [MenuItem("GameObject/[Bulk] Setup BlendShapeSync", true)]
        public static bool ValidateTrySetupOrWindow()
        {
            return Selection.gameObjects.Any(obj => obj.GetComponentInParent<VRCAvatarDescriptor>() != null);
        }

        HashSet<VRCAvatarDescriptor> _avatars = new HashSet<VRCAvatarDescriptor>();
        Dictionary<VRCAvatarDescriptor, IList<SkinnedMeshBlendShapeInfo>> _avatarBlendShapes = new Dictionary<VRCAvatarDescriptor, IList<SkinnedMeshBlendShapeInfo>>();
        Dictionary<VRCAvatarDescriptor, Dictionary<SkinnedMeshRenderer, List<(string label, (SkinnedMeshRenderer mesh, string blendShape) value)>>> _avatarBlendShapeSelectOptions = new Dictionary<VRCAvatarDescriptor, Dictionary<SkinnedMeshRenderer, List<(string label, (SkinnedMeshRenderer mesh, string blendShape) value)>>>();
        Dictionary<VRCAvatarDescriptor, List<(string label, (SkinnedMeshRenderer mesh, string blendShape) value)>> _avatarBlendShapeSelectUnmatchOptions = new Dictionary<VRCAvatarDescriptor, List<(string label, (SkinnedMeshRenderer mesh, string blendShape) value)>>();
        HashSet<GameObject> _clothRoots = new HashSet<GameObject>();
        Dictionary<GameObject, IList<SkinnedMeshBlendShapeInfo>> _clothBlendShapes = new Dictionary<GameObject, IList<SkinnedMeshBlendShapeInfo>>();
        Dictionary<GameObject, Dictionary<SkinnedMeshRenderer, Dictionary<string, (SkinnedMeshRenderer mesh, string blendShape)>>> _blendShapeMatches = new Dictionary<GameObject, Dictionary<SkinnedMeshRenderer, Dictionary<string, (SkinnedMeshRenderer mesh, string blendShape)>>>();

        Vector2 _scrollPosition = Vector2.zero;

        void OnGUI()
        {
            var nowAvatars = Selection.gameObjects.Select(obj => obj.GetComponentInParent<VRCAvatarDescriptor>()).Distinct().Where(descriptor => descriptor != null).ToHashSet();
            if (!nowAvatars.SetEquals(_avatars))
            {
                _avatars = nowAvatars;
                _avatarBlendShapes.Clear();
                _avatarBlendShapeSelectOptions.Clear();
                _avatarBlendShapeSelectUnmatchOptions.Clear();
                _clothBlendShapes.Clear();
            }

            var nowClothRoots = Selection.gameObjects.ToHashSet();
            if (!nowClothRoots.SetEquals(_clothRoots))
            {
                _clothRoots = nowClothRoots;
                _clothBlendShapes.Clear();
            }

            if (GUILayout.Button("Apply"))
            {
                Apply();
            }

            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            foreach (var obj in Selection.gameObjects)
            {
                ShowBlendShapeMatch(obj);
            }

            EditorGUILayout.EndScrollView();
        }

        void Apply()
        {
            foreach (var clothRoot in _blendShapeMatches.Keys.ToArray())
            {
                if (clothRoot == null)
                {
                    _blendShapeMatches.Remove(clothRoot);
                }
            }
            foreach (var matches in _blendShapeMatches)
            {
                var clothRoot = matches.Key;
                var avatarDescriptor = clothRoot.GetComponentInParent<VRCAvatarDescriptor>();
                if (avatarDescriptor == null) continue;
                var blendShapeMatch = matches.Value;
                foreach (var match in blendShapeMatch)
                {
                    var smr = match.Key;
                    var added = false;
                    var blendShapeSync = smr.GetComponent<ModularAvatarBlendshapeSync>();
                    if (blendShapeSync == null)
                    {
                        blendShapeSync = smr.gameObject.AddComponent<ModularAvatarBlendshapeSync>();
                        added = true;
                    } else
                    {
                        Undo.RecordObject(blendShapeSync, "Update ModularAvatarBlendshapeSync");
                    }
                    foreach (var mapping in match.Value)
                    {
                        var blendShapeName = mapping.Key;
                        var target = mapping.Value;
                        var referenceMesh = new AvatarObjectReference();
                        referenceMesh.Set(target.mesh.gameObject);
                        var binding = new BlendshapeBinding
                        {
                            ReferenceMesh = referenceMesh,
                            Blendshape = target.blendShape,
                            LocalBlendshape = target.blendShape == blendShapeName ? "" : blendShapeName,
                        };
                        var existIndex = blendShapeSync.Bindings.FindIndex(b => b.LocalBlendshape == blendShapeName || (string.IsNullOrEmpty(b.LocalBlendshape) && b.Blendshape == blendShapeName));
                        if (existIndex >= 0)
                        {
                            blendShapeSync.Bindings[existIndex] = binding;
                        }
                        else
                        {
                            blendShapeSync.Bindings.Add(binding);
                        }
                    }
                    if (added)
                    {
                        Undo.RegisterCreatedObjectUndo(blendShapeSync, "Add ModularAvatarBlendshapeSync");
                    }
                }
            }
        }

        void ShowBlendShapeMatch(GameObject clothRoot)
        {
            var avatarDescriptor = clothRoot.GetComponentInParent<VRCAvatarDescriptor>();
            if (avatarDescriptor == null)
            {
                EditorGUILayout.HelpBox($"No VRCAvatarDescriptor found on {clothRoot.name} or its parents.", MessageType.Warning);
                return;
            }

            var clothBlendShapeInfos = GetClothBlendShapesCached(clothRoot);
            if (clothBlendShapeInfos.Count == 0)
            {
                EditorGUILayout.HelpBox($"No blend shapes found under {clothRoot.name}.", MessageType.Info);
                return;
            }

            var avatarBlendShapeInfos = GetAvatarBlendShapesCached(avatarDescriptor);
            var blendShapeMatch = GetBlendShapeMatchCached(avatarDescriptor, clothRoot);
            var avatarBlendShapeSelectOptions = GetAvatarBlendShapeSlectOptionsCached(avatarDescriptor);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(GetPath(avatarDescriptor.transform, clothRoot.transform), EditorStyles.boldLabel);
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.ObjectField(clothRoot, typeof(GameObject), true);
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
            EditorGUI.indentLevel++;

            foreach (var clothBlendShapeInfo in clothBlendShapeInfos)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(GetPath(clothRoot, clothBlendShapeInfo.SkinnedMeshRenderer), EditorStyles.boldLabel);
                EditorGUI.BeginDisabledGroup(true);
                EditorGUILayout.ObjectField(clothBlendShapeInfo.SkinnedMeshRenderer, typeof(SkinnedMeshRenderer), true);
                EditorGUI.EndDisabledGroup();
                EditorGUILayout.EndHorizontal();

                EditorGUI.indentLevel++;
                foreach (var clothBlendShapeName in clothBlendShapeInfo.BlendShapeNames)
                {
                    EditorGUILayout.BeginHorizontal();
                    if (blendShapeMatch.TryGetValue(clothBlendShapeInfo.SkinnedMeshRenderer, out var blendShapeMatchByMesh) && blendShapeMatchByMesh.TryGetValue(clothBlendShapeName, out var match))
                    {
                        var options = avatarBlendShapeSelectOptions[match.mesh];
                        var currentIndex = options.FindIndex(o => o.value.mesh == match.mesh && o.value.blendShape == match.blendShape);
                        using (var check = new EditorGUI.ChangeCheckScope())
                        {
                            var index = EditorGUILayout.Popup(clothBlendShapeName, currentIndex, options.Select(o => o.label).ToArray());
                            if (check.changed)
                            {
                                var selectedOption = options[index];
                                blendShapeMatchByMesh[clothBlendShapeName] = selectedOption.value;
                            }
                        }
                        using (var check = new EditorGUI.ChangeCheckScope())
                        {
                            var newMesh = (SkinnedMeshRenderer)EditorGUILayout.ObjectField(GetPath(avatarDescriptor.transform, match.mesh.transform), match.mesh, typeof(SkinnedMeshRenderer), true);
                            if (check.changed)
                            {
                                if (newMesh == null)
                                {
                                    blendShapeMatchByMesh.Remove(clothBlendShapeName);
                                }
                                else
                                {
                                    var newMatch = (mesh: newMesh, blendShape: clothBlendShapeName);
                                    if (avatarBlendShapeInfos.Any(i => i.SkinnedMeshRenderer == newMatch.mesh && i.BlendShapeNames.Contains(newMatch.blendShape)))
                                    {
                                        blendShapeMatchByMesh[clothBlendShapeName] = newMatch;
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        var options = _avatarBlendShapeSelectUnmatchOptions[avatarDescriptor];
                        var currentIndex = -1;
                        using (var check = new EditorGUI.ChangeCheckScope())
                        {
                            var index = EditorGUILayout.Popup(clothBlendShapeName, currentIndex, options.Select(o => o.label).ToArray());
                            if (check.changed)
                            {
                                var selectedOption = options[index];
                                blendShapeMatchByMesh[clothBlendShapeName] = selectedOption.value;
                            }
                        }
                        using (var check = new EditorGUI.ChangeCheckScope())
                        {
                            var newMesh = (SkinnedMeshRenderer)EditorGUILayout.ObjectField("(None)", null, typeof(SkinnedMeshRenderer), true);
                            if (check.changed)
                            {
                                var newMatch = (mesh: newMesh, blendShape: clothBlendShapeName);
                                if (avatarBlendShapeInfos.Any(i => i.SkinnedMeshRenderer == newMatch.mesh && i.BlendShapeNames.Contains(newMatch.blendShape)))
                                {
                                    blendShapeMatchByMesh[clothBlendShapeName] = newMatch;
                                }
                            }
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                }
                EditorGUI.indentLevel--;
            }

            EditorGUI.indentLevel--;
        }

        IList<SkinnedMeshBlendShapeInfo> GetAvatarBlendShapesCached(VRCAvatarDescriptor avatarDescriptor)
        {
            if (!_avatarBlendShapes.TryGetValue(avatarDescriptor, out var avatarBlendShapeInfos))
            {
                avatarBlendShapeInfos = GetAvatarBlendShapes(avatarDescriptor);
                _avatarBlendShapes[avatarDescriptor] = avatarBlendShapeInfos;
            }
            return avatarBlendShapeInfos;
        }

        IList<SkinnedMeshBlendShapeInfo> GetAvatarBlendShapes(VRCAvatarDescriptor avatarDescriptor)
        {
            // 直接の子（1階層のみ avatar/foo）となるskinned mesh rendererを探す（avatar/foo/barは除外）
            var rootSkinnedMeshes = new List<SkinnedMeshRenderer>();
            foreach (Transform t in avatarDescriptor.transform)
            {
                var skinnedMeshRenderer = t.GetComponent<SkinnedMeshRenderer>();
                if (skinnedMeshRenderer != null)
                {
                    rootSkinnedMeshes.Add(skinnedMeshRenderer);
                }
            }

            return GetSkinnedMeshBlendShapeInfos(rootSkinnedMeshes)
                // 顔→身体→服の順に表示したいので、ブレンドシェイプ数の多い順にソートする
                .OrderBy(i => i.BlendShapeNames.Count).Reverse()
                .ToList();
        }

        IList<SkinnedMeshBlendShapeInfo> GetClothBlendShapesCached(GameObject clothRoot)
        {
            if (!_clothBlendShapes.TryGetValue(clothRoot, out var clothBlendShapeInfos))
            {
                clothBlendShapeInfos = GetClothBlendShapes(clothRoot);
                _clothBlendShapes[clothRoot] = clothBlendShapeInfos;
            }
            return clothBlendShapeInfos;
        }

        IList<SkinnedMeshBlendShapeInfo> GetClothBlendShapes(GameObject clothRoot)
        {
            var skinnedMeshRenderers = clothRoot.GetComponentsInChildren<SkinnedMeshRenderer>();
            return GetSkinnedMeshBlendShapeInfos(skinnedMeshRenderers).ToList();
        }

        IEnumerable<SkinnedMeshBlendShapeInfo> GetSkinnedMeshBlendShapeInfos(IEnumerable<SkinnedMeshRenderer> skinnedMeshRenderers) =>
            skinnedMeshRenderers.Where(m => m.sharedMesh != null && m.sharedMesh.blendShapeCount > 0).Select(GetBlendShapeInfo);

        SkinnedMeshBlendShapeInfo GetBlendShapeInfo(SkinnedMeshRenderer skinnedMeshRenderer)
        {
            var blendShapeInfo = new SkinnedMeshBlendShapeInfo
            {
                SkinnedMeshRenderer = skinnedMeshRenderer,
            };
            var mesh = skinnedMeshRenderer.sharedMesh;
            for (var i = 0; i < mesh.blendShapeCount; i++)
            {
                var blendShapeName = mesh.GetBlendShapeName(i);
                blendShapeInfo.BlendShapeNames.Add(blendShapeName);
            }
            return blendShapeInfo;
        }

        Dictionary<SkinnedMeshRenderer, Dictionary<string, (SkinnedMeshRenderer mesh, string blendShape)>> GetBlendShapeMatchCached(VRCAvatarDescriptor avatar, GameObject clothRoot)
        {
            if (!_blendShapeMatches.TryGetValue(clothRoot, out var blendShapeMatch))
            {
                blendShapeMatch = GetInitialBlendShapeMatch(avatar, clothRoot);
                _blendShapeMatches[clothRoot] = blendShapeMatch;
            }
            return blendShapeMatch;
        }

        Dictionary<SkinnedMeshRenderer, Dictionary<string, (SkinnedMeshRenderer mesh, string blendShape)>> GetInitialBlendShapeMatch(VRCAvatarDescriptor avatar, GameObject clothRoot)
        {
            // 同名BlendShapeを持つSkinnedMeshRenderer同士をマッチングする
            var result = new Dictionary<SkinnedMeshRenderer, Dictionary<string, (SkinnedMeshRenderer mesh, string blendShape)>>();
            var avatarBlendShapeInfos = GetAvatarBlendShapesCached(avatar);
            var clothBlendShapeInfos = GetClothBlendShapesCached(clothRoot);
            foreach (var clothBlendShapeInfo in clothBlendShapeInfos)
            {
                var clothMesh = clothBlendShapeInfo.SkinnedMeshRenderer;
                var clothBlendShapeMatch = new Dictionary<string, (SkinnedMeshRenderer mesh, string blendShape)>();
                foreach (var clothBlendShapeName in clothBlendShapeInfo.BlendShapeNames)
                {
                    foreach (var avatarBlendShapeInfo in avatarBlendShapeInfos)
                    {
                        if (avatarBlendShapeInfo.BlendShapeNames.Contains(clothBlendShapeName))
                        {
                            clothBlendShapeMatch[clothBlendShapeName] = (avatarBlendShapeInfo.SkinnedMeshRenderer, clothBlendShapeName);
                            break;
                        }
                    }
                }
                result[clothMesh] = clothBlendShapeMatch;
            }
            return result;
        }

        Dictionary<SkinnedMeshRenderer, List<(string label, (SkinnedMeshRenderer mesh, string blendShape) value)>> GetAvatarBlendShapeSlectOptionsCached(VRCAvatarDescriptor avatar)
        {
            if (!_avatarBlendShapeSelectOptions.TryGetValue(avatar, out var options))
            {
                options = GetAvatarBlendShapeSelectOptionsFocused(avatar);
                _avatarBlendShapeSelectOptions[avatar] = options;
                _avatarBlendShapeSelectUnmatchOptions[avatar] = GetAvatarBlendShapeSelectOptionsGeneral(avatar);
            }
            return options;
        }

        Dictionary<SkinnedMeshRenderer, List<(string label, (SkinnedMeshRenderer mesh, string blendShape) value)>> GetAvatarBlendShapeSelectOptionsFocused(VRCAvatarDescriptor avatar)
        {
            var options = new Dictionary<SkinnedMeshRenderer, List<(string, (SkinnedMeshRenderer, string))>>();
            var avatarBlendShapeInfos = GetAvatarBlendShapesCached(avatar);
            foreach (var avatarBlendShapeInfo in avatarBlendShapeInfos)
            {
                var blendShapeOptions = new List<(string, (SkinnedMeshRenderer, string))>();
                // other options
                blendShapeOptions.AddRange(GetAvatarBlendShapeSelectOptionsGeneral(avatar, avatarBlendShapeInfo));
                // self options
                var mesh = avatarBlendShapeInfo.SkinnedMeshRenderer;
                foreach (var blendShapeName in avatarBlendShapeInfo.BlendShapeNames)
                {
                    blendShapeOptions.Add((blendShapeName, (mesh, blendShapeName)));
                }
                options[mesh] = blendShapeOptions;
            }
            return options;
        }

        List<(string label, (SkinnedMeshRenderer mesh, string blendShape) value)> GetAvatarBlendShapeSelectOptionsGeneral(VRCAvatarDescriptor avatar, SkinnedMeshBlendShapeInfo ignore = null)
        {
            var avatarBlendShapeInfos = GetAvatarBlendShapesCached(avatar);
            var options = new List<(string, (SkinnedMeshRenderer, string))>();
            foreach (var otherAvatarBlendShapeInfo in avatarBlendShapeInfos)
            {
                if (otherAvatarBlendShapeInfo == ignore) continue;
                var otherMesh = otherAvatarBlendShapeInfo.SkinnedMeshRenderer;
                foreach (var blendShapeName in otherAvatarBlendShapeInfo.BlendShapeNames)
                {
                    options.Add(($"> {GetPath(avatar.transform, otherMesh.transform)}/{blendShapeName}", (otherMesh, blendShapeName)));
                }
            }
            return options;
        }

        string GetPath(Transform root, Transform target)
        {
            var path = target.name;
            var current = target;
            while (current.parent != null && current.parent != root)
            {
                current = current.parent;
                path = current.name + "/" + path;
            }
            return path;
        }

        string GetPath(Component root, Component target) => GetPath(root.transform, target.transform);

        string GetPath(GameObject root, Component target) => GetPath(root.transform, target.transform);

        class SkinnedMeshBlendShapeInfo
        {
            public SkinnedMeshRenderer SkinnedMeshRenderer { get; set; }
            public List<string> BlendShapeNames { get; set; } = new List<string>();
        }
    }
}
