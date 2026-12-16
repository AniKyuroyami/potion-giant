using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Tools > Potion Giant > Build Scenes. Rebuilds MainMenu.unity and Game.unity from the island FBX and saves them,
    /// so everything in the game exists as real Hierarchy objects, prefabs and assets. Safe to re-run after map changes.
    /// The actual content comes from IScenePart classes in Editor/Parts, run in Order.
    /// </summary>
    public static class SceneBuilder
    {
        public const string GameScenePath = SceneContext.ScenesDir + "/Game.unity";
        public const string MenuScenePath = SceneContext.ScenesDir + "/MainMenu.unity";
        public const string DatabasePath = SceneContext.DataDir + "/GameDatabase.asset";

        [MenuItem("Tools/Potion Giant/Build Scenes", priority = 0)]
        public static void BuildScenesMenu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[PG] Stop Play mode before building scenes."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log("[PG] " + BuildAll());
            EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Tools/Potion Giant/Open Main Menu Scene", priority = 20)]
        public static void OpenMenu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(MenuScenePath); }

        [MenuItem("Tools/Potion Giant/Open Game Scene", priority = 21)]
        public static void OpenGame() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(GameScenePath); }

        /// <summary>Builds both scenes without any dialog (used by the menu item and by automation). Returns a report.</summary>
        public static string BuildAll()
        {
            if (EditorApplication.isPlaying) return "ERROR: in play mode";
            var sw = Stopwatch.StartNew();
            var report = new StringBuilder();
            SaveDirtyScenesWithPaths();
            SceneContext.EnsureFolder(SceneContext.ScenesDir);
            SceneContext.EnsureFolder(SceneContext.PrefabsDir);
            SceneContext.EnsureFolder(SceneContext.MaterialsDir);
            SceneContext.EnsureFolder(SceneContext.DataDir);
            SceneContext.EnsureFolder(SceneContext.TexturesDir);
            SceneContext.EnsureFolder(SceneContext.AudioDir);
            ApplyProjectSettings();

            report.AppendLine(BuildScene(SceneKind.Game, GameScenePath));
            report.AppendLine(BuildScene(SceneKind.MainMenu, MenuScenePath));

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MenuScenePath, true),
                new EditorBuildSettingsScene(GameScenePath, true),
            };
            AssetDatabase.SaveAssets();
            report.AppendLine("Build Settings: MainMenu (0), Game (1). Total " + sw.Elapsed.TotalSeconds.ToString("F1") + " s");
            return report.ToString();
        }

        public static string BuildGameOnly() { ApplyProjectSettings(); string r = BuildScene(SceneKind.Game, GameScenePath); AssetDatabase.SaveAssets(); return r; }
        public static string BuildMenuOnly() { ApplyProjectSettings(); string r = BuildScene(SceneKind.MainMenu, MenuScenePath); AssetDatabase.SaveAssets(); return r; }

        static void SaveDirtyScenesWithPaths()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.isDirty && !string.IsNullOrEmpty(s.path)) EditorSceneManager.SaveScene(s);
            }
        }

        static void ApplyProjectSettings()
        {
            SceneContext.EnsureFolder(SceneContext.ScenesDir);
            SceneContext.EnsureFolder(SceneContext.PrefabsDir);
            SceneContext.EnsureFolder(SceneContext.MaterialsDir);
            SceneContext.EnsureFolder(SceneContext.DataDir);
            SceneContext.EnsureFolder(SceneContext.TexturesDir);
            SceneContext.EnsureFolder(SceneContext.AudioDir);
            PlayerSettings.runInBackground = true;
            PlayerSettings.productName = "Potion Giant";
            SceneContext.Layer(GameLayers.Terrain);
            SceneContext.Layer(GameLayers.Structure);
            SceneContext.Layer(GameLayers.Player);
            SceneContext.Layer(GameLayers.Debris);
        }

        static string BuildScene(SceneKind kind, string path)
        {
            var sw = Stopwatch.StartNew();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ctx = new SceneContext { kind = kind, scene = scene };
            ctx.environment = new GameObject("Environment").transform;
            ctx.actors = new GameObject("Actors").transform;
            ctx.systems = new GameObject("Systems").transform;
            ctx.ui = new GameObject("UI").transform;
            ctx.lighting = new GameObject("Lighting").transform;
            ctx.canvas = UiKit.Canvas("Canvas", ctx.ui, 0);
            UiKit.EventSystem(ctx.ui);
            ctx.database = SceneContext.LoadOrCreate<GameDatabase>(DatabasePath);

            var log = new StringBuilder();
            log.Append(kind).Append(": ");
            int failed = 0;
            foreach (IScenePart part in DiscoverParts())
            {
                if (!part.AppliesTo(kind)) continue;
                try
                {
                    part.Build(ctx);
                    log.Append(part.GetType().Name).Append(' ');
                }
                catch (Exception e)
                {
                    failed++;
                    log.Append("[FAILED ").Append(part.GetType().Name).Append("] ");
                    Debug.LogError("[PG] Scene part " + part.GetType().Name + " failed for " + kind + ": " + e);
                }
            }
            // A part may have imported assets after the manager was wired, which drops its loaded copy of the database.
            var manager = ctx.systems.GetComponentInChildren<GameManager>(true);
            if (manager != null) manager.database = ctx.database;
            EditorUtility.SetDirty(ctx.database);
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, path);
            log.Append("-> ").Append(saved ? path : "SAVE FAILED").Append(" (").Append(sw.Elapsed.TotalSeconds.ToString("F1")).Append(" s");
            log.Append(failed > 0 ? ", " + failed + " PART(S) FAILED)" : ")");
            return log.ToString();
        }

        public static List<IScenePart> DiscoverParts()
        {
            var parts = new List<IScenePart>();
            foreach (Type t in TypeCache.GetTypesDerivedFrom<IScenePart>())
            {
                if (t.IsAbstract || t.IsInterface) continue;
                parts.Add((IScenePart)Activator.CreateInstance(t));
            }
            return parts.OrderBy(p => p.Order).ThenBy(p => p.GetType().Name).ToList();
        }
    }
}
