using System;
using static PotionGiant.AudioSynth;

namespace PotionGiant
{
    /// <summary>
    /// How every placeholder sound in the game is built: one recipe per Sfx and one per generated loop, written with
    /// the AudioSynth toolkit (layered oscillators, filtered noise, envelopes, a little room tail). The editor's
    /// AudioPart renders each recipe once into Assets/Game/Audio/{name}.wav. Seeds are fixed, so the result is the
    /// same on every machine. Bump Version after changing a recipe: untouched placeholder files are then re-rendered
    /// on the next scene build (files someone replaced with real audio are left alone).
    /// </summary>
    public static class AudioRecipes
    {
        public const int Version = 1;

        const SynthWave Sine = SynthWave.Sine, Tri = SynthWave.Triangle, Saw = SynthWave.Saw, Square = SynthWave.Square;
        const SynthFilter LP = SynthFilter.LowPass, BP = SynthFilter.BandPass, HP = SynthFilter.HighPass;
        const SynthCurve Lin = SynthCurve.Linear, Smooth = SynthCurve.Smooth, Exp = SynthCurve.Exponential;

        const float LoopLength = 4f;        // seconds
        const float LoopCrossfade = 0.4f;   // extra take cross-faded into the head of a loop

        /// <summary>Renders a one-shot effect: mono samples at AudioSynth.Rate, already levelled and faded.</summary>
        public static float[] Render(Sfx sfx)
        {
            var rng = new SynthRng(7001 + (int)sfx * 131);
            switch (sfx)
            {
                case Sfx.UiClick: return UiClick(rng);
                case Sfx.UiHover: return UiHover();
                case Sfx.Coin: return Coin();
                case Sfx.Bank: return Bank(rng);
                case Sfx.LevelUp: return LevelUp();
                case Sfx.Hurt: return Hurt(rng);
                case Sfx.Death: return Death(rng);
                case Sfx.Revive: return Revive(rng);
                case Sfx.Countdown: return Countdown();
                case Sfx.Warning: return Warning();
                case Sfx.PotionRaise: return PotionRaise(rng);
                case Sfx.PotionThrow: return PotionThrow(rng);
                case Sfx.PotionSmash: return PotionSmash(rng);
                case Sfx.Thunder: return Thunder(rng);
                case Sfx.StrikeWarn: return StrikeWarn(rng);
                case Sfx.Collapse: return Collapse(rng);
                case Sfx.Fissure: return Fissure(rng);
                case Sfx.BoulderRoll: return BoulderRoll(rng);
                case Sfx.IceCrack: return IceCrack(rng);
                case Sfx.Splash: return Splash(rng);
                case Sfx.Ignite: return Ignite(rng);
                case Sfx.Steam: return Steam(rng);
                case Sfx.Taunt: return Taunt(rng);
                case Sfx.MeteorWhistle: return MeteorWhistle(rng);
                case Sfx.MeteorImpact: return MeteorImpact(rng);
                case Sfx.TornadoFling: return TornadoFling(rng);
                default: return Countdown();   // a value added to the enum later still makes a sound until it gets a recipe
            }
        }

        /// <summary>
        /// Renders a seamless loop (the last sample runs into the first). Wind, Blizzard and Tornado normally use the
        /// supplied wind recording; the wind recipe here is only the stand-in when that asset is missing.
        /// </summary>
        public static float[] RenderLoop(LoopSfx loop)
        {
            var rng = new SynthRng(9001 + (int)loop * 257);
            switch (loop)
            {
                case LoopSfx.Rain: return RainLoop(rng);
                case LoopSfx.Fire: return FireLoop(rng);
                case LoopSfx.Flood: return FloodLoop(rng);
                case LoopSfx.Quake: return QuakeLoop(rng);
                case LoopSfx.Acid: return AcidLoop(rng);
                default: return WindLoop(rng);
            }
        }

        // ================================================= shared voices =================================================

        /// <summary>A small bell: a sine with two quieter, faster-dying partials on top.</summary>
        static void Ping(float[] b, float start, float freq, float amp, float decay, float bright = 0.3f)
        {
            Tone(b, start, decay * 7f, Sine, freq, freq, amp, 0.002f, decay, 0.02f);
            Tone(b, start, decay * 5f, Sine, freq * 2f, freq * 2f, amp * bright, 0.002f, decay * 0.6f, 0.02f);
            Tone(b, start, decay * 3f, Sine, freq * 3.01f, freq * 3.01f, amp * bright * 0.5f, 0.001f, decay * 0.35f, 0.01f);
        }

        /// <summary>A bed of filtered noise that loops without a seam, levelled to full scale.</summary>
        static float[] NoiseBed(SynthRng rng, bool pink, SynthFilter mode, float cutoff, float q, int loopSamples)
        {
            int total = loopSamples + Samples(LoopCrossfade);
            float[] take = pink ? PinkNoise(total, rng) : Noise(total, rng);
            Filter(take, mode, cutoff, cutoff, q);
            float[] loop = Seamless(take, loopSamples);
            Normalize(loop, 1f);
            return loop;
        }

        // ================================================= interface =================================================

        static float[] UiClick(SynthRng rng)
        {
            float[] b = Silence(0.08f);
            Tone(b, 0f, 0.07f, Sine, 1900f, 1500f, 0.8f, 0.0005f, 0.011f, 0.01f);
            Tone(b, 0f, 0.04f, Tri, 3800f, 3100f, 0.22f, 0.0005f, 0.005f, 0.005f);
            Burst(b, 0f, 0.012f, rng, HP, 4000f, 4000f, 0.7f, 0.3f, 0.0002f, 0.003f);
            Fade(b, 0.0003f, 0.01f);
            Normalize(b, 0.85f);
            return b;
        }

        static float[] UiHover()
        {
            float[] b = Silence(0.06f);
            Tone(b, 0f, 0.05f, Sine, 2500f, 2900f, 0.7f, 0.002f, 0.012f, 0.01f);
            Tone(b, 0f, 0.03f, Sine, 5000f, 5800f, 0.12f, 0.002f, 0.006f, 0.005f);
            Fade(b, 0.001f, 0.01f);
            Normalize(b, 0.6f);
            return b;
        }

        /// <summary>Two rising pings (B5 then E6).</summary>
        static float[] Coin()
        {
            float[] b = Silence(0.75f);
            Ping(b, 0f, Note(14f), 0.8f, 0.045f, 0.35f);
            Ping(b, 0.075f, Note(19f), 1f, 0.15f, 0.4f);
            Tone(b, 0.075f, 0.3f, Square, Note(19f), Note(19f), 0.06f, 0.001f, 0.05f, 0.02f);
            Reverb(b, 0.18f, 0.5f, 0.3f);
            Fade(b, 0.0005f, 0.08f);
            Normalize(b, 0.85f);
            return b;
        }

        /// <summary>Cash arpeggio (C6 E6 G6 C7) into a bright "cha-ching" with a coin rattle.</summary>
        static float[] Bank(SynthRng rng)
        {
            float[] b = Silence(1.3f);
            float[] notes = { 15f, 19f, 22f, 27f };
            for (int i = 0; i < notes.Length; i++)
                Ping(b, i * 0.065f, Note(notes[i]), 0.7f + 0.1f * i, 0.07f + 0.02f * i, 0.35f);
            const float ching = 0.29f;
            Ping(b, ching, Note(31f), 0.8f, 0.22f, 0.45f);            // E7
            Ping(b, ching + 0.012f, Note(34f), 0.6f, 0.2f, 0.4f);     // G7
            Ping(b, ching + 0.02f, Note(39f), 0.35f, 0.16f, 0.3f);    // C8
            for (int i = 0; i < 7; i++)
            {
                float f = rng.LogRange(5500f, 9000f);
                Burst(b, ching + rng.Range(0f, 0.22f), 0.008f, rng, BP, f, f, 3f, rng.Range(0.15f, 0.35f), 0.0003f, 0.0025f);
            }
            Reverb(b, 0.22f, 0.7f, 0.3f);
            Fade(b, 0.0005f, 0.15f);
            Normalize(b, 0.88f);
            return b;
        }

        /// <summary>Fanfare: G4 C5 E5 G5 run on a brassy voice, then a held C major chord with sparkles on top.</summary>
        static float[] LevelUp()
        {
            float[] b = Silence(1.9f);
            float[] brass = Silence(1.9f);
            float[] run = { -2f, 3f, 7f, 10f };
            for (int i = 0; i < run.Length; i++)
            {
                float f = Note(run[i]);
                Tone(brass, i * 0.11f, 0.13f, Saw, f, f, 0.5f, 0.008f, 0f, 0.03f);
                Tone(brass, i * 0.11f, 0.13f, Square, f * 0.5f, f * 0.5f, 0.18f, 0.008f, 0f, 0.03f);
            }
            float[] chord = { 3f, 7f, 10f, 15f };
            for (int i = 0; i < chord.Length; i++)
            {
                float f = Note(chord[i]);
                Tone(brass, 0.44f, 0.95f, Saw, f, f, 0.34f, 0.012f, 0.45f, 0.25f, 5.5f, 0.004f);
                Tone(brass, 0.44f, 0.95f, Tri, f * 2f, f * 2f, 0.1f, 0.012f, 0.3f, 0.2f);
            }
            FilterCurve(brass, LP, Curve(brass.Length, Exp, 0f, 1800f, 0.44f, 2400f, 0.6f, 4200f, 1.4f, 1500f), 0.8f);
            Mix(b, brass);
            float[] sparkle = { 27f, 31f, 34f, 39f };
            for (int i = 0; i < sparkle.Length; i++) Ping(b, 0.46f + i * 0.07f, Note(sparkle[i]), 0.22f, 0.16f, 0.3f);
            Reverb(b, 0.28f, 0.9f, 0.35f);
            Fade(b, 0.001f, 0.3f);
            Normalize(b, 0.88f);
            return b;
        }

        static float[] Countdown()
        {
            float[] b = Silence(0.2f);
            Tone(b, 0f, 0.15f, Sine, 880f, 880f, 0.8f, 0.004f, 0f, 0.06f);
            Tone(b, 0f, 0.15f, Sine, 1760f, 1760f, 0.18f, 0.004f, 0.05f, 0.05f);
            Tone(b, 0f, 0.15f, Tri, 880f, 880f, 0.2f, 0.004f, 0.08f, 0.05f);
            Fade(b, 0.001f, 0.03f);
            Normalize(b, 0.75f);
            return b;
        }

        /// <summary>Two-tone alarm, twice: F#5 / C#5.</summary>
        static float[] Warning()
        {
            float[] b = Silence(0.9f);
            for (int i = 0; i < 4; i++)
            {
                float f = (i & 1) == 0 ? 740f : 554f;
                Tone(b, i * 0.19f, 0.18f, Square, f, f, 0.5f, 0.006f, 0f, 0.025f);
                Tone(b, i * 0.19f, 0.18f, Saw, f * 1.005f, f * 1.005f, 0.3f, 0.006f, 0f, 0.025f);
            }
            Filter(b, LP, 2600f, 2600f, 0.9f);
            Reverb(b, 0.12f, 0.35f, 0.4f);
            Fade(b, 0.001f, 0.08f);
            Normalize(b, 0.8f);
            return b;
        }

        // ================================================= player =================================================

        /// <summary>Low thud with a short burst of grit.</summary>
        static float[] Hurt(SynthRng rng)
        {
            float[] b = Silence(0.32f);
            Tone(b, 0f, 0.2f, Sine, 160f, 55f, 1f, 0.002f, 0.06f, 0.03f);
            Tone(b, 0f, 0.1f, Square, 230f, 110f, 0.16f, 0.001f, 0.03f, 0.02f);
            Burst(b, 0f, 0.1f, rng, BP, 800f, 380f, 1.1f, 0.7f, 0.001f, 0.028f);
            Burst(b, 0f, 0.02f, rng, HP, 2500f, 2500f, 0.7f, 0.2f, 0.0003f, 0.005f);
            Drive(b, 2f);
            Fade(b, 0.0005f, 0.04f);
            Normalize(b, 0.9f);
            return b;
        }

        /// <summary>The hit that kills, then a voice sliding down two and a half octaves as its top end closes.</summary>
        static float[] Death(SynthRng rng)
        {
            float[] b = Silence(2f);
            float[] voice = Silence(2f);
            Tone(voice, 0f, 1.35f, Saw, 392f, 62f, 0.5f, 0.01f, 0.75f, 0.25f, 6f, 0.012f);
            Tone(voice, 0f, 1.35f, Tri, 196f, 31f, 0.7f, 0.01f, 0.8f, 0.25f, 6f, 0.012f);
            Tone(voice, 0f, 1.35f, Square, 294f, 46.5f, 0.2f, 0.01f, 0.6f, 0.25f);
            FilterCurve(voice, LP, Curve(voice.Length, Exp, 0f, 3200f, 1.35f, 260f), 1.2f);
            Mix(b, voice);
            Tone(b, 0f, 0.3f, Sine, 95f, 38f, 0.9f, 0.002f, 0.1f, 0.05f);
            Burst(b, 0f, 0.08f, rng, BP, 600f, 300f, 1f, 0.5f, 0.001f, 0.025f);
            Reverb(b, 0.32f, 1.1f, 0.5f);
            Fade(b, 0.0005f, 0.4f);
            Normalize(b, 0.9f);
            return b;
        }

        /// <summary>Two octaves of rising breath into an A major sparkle.</summary>
        static float[] Revive(SynthRng rng)
        {
            float[] b = Silence(1.5f);
            float[] rise = Silence(0.7f);
            Tone(rise, 0f, 0.65f, Sine, 220f, 880f, 0.5f, 0.08f, 0f, 0.1f);
            Tone(rise, 0f, 0.65f, Tri, 330f, 1320f, 0.3f, 0.12f, 0f, 0.1f);
            float[] air = Noise(rise.Length, rng);
            Filter(air, BP, 1500f, 7000f, 2f);
            Normalize(air, 1f);
            Mul(air, Curve(air.Length, Smooth, 0f, 0f, 0.55f, 0.2f, 0.7f, 0f));
            Mix(rise, air);
            Mix(b, rise);
            float[] chord = { 12f, 16f, 19f, 24f };
            for (int i = 0; i < chord.Length; i++) Ping(b, 0.56f + i * 0.045f, Note(chord[i]), 0.5f, 0.2f, 0.35f);
            Reverb(b, 0.28f, 0.8f, 0.3f);
            Fade(b, 0.002f, 0.2f);
            Normalize(b, 0.85f);
            return b;
        }

        // ================================================= the giant and his potions =================================================

        /// <summary>Rising shimmer while the bottle goes up: a chord sliding up a twelfth, sparkles thickening towards the end.</summary>
        static float[] PotionRaise(SynthRng rng)
        {
            const float len = 1.3f;
            float[] b = Silence(len + 0.5f);
            float[] hum = Silence(len);
            Tone(hum, 0f, len, Sine, 330f, 990f, 0.3f, 0.6f, 0f, 0.12f);
            Tone(hum, 0f, len, Sine, 495f, 1485f, 0.22f, 0.7f, 0f, 0.12f);
            Tone(hum, 0f, len, Tri, 660f, 1980f, 0.14f, 0.8f, 0f, 0.12f);
            Tone(hum, 0f, len, Tri, 110f, 220f, 0.25f, 0.3f, 0f, 0.15f);
            Wobble(hum, 0.3f, 9f, 13f);
            Mix(b, hum);
            for (int i = 0; i < 18; i++)
            {
                float u = MathF.Sqrt(rng.Next01());
                float f = rng.LogRange(1800f, 3200f) * (1f + u);
                Ping(b, u * (len - 0.05f), f, rng.Range(0.1f, 0.25f) * (0.4f + 0.6f * u), rng.Range(0.03f, 0.07f), 0.25f);
            }
            Reverb(b, 0.25f, 0.6f, 0.3f);
            Fade(b, 0.01f, 0.25f);
            Normalize(b, 0.8f);
            return b;
        }

        /// <summary>Whoosh: a band of air that sweeps up and back down as the bottle leaves the hand.</summary>
        static float[] PotionThrow(SynthRng rng)
        {
            float[] b = Silence(0.8f);
            float[] air = Noise(b.Length, rng);
            FilterCurve(air, BP, Curve(air.Length, Exp, 0f, 320f, 0.3f, 2400f, 0.75f, 450f), 1.6f);
            Normalize(air, 1f);
            float[] body = PinkNoise(b.Length, rng);
            Filter(body, LP, 600f, 600f, 0.7f);
            Normalize(body, 1f);
            Mix(b, air, 0f, 0.9f);
            Mix(b, body, 0f, 0.4f);
            Tone(b, 0.02f, 0.6f, Sine, 520f, 170f, 0.12f, 0.2f, 0f, 0.3f);
            Mul(b, Curve(b.Length, Smooth, 0f, 0f, 0.28f, 1f, 0.75f, 0f));
            Fade(b, 0.005f, 0.05f);
            Normalize(b, 0.85f);
            return b;
        }

        /// <summary>Glass burst: a bright snap, ringing shards, the splat of the liquid and a fizz.</summary>
        static float[] PotionSmash(SynthRng rng)
        {
            float[] b = Silence(1.1f);
            Tone(b, 0f, 0.14f, Sine, 170f, 60f, 0.8f, 0.001f, 0.04f, 0.03f);
            Burst(b, 0f, 0.14f, rng, HP, 2400f, 2400f, 0.7f, 0.85f, 0.0004f, 0.03f);
            Burst(b, 0f, 0.09f, rng, BP, 1200f, 900f, 0.8f, 0.6f, 0.0005f, 0.02f);
            Burst(b, 0.01f, 0.3f, rng, LP, 950f, 300f, 0.8f, 0.5f, 0.004f, 0.07f);
            Burst(b, 0.04f, 0.5f, rng, HP, 5200f, 5200f, 0.7f, 0.14f, 0.01f, 0.16f);
            for (int i = 0; i < 16; i++)
            {
                float u = rng.Next01();
                float t = u * u * 0.26f;
                float f = rng.LogRange(2200f, 7800f);
                float a = rng.Range(0.2f, 0.5f) * (1f - u * 0.5f);
                float d = rng.Range(0.03f, 0.13f);
                Tone(b, t, d * 6f, Sine, f, f * 0.995f, a, 0.0005f, d, 0.01f);
                if (f * 2.76f < 18000f) Tone(b, t, d * 3f, Sine, f * 2.76f, f * 2.76f, a * 0.3f, 0.0005f, d * 0.4f, 0.01f);
            }
            Reverb(b, 0.2f, 0.6f, 0.25f);
            Fade(b, 0.0003f, 0.15f);
            Normalize(b, 0.95f);
            return b;
        }

        /// <summary>Low, growly two-note "hm-hm": the second note lower and longer, like a chuckle from a very big chest.</summary>
        static float[] Taunt(SynthRng rng)
        {
            const float len = 1.6f;
            float[] b = Silence(len);
            float[] src = Silence(len);
            TauntNote(src, 0.04f, 0.24f, 100f, 90f);
            TauntNote(src, 0.36f, 0.36f, 82f, 62f);
            for (int i = 0; i < src.Length; i++) src[i] *= 0.68f + 0.32f * MathF.Sin(TwoPi * 29f * i / Rate);   // growl
            // A closed mouth: dark chest tone, a nasal hum and only a trace of throat.
            float[] chest = (float[])src.Clone();
            Filter(chest, LP, 190f, 190f, 0.8f);
            float[] nasal = (float[])src.Clone();
            Filter(nasal, BP, 270f, 250f, 2.5f);
            float[] throat = (float[])src.Clone();
            Filter(throat, BP, 950f, 850f, 3f);
            Normalize(chest, 1f);
            Normalize(nasal, 1f);
            Normalize(throat, 1f);
            Mix(b, chest, 0f, 0.45f);
            Mix(b, nasal, 0f, 0.9f);
            Mix(b, throat, 0f, 0.22f);
            Burst(b, 0f, 0.07f, rng, BP, 900f, 1300f, 0.8f, 0.07f, 0.02f, 0.03f);      // a breath before each note
            Burst(b, 0.31f, 0.07f, rng, BP, 900f, 1300f, 0.8f, 0.06f, 0.02f, 0.03f);
            Drive(b, 1.6f);
            Reverb(b, 0.3f, 1.2f, 0.55f);
            Fade(b, 0.003f, 0.35f);
            Normalize(b, 0.9f);
            return b;
        }

        static void TauntNote(float[] b, float start, float dur, float f0, float f1)
        {
            Tone(b, start, dur, Saw, f0, f1, 0.7f, 0.035f, 0f, 0.09f, 5f, 0.02f);
            Tone(b, start, dur, Square, f0 * 0.5f, f1 * 0.5f, 0.2f, 0.035f, 0f, 0.09f);      // an octave below: vocal fry
            Tone(b, start, dur, Saw, f0 * 1.007f, f1 * 1.007f, 0.3f, 0.035f, 0f, 0.09f);     // detuned double: thickness
        }

        // ================================================= disasters =================================================

        /// <summary>A hard crack with ragged echoes, then a long roll whose top end closes as it moves away.</summary>
        static float[] Thunder(SynthRng rng)
        {
            const float len = 3f;
            float[] b = Silence(len);
            Burst(b, 0.01f, 0.12f, rng, HP, 700f, 700f, 0.7f, 1f, 0.0003f, 0.022f);
            float t = 0.05f;
            for (int i = 0; i < 5; i++)
            {
                t += rng.Range(0.03f, 0.09f);
                Burst(b, t, 0.1f, rng, BP, rng.LogRange(900f, 3000f), 600f, 0.7f, 0.75f - i * 0.12f, 0.0005f, rng.Range(0.012f, 0.03f));
            }
            float[] tail = Noise(b.Length, rng);          // the bright part of the roll closes down fast
            FilterCurve(tail, LP, Curve(tail.Length, Exp, 0f, 2600f, 0.18f, 650f, 1f, 190f, len, 70f), 0.7f);
            Normalize(tail, 1f);
            Mul(tail, Curve(tail.Length, Lin, 0f, 0f, 0.03f, 1f, 0.35f, 0.5f, 1.1f, 0.35f, len, 0f));
            Mix(b, tail, 0f, 0.7f);
            float[] rumble = Noise(b.Length, rng);        // the long low roll underneath
            Filter(rumble, LP, 260f, 75f, 0.8f);
            Normalize(rumble, 1f);
            Mul(rumble, Curve(rumble.Length, Smooth, 0f, 0f, 0.12f, 1f, 1.2f, 0.7f, len, 0f));
            Wobble(rumble, 0.45f, 3.1f, 7.3f, rng.Range(0f, 6f));
            Mix(b, rumble, 0f, 0.75f);
            Tone(b, 0.02f, 2.4f, Sine, 58f, 31f, 0.4f, 0.02f, 0.8f, 0.4f);
            Reverb(b, 0.35f, 1.8f, 0.6f);
            Fade(b, 0.0003f, 0.5f);
            Normalize(b, 0.97f);
            return b;
        }

        /// <summary>One second of rising sizzle: hiss chopped faster and faster under a climbing electric whine. Ends dead: the strike follows.</summary>
        static float[] StrikeWarn(SynthRng rng)
        {
            const float len = 1f;
            float[] b = Silence(len);
            float[] sizzle = Noise(b.Length, rng);
            Filter(sizzle, BP, 1800f, 7500f, 2.2f);
            double phase = 0.0;
            for (int i = 0; i < sizzle.Length; i++)
            {
                float u = (float)i / sizzle.Length;
                phase += (28f + 70f * u * u) / Rate;
                float chop = 0.5f + 0.5f * (float)Math.Sin(2.0 * Math.PI * phase);
                sizzle[i] *= 0.35f + 0.65f * chop * chop;
            }
            Normalize(sizzle, 1f);
            Mix(b, sizzle, 0f, 0.8f);
            float[] whine = Silence(len);
            Tone(whine, 0f, len, Saw, 190f, 1500f, 0.5f, 0.3f, 0f, 0.01f);
            Tone(whine, 0f, len, Sine, 900f, 3600f, 0.35f, 0.4f, 0f, 0.01f);
            Filter(whine, HP, 500f, 1200f, 0.7f);
            Normalize(whine, 1f);
            Mix(b, whine, 0f, 0.3f);
            Mul(b, Curve(b.Length, Exp, 0f, 0.12f, 0.55f, 0.5f, len, 1f));
            for (int i = 0; i < 12; i++)
            {
                float u = MathF.Sqrt(rng.Next01());
                Burst(b, u * 0.97f, 0.005f, rng, HP, 5000f, 5000f, 0.7f, 0.1f + 0.3f * u, 0.0002f, 0.0015f);
            }
            Fade(b, 0.01f, 0.012f);
            Normalize(b, 0.8f);
            return b;
        }

        /// <summary>Rumble and crunch: a heavy first hit, breaking masonry and timber that thins out, a last trickle of pebbles.</summary>
        static float[] Collapse(SynthRng rng)
        {
            const float len = 2.2f;
            float[] b = Silence(len);
            Tone(b, 0f, 0.35f, Sine, 98f, 36f, 1f, 0.002f, 0.11f, 0.05f);
            Burst(b, 0f, 0.12f, rng, BP, 520f, 300f, 0.7f, 0.8f, 0.0005f, 0.03f);
            float[] rumble = Noise(b.Length, rng);
            Filter(rumble, LP, 420f, 140f, 0.7f);
            Normalize(rumble, 1f);
            Mul(rumble, Curve(rumble.Length, Smooth, 0f, 0f, 0.06f, 1f, 0.7f, 0.65f, len, 0f));
            Wobble(rumble, 0.4f, 4.3f, 9.1f, rng.Range(0f, 6f));
            Mix(b, rumble, 0f, 0.8f);
            for (int i = 0; i < 28; i++)
            {
                float t = 0.04f + MathF.Pow(rng.Next01(), 1.5f) * 1.5f;
                float f = rng.LogRange(250f, 2400f);
                float d = rng.Range(0.03f, 0.09f);
                Burst(b, t, d, rng, BP, f, f * 0.7f, 1f, rng.Range(0.25f, 0.7f) * (1f - t / 1.9f), 0.0005f, d * 0.3f);
            }
            for (int i = 0; i < 14; i++)
                Burst(b, rng.Range(0.8f, 1.9f), 0.012f, rng, HP, 2200f, 2200f, 0.8f, rng.Range(0.06f, 0.16f), 0.0003f, 0.003f);
            Reverb(b, 0.25f, 1f, 0.5f);
            Fade(b, 0.0003f, 0.35f);
            Normalize(b, 0.97f);
            return b;
        }

        /// <summary>The ground splitting: a run of sharp cracks over a grinding tear that slows down.</summary>
        static float[] Fissure(SynthRng rng)
        {
            const float len = 1f;
            float[] b = Silence(len);
            float t = 0f;
            for (int i = 0; i < 6; i++)
            {
                float f = rng.LogRange(900f, 2800f);
                Burst(b, t, 0.035f, rng, BP, f, f * 0.6f, 1.6f, 1f - i * 0.1f, 0.0003f, 0.008f);
                t += rng.Range(0.03f, 0.075f);
            }
            float[] tear = Noise(b.Length, rng);
            Filter(tear, BP, 650f, 140f, 1.2f);
            double phase = 0.0;
            for (int i = 0; i < tear.Length; i++)
            {
                float u = (float)i / tear.Length;
                phase += (48f - 30f * u) / Rate;
                float saw = (float)(phase - Math.Floor(phase));
                tear[i] *= 0.45f + 0.55f * (1f - saw);
            }
            Normalize(tear, 1f);
            Mul(tear, Curve(tear.Length, Smooth, 0f, 0f, 0.05f, 1f, 0.5f, 0.45f, len, 0f));
            Mix(b, tear, 0f, 0.7f);
            Tone(b, 0f, 0.45f, Sine, 72f, 34f, 0.8f, 0.003f, 0.15f, 0.08f);
            Reverb(b, 0.18f, 0.6f, 0.5f);
            Fade(b, 0.0003f, 0.2f);
            Normalize(b, 0.95f);
            return b;
        }

        /// <summary>A boulder tumbling: irregular knocks, and a bed of rumble and gravel that swells with every knock.</summary>
        static float[] BoulderRoll(SynthRng rng)
        {
            const float len = 1.7f;
            float[] b = Silence(len);
            int n = b.Length;
            var bumps = new float[n];
            float t = 0.02f;
            while (t < len - 0.25f)
            {
                float a = rng.Range(0.5f, 1f);
                int i0 = (int)(t * Rate);
                float tau = rng.Range(0.035f, 0.06f) * Rate;
                int end = Math.Min(n, i0 + (int)(tau * 6f));
                for (int i = i0; i < end; i++) bumps[i] += a * MathF.Exp(-(i - i0) / tau);
                Tone(b, t, 0.1f, Sine, rng.Range(62f, 98f), 40f, a * 0.8f, 0.002f, 0.03f, 0.02f);
                float f = rng.LogRange(300f, 900f);
                Burst(b, t, 0.045f, rng, BP, f, f * 0.7f, 1.2f, a * 0.35f, 0.0005f, 0.012f);
                t += rng.Range(0.1f, 0.19f);
            }
            float[] bed = Noise(n, rng);
            Filter(bed, LP, 230f, 230f, 0.9f);
            Normalize(bed, 1f);
            float[] gravel = Noise(n, rng);
            Filter(gravel, BP, 1400f, 1400f, 0.6f);
            Normalize(gravel, 1f);
            for (int i = 0; i < n; i++)
            {
                float e = 0.3f + 0.7f * Math.Min(1f, bumps[i]);
                b[i] += (bed[i] * 0.8f + gravel[i] * 0.12f) * e;
            }
            Fade(b, 0.08f, 0.35f);
            Normalize(b, 0.9f);
            return b;
        }

        /// <summary>A snap, then the falling "pew" of a crack running through a sheet of ice.</summary>
        static float[] IceCrack(SynthRng rng)
        {
            float[] b = Silence(1.1f);
            Burst(b, 0f, 0.025f, rng, HP, 2500f, 2500f, 0.7f, 1f, 0.0002f, 0.004f);
            Burst(b, 0f, 0.07f, rng, BP, 420f, 300f, 1f, 0.5f, 0.0005f, 0.02f);
            float[] starts = { 0.004f, 0.055f, 0.12f, 0.21f };
            for (int i = 0; i < starts.Length; i++)
            {
                float f = rng.LogRange(3600f, 6200f);
                Tone(b, starts[i], 0.09f, Sine, f, f * 0.16f, 0.75f - i * 0.14f, 0.0008f, 0.028f, 0.01f);
            }
            Ping(b, 0.006f, 2100f, 0.14f, 0.11f, 0.2f);
            Ping(b, 0.006f, 3350f, 0.1f, 0.09f, 0.2f);
            for (int i = 0; i < 9; i++)
            {
                float f = rng.LogRange(3000f, 7000f);
                Burst(b, rng.Range(0.02f, 0.45f), 0.007f, rng, BP, f, f, 2.5f, rng.Range(0.08f, 0.25f), 0.0002f, 0.002f);
            }
            Reverb(b, 0.3f, 0.8f, 0.2f);
            Fade(b, 0.0002f, 0.2f);
            Normalize(b, 0.9f);
            return b;
        }

        /// <summary>A plop, a wash of spray that darkens as it settles, and a few rising droplets.</summary>
        static float[] Splash(SynthRng rng)
        {
            const float len = 1f;
            float[] b = Silence(len);
            Tone(b, 0f, 0.14f, Sine, 230f, 85f, 0.8f, 0.002f, 0.045f, 0.03f);
            float[] wash = Noise(b.Length, rng);
            FilterCurve(wash, BP, Curve(wash.Length, Exp, 0f, 2800f, 0.15f, 1400f, len, 480f), 0.8f);
            Normalize(wash, 1f);
            Mul(wash, Curve(wash.Length, Exp, 0f, 1f, 0.2f, 0.4f, len, 0.01f));
            Mix(b, wash, 0.004f, 0.9f);
            Burst(b, 0.004f, 0.35f, rng, HP, 3600f, 3600f, 0.7f, 0.4f, 0.003f, 0.1f);
            for (int i = 0; i < 10; i++)
            {
                float f = rng.LogRange(480f, 1500f);
                Tone(b, rng.Range(0.12f, 0.75f), 0.04f, Sine, f, f * 1.7f, rng.Range(0.1f, 0.28f), 0.002f, 0.013f, 0.008f);
            }
            Fade(b, 0.0005f, 0.2f);
            Normalize(b, 0.85f);
            return b;
        }

        /// <summary>"Whoomp": air that opens up and closes again over a sub thump, with the first crackles after it.</summary>
        static float[] Ignite(SynthRng rng)
        {
            const float len = 1.1f;
            float[] b = Silence(len);
            float[] body = Noise(b.Length, rng);
            FilterCurve(body, LP, Curve(body.Length, Exp, 0f, 160f, 0.12f, 1500f, 0.5f, 420f, len, 160f), 0.8f);
            Normalize(body, 1f);
            Mul(body, Curve(body.Length, Smooth, 0f, 0f, 0.09f, 1f, 0.38f, 0.45f, len, 0f));
            Mix(b, body, 0f, 0.9f);
            Tone(b, 0f, 0.55f, Sine, 88f, 44f, 0.8f, 0.035f, 0.18f, 0.1f);
            Burst(b, 0.02f, 0.4f, rng, HP, 2600f, 2600f, 0.7f, 0.16f, 0.06f, 0.12f);
            for (int i = 0; i < 12; i++)
            {
                float f = rng.LogRange(1500f, 5000f);
                Burst(b, rng.Range(0.25f, 1f), 0.007f, rng, BP, f, f, 1.8f, rng.Range(0.1f, 0.3f), 0.0002f, 0.002f);
            }
            Fade(b, 0.002f, 0.25f);
            Normalize(b, 0.92f);
            return b;
        }

        /// <summary>Hiss: bright noise with a quick flutter that dies away over a second and a half.</summary>
        static float[] Steam(SynthRng rng)
        {
            const float len = 1.7f;
            float[] b = Silence(len);
            float[] hiss = Noise(b.Length, rng);
            Filter(hiss, HP, 1900f, 2700f, 0.7f);
            Filter(hiss, LP, 9000f, 9000f, 0.7f);
            Normalize(hiss, 1f);
            float[] ring = Noise(b.Length, rng);
            Filter(ring, BP, 5200f, 4000f, 1.2f);
            Normalize(ring, 1f);
            Mix(b, hiss, 0f, 0.8f);
            Mix(b, ring, 0f, 0.4f);
            Mul(b, Curve(b.Length, Smooth, 0f, 0f, 0.06f, 1f, 0.5f, 0.55f, len, 0f));
            Wobble(b, 0.18f, 23f, 5.5f);
            Burst(b, 0f, 0.18f, rng, BP, 2000f, 4600f, 1.5f, 0.45f, 0.01f, 0.05f);
            Fade(b, 0.004f, 0.3f);
            Normalize(b, 0.75f);
            return b;
        }

        /// <summary>A whistle falling two octaves and getting louder all the way down. Ends dead: the impact follows.</summary>
        static float[] MeteorWhistle(SynthRng rng)
        {
            const float len = 1.5f;
            float[] b = Silence(len);
            Tone(b, 0f, len, Sine, 2700f, 520f, 0.5f, 0.02f, 0f, 0.01f, 7f, 0.012f);
            Tone(b, 0f, len, Tri, 4050f, 780f, 0.14f, 0.02f, 0f, 0.01f, 7f, 0.012f);
            float[] air = Noise(b.Length, rng);
            Filter(air, BP, 3200f, 700f, 2.5f);
            Normalize(air, 1f);
            Mix(b, air, 0f, 0.45f);
            float[] roar = Noise(b.Length, rng);
            Filter(roar, LP, 250f, 420f, 0.8f);
            Normalize(roar, 1f);
            Mul(roar, Curve(roar.Length, Lin, 0f, 0f, len, 1f));
            Mix(b, roar, 0f, 0.5f);
            Mul(b, Curve(b.Length, Exp, 0f, 0.07f, 1.1f, 0.5f, len, 1f));
            Fade(b, 0.02f, 0.015f);
            Normalize(b, 0.82f);
            return b;
        }

        /// <summary>Boom: a crack, a sub drop, a blast of noise that closes down, and debris landing afterwards.</summary>
        static float[] MeteorImpact(SynthRng rng)
        {
            const float len = 2f;
            float[] b = Silence(len);
            Burst(b, 0f, 0.06f, rng, LP, 6000f, 3000f, 0.7f, 1f, 0.0003f, 0.012f);
            Tone(b, 0f, 1.1f, Sine, 98f, 29f, 0.85f, 0.003f, 0.3f, 0.2f);
            Tone(b, 0f, 0.45f, Sine, 150f, 46f, 0.7f, 0.002f, 0.1f, 0.05f);
            Tone(b, 0f, 0.3f, Sine, 250f, 70f, 0.45f, 0.001f, 0.07f, 0.04f);
            float[] blast = Noise(b.Length, rng);
            FilterCurve(blast, LP, Curve(blast.Length, Exp, 0f, 3200f, 0.1f, 950f, len, 90f), 0.7f);
            Normalize(blast, 1f);
            Mul(blast, Curve(blast.Length, Exp, 0f, 1f, 0.25f, 0.45f, len, 0.01f));
            Mix(b, blast, 0.002f, 0.9f);
            for (int i = 0; i < 16; i++)
            {
                float t = rng.Range(0.15f, 1.3f);
                float f = rng.LogRange(300f, 2500f);
                float d = rng.Range(0.03f, 0.07f);
                Burst(b, t, d, rng, BP, f, f * 0.7f, 1f, rng.Range(0.12f, 0.36f) * (1.4f - t), 0.0005f, d * 0.3f);
            }
            Drive(b, 1.8f);
            Reverb(b, 0.3f, 1.3f, 0.5f);
            Fade(b, 0.0003f, 0.4f);
            Normalize(b, 0.98f);
            return b;
        }

        /// <summary>Whoosh that winds up, then the thump of landing.</summary>
        static float[] TornadoFling(SynthRng rng)
        {
            const float len = 1.1f;
            const float hit = 0.58f;
            float[] b = Silence(len);
            float[] air = Noise(b.Length, rng);
            FilterCurve(air, BP, Curve(air.Length, Exp, 0f, 300f, 0.45f, 2900f, 0.62f, 900f, len, 600f), 1.8f);
            Normalize(air, 1f);
            Mul(air, Curve(air.Length, Smooth, 0f, 0f, 0.4f, 1f, 0.56f, 0.25f, 0.8f, 0f, len, 0f));
            Mix(b, air, 0f, 0.85f);
            Tone(b, 0f, 0.5f, Sine, 210f, 900f, 0.1f, 0.25f, 0f, 0.05f);
            Tone(b, hit, 0.3f, Sine, 125f, 44f, 1f, 0.002f, 0.075f, 0.05f);
            Burst(b, hit, 0.12f, rng, LP, 750f, 300f, 0.8f, 0.6f, 0.0005f, 0.03f);
            Burst(b, hit, 0.035f, rng, BP, 1800f, 1200f, 1f, 0.25f, 0.0003f, 0.008f);
            Fade(b, 0.004f, 0.15f);
            Normalize(b, 0.9f);
            return b;
        }

        // ================================================= loops =================================================

        /// <summary>A sheet of rain with single drops on leaves and stone and fatter ones into puddles.</summary>
        static float[] RainLoop(SynthRng rng)
        {
            int n = Samples(LoopLength);
            var b = new float[n];
            float[] sheet = NoiseBed(rng, false, BP, 2600f, 0.45f, n);
            LoopWobble(sheet, 0.1f, 3, 7);
            float[] air = NoiseBed(rng, false, BP, 6000f, 0.6f, n);
            float[] patter = NoiseBed(rng, true, LP, 520f, 0.7f, n);
            LoopWobble(patter, 0.2f, 5, 11, 1.3f);
            Mix(b, sheet, 0f, 0.55f);
            Mix(b, air, 0f, 0.3f);
            Mix(b, patter, 0f, 0.16f);
            for (int i = 0; i < 360; i++)
            {
                float f = rng.LogRange(1800f, 6500f);
                Tone(b, rng.Range(0f, LoopLength), 0.014f, Sine, f, f * 0.85f, rng.Range(0.04f, 0.2f), 0.0004f, 0.003f, 0.003f, 0f, 0f, true);
            }
            for (int i = 0; i < 44; i++)
            {
                float f = rng.LogRange(480f, 1100f);
                Tone(b, rng.Range(0f, LoopLength), 0.035f, Sine, f, f * 1.5f, rng.Range(0.06f, 0.16f), 0.001f, 0.009f, 0.006f, 0f, 0f, true);
            }
            RemoveMean(b);
            Normalize(b, 0.72f);
            return b;
        }

        /// <summary>A breathing low roar with crackles in little runs and the odd sap pop.</summary>
        static float[] FireLoop(SynthRng rng)
        {
            int n = Samples(LoopLength);
            var b = new float[n];
            float[] roar = NoiseBed(rng, true, BP, 260f, 0.5f, n);
            LoopWobble(roar, 0.35f, 2, 5, 0.7f);
            LoopWobble(roar, 0.15f, 9, 14, 2.1f);
            float[] flutter = NoiseBed(rng, false, BP, 900f, 0.8f, n);
            LoopWobble(flutter, 0.4f, 13, 19, 0.4f);
            float[] hiss = NoiseBed(rng, false, BP, 4500f, 0.6f, n);
            LoopWobble(hiss, 0.3f, 6, 17, 1.1f);
            Mix(b, roar, 0f, 0.7f);
            Mix(b, flutter, 0f, 0.2f);
            Mix(b, hiss, 0f, 0.06f);
            for (int c = 0; c < 34; c++)
            {
                float t0 = rng.Range(0f, LoopLength);
                int count = 1 + (int)(rng.Next01() * rng.Next01() * 7f);
                for (int i = 0; i < count; i++)
                {
                    float f = rng.LogRange(1200f, 6000f);
                    float d = rng.Range(0.003f, 0.012f);
                    Burst(b, t0 + rng.Range(0f, 0.07f), d, rng, BP, f, f, rng.Range(1.5f, 4f), rng.LogRange(0.1f, 0.6f), 0.0002f, d * 0.3f, true);
                }
            }
            for (int i = 0; i < 9; i++)
            {
                float t = rng.Range(0f, LoopLength);
                float f = rng.LogRange(180f, 400f);
                Tone(b, t, 0.04f, Sine, f, f * 0.5f, rng.Range(0.2f, 0.4f), 0.0005f, 0.009f, 0.008f, 0f, 0f, true);
                Burst(b, t, 0.006f, rng, HP, 2500f, 2500f, 0.7f, 0.35f, 0.0002f, 0.0015f, true);
            }
            RemoveMean(b);
            Normalize(b, 0.8f);
            return b;
        }

        /// <summary>Rushing water: three bands of noise surging at different speeds, with gurgles.</summary>
        static float[] FloodLoop(SynthRng rng)
        {
            int n = Samples(LoopLength);
            var b = new float[n];
            float[] low = NoiseBed(rng, true, BP, 250f, 0.5f, n);
            LoopWobble(low, 0.3f, 3, 8, 0.2f);
            float[] mid = NoiseBed(rng, false, BP, 800f, 0.6f, n);
            LoopWobble(mid, 0.35f, 5, 12, 1.9f);
            float[] high = NoiseBed(rng, false, BP, 2600f, 0.5f, n);
            LoopWobble(high, 0.4f, 7, 15, 3.3f);
            Mix(b, low, 0f, 0.55f);
            Mix(b, mid, 0f, 0.55f);
            Mix(b, high, 0f, 0.28f);
            for (int i = 0; i < 30; i++)
            {
                float f = rng.LogRange(180f, 520f);
                float d = rng.Range(0.05f, 0.12f);
                Tone(b, rng.Range(0f, LoopLength), d, Sine, f, f * rng.Range(1.3f, 2f), rng.Range(0.06f, 0.16f), 0.008f, d * 0.35f, 0.015f, 0f, 0f, true);
            }
            RemoveMean(b);
            Normalize(b, 0.8f);
            return b;
        }

        /// <summary>Low rumble: deep noise and a growl with a 5.5 Hz shudder, three sub tones and loose stones rattling.</summary>
        static float[] QuakeLoop(SynthRng rng)
        {
            int n = Samples(LoopLength);
            var b = new float[n];
            float[] deep = NoiseBed(rng, false, LP, 85f, 0.9f, n);
            LoopWobble(deep, 0.3f, 4, 11, 0.5f);
            float[] body = NoiseBed(rng, true, LP, 230f, 0.8f, n);
            LoopWobble(body, 0.45f, 22, 9, 1.4f);
            float[] growl = NoiseBed(rng, false, BP, 150f, 0.8f, n);
            LoopWobble(growl, 0.5f, 22, 5, 0.3f);
            float[] rattle = NoiseBed(rng, false, BP, 600f, 1f, n);
            LoopWobble(rattle, 0.6f, 26, 7, 2.2f);
            Mix(b, deep, 0f, 0.5f);
            Mix(b, body, 0f, 0.7f);
            Mix(b, growl, 0f, 0.6f);
            Mix(b, rattle, 0f, 0.18f);
            int[] cycles = { 124, 173, 228 };          // 31, 43.25 and 57 Hz: whole cycles per loop, so it closes
            float[] amps = { 0.22f, 0.2f, 0.16f };
            for (int k = 0; k < cycles.Length; k++)
            {
                for (int i = 0; i < n; i++)
                {
                    double u = 2.0 * Math.PI * i / n;
                    b[i] += amps[k] * (float)(Math.Sin(u * cycles[k] + k) * (0.7 + 0.3 * Math.Sin(u * (k + 2))));
                }
            }
            for (int i = 0; i < 18; i++)
            {
                float f = rng.LogRange(400f, 1500f);
                float d = rng.Range(0.02f, 0.05f);
                Burst(b, rng.Range(0f, LoopLength), d, rng, BP, f, f * 0.8f, 1.2f, rng.Range(0.05f, 0.14f), 0.0005f, d * 0.3f, true);
            }
            RemoveMean(b);
            Normalize(b, 0.9f);
            return b;
        }

        /// <summary>Bubbling hiss: fizz over a quiet simmer, with bubbles that are slower the lower they are.</summary>
        static float[] AcidLoop(SynthRng rng)
        {
            int n = Samples(LoopLength);
            var b = new float[n];
            float[] hiss = NoiseBed(rng, false, BP, 5500f, 0.6f, n);
            LoopWobble(hiss, 0.25f, 6, 17, 0.9f);
            float[] simmer = NoiseBed(rng, true, LP, 210f, 0.7f, n);
            LoopWobble(simmer, 0.3f, 3, 10, 2.4f);
            Mix(b, hiss, 0f, 0.3f);
            Mix(b, simmer, 0f, 0.22f);
            for (int i = 0; i < 260; i++)
                Burst(b, rng.Range(0f, LoopLength), 0.004f, rng, BP, 6500f, 6500f, 1f, rng.Range(0.03f, 0.12f), 0.0002f, 0.001f, true);
            for (int i = 0; i < 52; i++)
            {
                float f = rng.LogRange(170f, 720f);
                float d = 0.03f + 16f / f;
                Tone(b, rng.Range(0f, LoopLength), d, Sine, f, f * rng.Range(1.5f, 2.3f), rng.Range(0.12f, 0.34f), 0.004f, d * 0.4f, 0.01f, 0f, 0f, true);
            }
            RemoveMean(b);
            Normalize(b, 0.75f);
            return b;
        }

        /// <summary>Stand-in wind (six seconds): a band of noise whose pitch rises and falls in gusts.</summary>
        static float[] WindLoop(SynthRng rng)
        {
            const float len = 6f;
            int n = Samples(len);
            int total = n + Samples(LoopCrossfade);
            float[] take = PinkNoise(total, rng);
            var cutoff = new float[total];
            for (int i = 0; i < total; i++)
            {
                double u = 2.0 * Math.PI * i / n;      // whole cycles per loop: the sweep closes too
                cutoff[i] = 520f * MathF.Pow(2f, 0.7f * (float)Math.Sin(u) + 0.35f * (float)Math.Sin(u * 3.0 + 1.0));
            }
            FilterCurve(take, BP, cutoff, 1.6f);
            float[] gust = Seamless(take, n);
            Normalize(gust, 1f);
            LoopWobble(gust, 0.35f, 2, 5, 0.6f);
            float[] bed = NoiseBed(rng, true, LP, 300f, 0.7f, n);
            var b = new float[n];
            Mix(b, gust, 0f, 0.8f);
            Mix(b, bed, 0f, 0.3f);
            RemoveMean(b);
            Normalize(b, 0.8f);
            return b;
        }
    }
}
