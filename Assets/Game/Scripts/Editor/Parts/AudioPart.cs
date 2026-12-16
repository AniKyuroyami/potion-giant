using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 450. Renders the placeholder sound files (once; a file that already exists is left alone, so real audio can
    /// simply replace it) and builds Systems/Audio with its voices and loop sources.
    /// </summary>
    public class AudioPart : IScenePart
    {
        public int Order { get { return 450; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        const string WindPath = "Assets/EzTornado/Audio/windloop.wav";
        const int VoiceCount = 12;

        public void Build(SceneContext ctx)
        {
            SceneContext.EnsureFolder(SceneContext.AudioDir);
            Array sfxValues = Enum.GetValues(typeof(Sfx));
            Array loopValues = Enum.GetValues(typeof(LoopSfx));

            foreach (Sfx s in sfxValues) WriteIfMissing(SfxPath(s), () => AudioRecipes.Render(s));
            var wind = AssetDatabase.LoadAssetAtPath<AudioClip>(WindPath);
            foreach (LoopSfx l in loopValues)
                if (!(UsesWind(l) && wind != null)) WriteIfMissing(LoopPath(l), () => AudioRecipes.RenderLoop(l));

            GameObject root = ctx.Create("Audio", ctx.systems);
            var m = root.AddComponent<AudioManager>();

            m.sfxClips = new AudioClip[sfxValues.Length];
            m.sfxGain = new float[sfxValues.Length];
            m.sfxPitchJitter = new float[sfxValues.Length];
            foreach (Sfx s in sfxValues)
            {
                int i = (int)s;
                m.sfxClips[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(SfxPath(s));
                m.sfxGain[i] = Gain(s);
                m.sfxPitchJitter[i] = IsMusical(s) ? 0f : 0.05f;
            }

            m.loopClips = new AudioClip[loopValues.Length];
            m.loopGain = new float[loopValues.Length];
            m.loopPitch = new float[loopValues.Length];
            m.loopSources = new AudioSource[loopValues.Length];
            Transform loops = ctx.Group(root.transform, "Loops");
            foreach (LoopSfx l in loopValues)
            {
                int i = (int)l;
                bool useWind = UsesWind(l) && wind != null;
                m.loopClips[i] = useWind ? wind : AssetDatabase.LoadAssetAtPath<AudioClip>(LoopPath(l));
                m.loopGain[i] = l == LoopSfx.Wind ? 0.35f : l == LoopSfx.Tornado ? 0.95f : l == LoopSfx.Blizzard ? 0.7f : 0.6f;
                m.loopPitch[i] = !useWind ? 1f : l == LoopSfx.Wind ? 0.72f : l == LoopSfx.Blizzard ? 0.88f : 1f;
                AudioSource src = Source(ctx, "Loop " + l, loops);
                src.loop = true;
                src.clip = m.loopClips[i];
                m.loopSources[i] = src;
            }

            m.voices = new AudioSource[VoiceCount];
            Transform voices = ctx.Group(root.transform, "Voices");
            for (int i = 0; i < VoiceCount; i++) m.voices[i] = Source(ctx, "Voice " + (i + 1).ToString("00"), voices);

            AudioSource ambience = Source(ctx, "Ambience", root.transform);
            ambience.loop = true;
            ambience.pitch = 0.6f;
            ambience.clip = wind != null ? wind : m.loopClips[(int)LoopSfx.Wind];
            m.ambienceSource = ambience;
            m.menuAmbience = !ctx.IsGame;
        }

        static AudioSource Source(SceneContext ctx, string name, Transform parent)
        {
            var s = ctx.Create(name, parent).AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            return s;
        }

        static string SfxPath(Sfx s) { return SceneContext.AudioDir + "/sfx_" + s + ".wav"; }
        static string LoopPath(LoopSfx l) { return SceneContext.AudioDir + "/loop_" + l + ".wav"; }
        static bool UsesWind(LoopSfx l) { return l == LoopSfx.Wind || l == LoopSfx.Blizzard || l == LoopSfx.Tornado; }

        static bool IsMusical(Sfx s)
        {
            return s == Sfx.Coin || s == Sfx.Bank || s == Sfx.LevelUp || s == Sfx.Countdown || s == Sfx.Warning || s == Sfx.Revive || s == Sfx.Death;
        }

        static float Gain(Sfx s)
        {
            switch (s)
            {
                case Sfx.UiHover: return 0.3f;
                case Sfx.UiClick: return 0.5f;
                case Sfx.Coin: return 0.55f;
                case Sfx.Countdown: return 0.5f;
                case Sfx.Warning: return 0.6f;
                case Sfx.Hurt: return 0.8f;
                case Sfx.Thunder: case Sfx.MeteorImpact: case Sfx.Collapse: case Sfx.PotionSmash: return 1f;
                default: return 0.8f;
            }
        }

        static void WriteIfMissing(string assetPath, Func<float[]> render)
        {
            if (File.Exists(assetPath)) return;
            File.WriteAllBytes(assetPath, AudioSynth.ToWav16(render()));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null) return;
            importer.forceToMono = true;
            importer.loadInBackground = false;
            importer.SaveAndReimport();
        }
    }
}
