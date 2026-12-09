// Scène Quest-ready (cours 1, d12 et d28 ; cours 2, d6-7 et d12).
//   Rendu Quest : Mobile_RPAsset en render scale 0,9 et MSAA 2x (pas d'AA lourd), Mobile_Renderer sans
//                 post-process, foveated rendering fixe (feature OpenXR Android, API SRP Foveation),
//                 skybox plafonnée à 1024 par face sur Android.
//   Variantes   : <Asset>_PCVR = modèle détaillé, <Asset>_Quest = prefab variant de <Asset>_PCVR avec
//                 le modèle allégé (L1a) et moins de matériaux, pour le dojo, la bombe et l'avatar.
//                 Toutes deux sont adressables (même adresse, label de plateforme), comme les FX.
//   Contenu de base : la bombe de jeu, les avatars et les sabres de la scène portent le visuel Quest,
//                 et le dojo n'est plus dans la scène : aucune référence directe au contenu PCVR,
//                 donc rien de PCVR dans l'APK. Le PCVR arrive par Addressables (PlatformVariant).
//   Unity -batchmode -quit -buildTarget Android -projectPath . -executeMethod FruitNinjaTools.QuestReadySetup.Run -logFile <log>
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using Object = UnityEngine.Object;

namespace FruitNinjaTools
{
    public static class QuestReadySetup
    {
        const string DojoFbx = "Assets/Models/Environment/dojo mockup.fbx";
        const string DojoQuestFbx = "Assets/Models/Environment/dojo mockup_Quest.fbx";
        const string BombFbx = "Assets/Models/Bomb/Bomb.fbx";
        const string BombQuestFbx = "Assets/Models/Bomb/Bomb_Quest.fbx";
        const string AvatarFbx = "Assets/FruitNinja/Avatar/Models/Armature.fbx";
        const string AvatarQuestFbx = "Assets/FruitNinja/Avatar/Models/Armature_Quest.fbx";
        const string AvatarQuestMesh = "Assets/FruitNinja/Avatar/Models/Armature_Mesh_Quest.asset";
        const string AvatarMaterial = "Assets/FruitNinja/Avatar/Models/M_PlayerAvatar.mat";
        const string BombPrefab = "Assets/Prefabs/Bombs/Bomb.prefab";
        const string KatanaQuest = "Assets/Prefabs/Katanas/Katana_Quest.prefab";
        static readonly string[] Sabers = { "Assets/Prefabs/Katanas/Katana_Left.prefab", "Assets/Prefabs/Katanas/Katana_Right.prefab" };
        const string Skybox = "Assets/Textures/Skybox/citrus_orchard_road_puresky_4k.exr";
        const string EnvironmentScene = "Assets/Scenes/EnvironmentScene.unity";
        const string InteractionScene = "Assets/Scenes/InteractionScene.unity";
        const string MainScene = "Assets/Scenes/MainXRScene.unity";

        public const string DojoPCVR = "Assets/Prefabs/Environment/Dojo_PCVR.prefab";
        public const string DojoQuest = "Assets/Prefabs/Environment/Dojo_Quest.prefab";
        public const string BombPCVR = "Assets/Prefabs/Bombs/Bomb_PCVR.prefab";
        public const string BombQuest = "Assets/Prefabs/Bombs/Bomb_Quest.prefab";
        public const string AvatarPCVR = "Assets/Prefabs/Avatar/Avatar_PCVR.prefab";
        public const string AvatarQuest = "Assets/Prefabs/Avatar/Avatar_Quest.prefab";

        public static void Run()
        {
            try
            {
                ConfigureRendering();
                MatchImport(DojoFbx, DojoQuestFbx, true);
                MatchImport(BombFbx, BombQuestFbx, true);
                MatchImport(AvatarFbx, AvatarQuestFbx, false); // l'original garde son rig humanoïde
                // Les variantes partent du contenu d'origine (dojo de la scène, matériaux de la bombe),
                // que la première passe remplace : une fois générées, elles sont gardées.
                Mesh avatarMesh;
                if (File.Exists(DojoPCVR))
                {
                    avatarMesh = AssetDatabase.LoadAssetAtPath<Mesh>(AvatarQuestMesh);
                    Debug.Log("[QuestReadySetup] Variantes déjà générées : gardées");
                }
                else
                {
                    BuildBomb();
                    avatarMesh = BuildAvatar();
                    BuildDojo();
                }
                WireScenes(avatarMesh);
                AddressablesSetup.Run();
                AssetDatabase.SaveAssets();
                Debug.Log("[QuestReadySetup] Terminé.");
            }
            catch (Exception e)
            {
                Debug.LogError("[QuestReadySetup] ÉCHEC : " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        static void ConfigureRendering()
        {
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            rp.renderScale = 0.9f;
            rp.msaaSampleCount = 2;
            EditorUtility.SetDirty(rp);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/Mobile_Renderer.asset");
            renderer.postProcessData = null; // pas de passe de post-process sur Quest
            EditorUtility.SetDirty(renderer);

            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var foveation = openxr.GetFeature<FoveatedRenderingFeature>();
            foveation.enabled = true;
            openxr.foveatedRenderingApi = OpenXRSettings.BackendFovationApi.SRPFoveation;
            EditorUtility.SetDirty(foveation);
            EditorUtility.SetDirty(openxr);

            var sky = (TextureImporter)AssetImporter.GetAtPath(Skybox);
            var android = sky.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 1024;
            sky.SetPlatformTextureSettings(android);
            sky.SaveAndReimport();
            var cube = AssetDatabase.LoadAssetAtPath<Texture>(Skybox);
            Debug.Log($"[QuestReadySetup] Rendu Quest : render scale {rp.renderScale}, MSAA {rp.msaaSampleCount}x, post-process coupé, " +
                      $"FFR {foveation.enabled} ({openxr.foveatedRenderingApi}) ; skybox {cube.width}x{cube.height} " +
                      $"pour {EditorUserBuildSettings.activeBuildTarget}");
        }

        // Réglages d'import du modèle Quest alignés sur l'original. Décor et bombe : pas de rig,
        // donc pas d'Animator inutile. Avatar : rig générique sans Avatar, juste assez pour garder
        // le SkinnedMeshRenderer (sans rig, Unity l'importe en mesh statique) ; il ne sert que de mesh.
        static void MatchImport(string pcvr, string quest, bool noRigOnOriginal)
        {
            var src = (ModelImporter)AssetImporter.GetAtPath(pcvr);
            var dst = (ModelImporter)AssetImporter.GetAtPath(quest);
            if (dst == null) throw new Exception("modèle Quest absent : " + quest);
            if (noRigOnOriginal && src.animationType != ModelImporterAnimationType.None)
            {
                src.animationType = ModelImporterAnimationType.None;
                src.importAnimation = false;
                src.SaveAndReimport();
            }
            dst.globalScale = src.globalScale;
            dst.useFileScale = src.useFileScale;
            dst.materialImportMode = src.materialImportMode;
            dst.materialLocation = src.materialLocation;
            dst.importBlendShapes = src.importBlendShapes;
            dst.isReadable = src.isReadable;
            dst.addCollider = src.addCollider;
            dst.meshCompression = src.meshCompression;
            dst.importCameras = false;
            dst.importLights = false;
            dst.importAnimation = false;
            dst.animationType = noRigOnOriginal ? ModelImporterAnimationType.None : ModelImporterAnimationType.Generic;
            dst.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            dst.SaveAndReimport();
        }

        static void BuildBomb()
        {
            var questMesh = AssetDatabase.LoadAllAssetsAtPath(BombQuestFbx).OfType<Mesh>().Single();
            var game = PrefabUtility.LoadPrefabContents(BombPrefab);
            var gameRenderer = game.GetComponentInChildren<MeshRenderer>();
            var materials = gameRenderer.sharedMaterials;

            var pcvr = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BombFbx));
            pcvr.GetComponentInChildren<MeshRenderer>().sharedMaterials = materials;
            SaveVariant(pcvr, BombPCVR);

            var quest = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BombPCVR));
            quest.GetComponentInChildren<MeshFilter>().sharedMesh = questMesh;
            quest.GetComponentInChildren<MeshRenderer>().sharedMaterials = materials.Take(questMesh.subMeshCount).ToArray();
            SaveVariant(quest, BombQuest);

            // Bombe de jeu (pool) : visuel Quest par défaut, variante de la plateforme appliquée au runtime.
            game.GetComponentInChildren<MeshFilter>().sharedMesh = questMesh;
            gameRenderer.sharedMaterials = materials.Take(questMesh.subMeshCount).ToArray();
            if (!game.TryGetComponent(out PlatformVariant variant)) variant = game.AddComponent<PlatformVariant>();
            variant.key = AssetLoader.BombKey;
            PrefabUtility.SaveAsPrefabAsset(game, BombPrefab);
            PrefabUtility.UnloadPrefabContents(game);
            Debug.Log($"[QuestReadySetup] Bombe : {Triangles(MeshOf(BombPCVR))} -> {Triangles(questMesh)} triangles");
        }

        static Mesh BuildAvatar()
        {
            var pcvrModel = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarFbx);
            var pcvrSkin = pcvrModel.GetComponentInChildren<SkinnedMeshRenderer>();
            var questSkin = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarQuestFbx).GetComponentInChildren<SkinnedMeshRenderer>();
            CheckSameSkeleton(pcvrSkin, questSkin);
            var questMesh = MergeSubmeshes(questSkin.sharedMesh, AvatarQuestMesh);
            var material = AssetDatabase.LoadAssetAtPath<Material>(AvatarMaterial);

            // Source de mesh seulement : l'Animator du modèle est coupé et sans squelette humanoïde.
            var pcvr = (GameObject)PrefabUtility.InstantiatePrefab(pcvrModel);
            foreach (var animator in pcvr.GetComponentsInChildren<Animator>(true))
            {
                animator.avatar = null;
                animator.enabled = false;
            }
            var skin = pcvr.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.sharedMaterials = Enumerable.Repeat(material, skin.sharedMesh.subMeshCount).ToArray();
            SaveVariant(pcvr, AvatarPCVR);

            var quest = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPCVR));
            skin = quest.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.sharedMesh = questMesh;
            skin.sharedMaterials = new[] { material };
            SaveVariant(quest, AvatarQuest);
            Debug.Log($"[QuestReadySetup] Avatar : {Triangles(pcvrSkin.sharedMesh)} -> {Triangles(questMesh)} triangles, " +
                      $"sous-meshes {pcvrSkin.sharedMesh.subMeshCount} -> {questMesh.subMeshCount}, {pcvrSkin.bones.Length} os");
            return questMesh;
        }

        // Le mesh Quest remplace celui de la scène sous le même rig : mêmes os, même ordre, mêmes bindposes.
        static void CheckSameSkeleton(SkinnedMeshRenderer pcvr, SkinnedMeshRenderer quest)
        {
            if (!pcvr.bones.Select(b => b.name).SequenceEqual(quest.bones.Select(b => b.name)))
                throw new Exception("os de l'avatar Quest différents de l'original");
            var a = pcvr.sharedMesh.bindposes;
            var b = quest.sharedMesh.bindposes;
            if (a.Length != b.Length) throw new Exception("nombre de bindposes différent");
            float delta = 0;
            for (int i = 0; i < a.Length; i++)
                for (int j = 0; j < 16; j++) delta = Mathf.Max(delta, Mathf.Abs(a[i][j] - b[i][j]));
            if (delta > 1e-3f) throw new Exception("bindposes différentes, écart " + delta);
            Debug.Log($"[QuestReadySetup] Squelette Quest identique : {a.Length} os, écart max des bindposes {delta:E1}");
        }

        // Les sous-meshes de l'avatar portent le même matériau : un seul sous-mesh, un seul draw call.
        static Mesh MergeSubmeshes(Mesh source, string path)
        {
            var mesh = Object.Instantiate(source);
            mesh.name = Path.GetFileNameWithoutExtension(path);
            var triangles = Enumerable.Range(0, source.subMeshCount).SelectMany(i => source.GetTriangles(i)).ToArray();
            mesh.subMeshCount = 1;
            mesh.SetTriangles(triangles, 0);
            var serialized = new SerializedObject(mesh);
            serialized.FindProperty("m_IsReadable").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static void BuildDojo()
        {
            var scene = EditorSceneManager.OpenScene(EnvironmentScene, OpenSceneMode.Single);
            var slot = scene.GetRootGameObjects().Single(g => g.name == "Dojo");
            if (slot.transform.childCount > 0)
            {
                // Base PCVR : le dojo de la scène (deux instances du modèle, objets retirés compris).
                Directory.CreateDirectory(Path.GetDirectoryName(DojoPCVR));
                var saved = PrefabUtility.SaveAsPrefabAsset(slot, DojoPCVR);
                var contents = PrefabUtility.LoadPrefabContents(DojoPCVR);
                contents.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                contents.transform.localScale = Vector3.one;
                PrefabUtility.SaveAsPrefabAsset(contents, DojoPCVR);
                PrefabUtility.UnloadPrefabContents(contents);
                if (saved == null) throw new Exception("Dojo_PCVR non créé");
                while (slot.transform.childCount > 0) Object.DestroyImmediate(slot.transform.GetChild(0).gameObject);
            }
            if (!slot.TryGetComponent(out PlatformVariant variant)) variant = slot.AddComponent<PlatformVariant>();
            variant.key = AssetLoader.DojoKey;
            variant.instantiate = true;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            var all = AssetDatabase.LoadAllAssetsAtPath(DojoQuestFbx);
            var meshes = all.OfType<Mesh>().ToDictionary(m => m.name);
            var materials = all.OfType<Material>().ToDictionary(m => m.name);
            var quest = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DojoPCVR));
            long before = 0, after = 0;
            int slotsBefore = 0, slotsAfter = 0;
            foreach (var filter in quest.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!meshes.TryGetValue(filter.sharedMesh.name, out var mesh))
                    throw new Exception("mesh Quest introuvable pour " + filter.sharedMesh.name);
                var renderer = filter.GetComponent<MeshRenderer>();
                before += Triangles(filter.sharedMesh);
                slotsBefore += renderer.sharedMaterials.Length;
                filter.sharedMesh = mesh;
                // Coque d'outline retirée sur Quest : un matériau de moins (cours 1, d28).
                var kept = renderer.sharedMaterials.Take(mesh.subMeshCount).Where(m => !IsOutline(m))
                    .Select(m => materials.TryGetValue(m.name, out var q) ? q : throw new Exception("matériau Quest introuvable : " + m.name))
                    .ToArray();
                renderer.sharedMaterials = kept;
                after += Triangles(mesh, kept.Length);
                slotsAfter += kept.Length;
            }
            SaveVariant(quest, DojoQuest);
            Debug.Log($"[QuestReadySetup] Dojo : {before} -> {after} triangles dessinés, emplacements de matériau {slotsBefore} -> {slotsAfter}");
        }

        static bool IsOutline(Material m) => m.name.Contains("Outline");

        static void WireScenes(Mesh avatarMesh)
        {
            var scene = EditorSceneManager.OpenScene(InteractionScene, OpenSceneMode.Single);
            foreach (var (name, copyMaterials) in new[] { ("PlayerAvatar", true), ("GhostAvatar", false) })
            {
                var root = scene.GetRootGameObjects().Single(g => g.name == name);
                var skin = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(s => s.name == "Armature_Mesh");
                skin.sharedMesh = avatarMesh;
                skin.sharedMaterials = new[] { skin.sharedMaterials[0] };
                if (!root.TryGetComponent(out PlatformVariant variant)) variant = root.AddComponent<PlatformVariant>();
                variant.key = AssetLoader.AvatarKey;
                variant.copyMaterials = copyMaterials;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // Sabres : visuel Quest par défaut ; KatanaVariantApplier applique la variante de la plateforme.
            var katana = AssetDatabase.LoadAssetAtPath<GameObject>(KatanaQuest);
            var mesh = katana.GetComponentInChildren<MeshFilter>().sharedMesh;
            var katanaMaterials = katana.GetComponentInChildren<MeshRenderer>().sharedMaterials;
            foreach (var path in Sabers)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                foreach (var slicer in root.GetComponentsInChildren<KatanaSlicer>(true))
                {
                    slicer.GetComponent<MeshFilter>().sharedMesh = mesh;
                    slicer.GetComponent<MeshRenderer>().sharedMaterials = katanaMaterials;
                    if (slicer.TryGetComponent(out MeshCollider collider)) collider.sharedMesh = mesh;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
            }

            // Repli d'AssetLoader : variante Quest, embarquée dans les deux builds.
            scene = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            var loader = Object.FindFirstObjectByType<AssetLoader>();
            loader.katanaFallback = katana;
            loader.dojoFallback = AssetDatabase.LoadAssetAtPath<GameObject>(DojoQuest);
            EditorUtility.SetDirty(loader);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static void SaveVariant(GameObject instance, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (PrefabUtility.SaveAsPrefabAsset(instance, path) == null) throw new Exception("prefab non créé : " + path);
            Object.DestroyImmediate(instance);
        }

        static Mesh MeshOf(string prefab) => AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponentInChildren<MeshFilter>().sharedMesh;

        static long Triangles(Mesh mesh) => Triangles(mesh, mesh.subMeshCount);

        static long Triangles(Mesh mesh, int submeshes)
        {
            long n = 0;
            for (int i = 0; i < Mathf.Min(submeshes, mesh.subMeshCount); i++) n += mesh.GetIndexCount(i) / 3;
            return n;
        }
    }
}
