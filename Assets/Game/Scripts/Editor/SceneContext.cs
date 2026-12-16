using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PotionGiant.EditorTools
{
    public enum SceneKind { Game, MainMenu }

    /// <summary>
    /// One slice of a scene build. Every class implementing this is found automatically (TypeCache) and run by
    /// SceneBuilder in ascending Order. Parts must be idempotent with respect to ASSETS (load-or-create), and may assume
    /// the scene is freshly created. Fixed orders:
    /// 100 Environment, 150 Lighting, 200 Player, 250 Giant + game flow, 300-330 Disasters, 350 Weather,
    /// 400 Progression, 450 Audio, 500 HUD, 550 Menus and overlays, 900 final wiring.
    /// </summary>
    public interface IScenePart
    {
        int Order { get; }
        bool AppliesTo(SceneKind kind);
        void Build(SceneContext ctx);
    }

    /// <summary>Shared state and helpers handed to every scene part.</summary>
    public class SceneContext
    {
        public const string Root = "Assets/Game";
        public const string ScenesDir = "Assets/Game/Scenes";
        public const string PrefabsDir = "Assets/Game/Prefabs";
        public const string MaterialsDir = "Assets/Game/Materials";
        public const string DataDir = "Assets/Game/ScriptableObjects";
        public const string TexturesDir = "Assets/Game/Textures";
        public const string AudioDir = "Assets/Game/Audio";
        public const string MapMaterialsDir = "Assets/Map/Materials";

        public SceneKind kind;
        public Scene scene;

        // Root groups of the scene hierarchy (always present).
        public Transform environment, actors, systems, ui, lighting;

        // Filled in by parts as they run; later parts may read them (null until then, and null in the menu where noted).
        public GameObject island;         // the instantiated map, child of Environment (EnvironmentPart)
        public Light sun;                 // LightingPart
        public GameObject player;         // PlayerPart (Game scene only)
        public Camera mainCamera;         // PlayerPart in Game, MenuPart's orbit camera in MainMenu
        public GameObject giant;          // GiantPart: root of the giant (body, arm, bottle)
        public Canvas canvas;             // the main screen-space canvas under UI (created by SceneBuilder before parts run)
        /// <summary>Created by SceneBuilder before parts run; parts fill in potions / weather. Unity can unload an asset that
        /// nothing in the scene uses yet while a part imports other assets, so it is fetched again when that happened.</summary>
        public GameDatabase database
        {
            get { if (loadedDatabase == null) loadedDatabase = LoadOrCreate<GameDatabase>(SceneBuilder.DatabasePath); return loadedDatabase; }
            set { loadedDatabase = value; }
        }
        GameDatabase loadedDatabase;

        public bool IsGame { get { return kind == SceneKind.Game; } }

        /// <summary>Find or create an empty child used as a folder in the Hierarchy.</summary>
        public Transform Group(Transform parent, string name)
        {
            Transform t = parent.Find(name);
            if (t != null) return t;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        /// <summary>New GameObject under a parent, identity local transform.</summary>
        public GameObject Create(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        /// <summary>First component of type T anywhere in the scene being built (inactive included), or null.</summary>
        public T Find<T>() where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        // ------------------------------------------------ assets ------------------------------------------------

        public static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(assetFolder));
        }

        /// <summary>Loads the ScriptableObject at path, creating it (and its folders) if it does not exist yet.</summary>
        public static T LoadOrCreate<T>(string assetPath) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null) return asset;
            EnsureFolder(Path.GetDirectoryName(assetPath).Replace('\\', '/'));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, assetPath);
            return asset;
        }

        public enum MatKind { Lit, Unlit, Particle }

        /// <summary>
        /// Loads or creates Assets/Game/Materials/{name}.mat (URP) and applies the given look every time, so re-running
        /// the builder updates it. emission = black means no emission.
        /// </summary>
        public static Material Mat(string name, Color color, MatKind matKind = MatKind.Lit, bool transparent = false,
            float smoothness = 0.2f, Color emission = default(Color), bool additive = false, bool doubleSided = false)
        {
            EnsureFolder(MaterialsDir);
            string path = MaterialsDir + "/" + name + ".mat";
            string shaderName = matKind == MatKind.Lit ? "Universal Render Pipeline/Lit"
                : matKind == MatKind.Unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Particles/Unlit";
            Shader shader = Shader.Find(shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;

            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (transparent || additive)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", additive ? 2f : 0f);
                mat.SetFloat("_SrcBlend", (float)(additive ? BlendMode.SrcAlpha : BlendMode.SrcAlpha));
                mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = -1;
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            if (matKind == MatKind.Lit)
            {
                bool emissive = emission.maxColorComponent > 0.001f;
                mat.SetColor("_EmissionColor", emissive ? emission : Color.black);
                if (emissive) mat.EnableKeyword("_EMISSION"); else mat.DisableKeyword("_EMISSION");
                mat.globalIlluminationFlags = emissive ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Saves a scene object as Assets/Game/Prefabs/{name}.prefab and keeps the scene object connected to it.</summary>
        public static GameObject SavePrefabConnected(GameObject sceneObject, string name)
        {
            EnsureFolder(PrefabsDir);
            return PrefabUtility.SaveAsPrefabAssetAndConnect(sceneObject, PrefabsDir + "/" + name + ".prefab", InteractionMode.AutomatedAction);
        }

        /// <summary>Saves a temporary object as a prefab asset and destroys the temporary. Returns the prefab asset.</summary>
        public static GameObject SavePrefabAsset(GameObject temp, string name)
        {
            EnsureFolder(PrefabsDir);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, PrefabsDir + "/" + name + ".prefab");
            Object.DestroyImmediate(temp);
            return prefab;
        }

        /// <summary>Layer index by name, creating the layer in the first free user slot if needed.</summary>
        public static int Layer(string name)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            for (int i = 6; i < layers.arraySize; i++)
            {
                SerializedProperty sp = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(sp.stringValue))
                {
                    sp.stringValue = name;
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                    return i;
                }
            }
            Debug.LogError("[PG] No free layer slot for " + name);
            return 0;
        }
    }

    /// <summary>Layer names used by the game (created on demand by SceneContext.Layer).</summary>
    public static class GameLayers
    {
        public const string Terrain = "Terrain";       // island terrain mesh
        public const string Structure = "Structure";   // houses, ruins, towers, shelters, boardwalks, boulders, trunks: solid things
        public const string Player = "Player";
        public const string Water = "Water";           // built-in layer 4: sea, flood, ice colliders
        public const string Debris = "Debris";         // falling pieces, rolling boulders
    }
}
