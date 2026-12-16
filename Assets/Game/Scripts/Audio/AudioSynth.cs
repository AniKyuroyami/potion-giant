using System;

namespace PotionGiant
{
    public enum SynthWave { Sine, Triangle, Saw, Square }
    public enum SynthFilter { LowPass, BandPass, HighPass }
    public enum SynthCurve { Linear, Smooth, Exponential }

    /// <summary>Deterministic random numbers for the synthesiser (xorshift32), so a generated clip is the same on every machine.</summary>
    public sealed class SynthRng
    {
        uint state;

        public SynthRng(int seed)
        {
            unchecked { state = (uint)seed * 2654435761u + 0x9E3779B9u; }
            if (state == 0u) state = 0x1234567u;
            for (int i = 0; i < 8; i++) NextUInt();
        }

        uint NextUInt()
        {
            uint x = state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            state = x;
            return x;
        }

        /// <summary>0 (inclusive) .. 1 (exclusive).</summary>
        public float Next01() { return (NextUInt() >> 8) * (1f / 16777216f); }
        public float Signed() { return Next01() * 2f - 1f; }
        public float Range(float min, float max) { return min + (max - min) * Next01(); }
        /// <summary>Log-uniform: equal chance per octave. Use for frequencies and loudness.</summary>
        public float LogRange(float min, float max) { return min * MathF.Pow(max / min, Next01()); }
    }

    /// <summary>
    /// Small offline DSP toolkit used to build the placeholder sound effects (see AudioRecipes). Everything works on
    /// mono float buffers at 44.1 kHz. It is plain C# with no engine calls, and nothing here runs during play: the
    /// editor renders each recipe once and saves it as a WAV asset.
    /// </summary>
    public static class AudioSynth
    {
        public const int Rate = 44100;
        public const float TwoPi = 6.2831853f;
        const float HalfPi = 1.5707963f;
        const float MaxFrequency = Rate * 0.45f;

        static readonly int[] CombLengths = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
        static readonly int[] AllpassLengths = { 556, 441, 341, 225 };

        // ------------------------------------------------ buffers ------------------------------------------------

        public static int Samples(float seconds) { return Math.Max(1, (int)(seconds * Rate + 0.5f)); }

        public static float[] Silence(float seconds) { return new float[Samples(seconds)]; }

        /// <summary>Equal-tempered pitch, in semitones above A4 (440 Hz).</summary>
        public static float Note(float semitonesFromA4) { return 440f * MathF.Pow(2f, semitonesFromA4 / 12f); }

        public static float[] Noise(int samples, SynthRng rng)
        {
            var b = new float[samples];
            for (int i = 0; i < samples; i++) b[i] = rng.Signed();
            return b;
        }

        /// <summary>Pink (1/f) noise: Paul Kellet's filter bank over white noise. Softer and fuller than white.</summary>
        public static float[] PinkNoise(int samples, SynthRng rng)
        {
            var b = new float[samples];
            float b0 = 0f, b1 = 0f, b2 = 0f, b3 = 0f, b4 = 0f, b5 = 0f, b6 = 0f;
            for (int i = 0; i < samples; i++)
            {
                float white = rng.Signed();
                b0 = 0.99886f * b0 + white * 0.0555179f;
                b1 = 0.99332f * b1 + white * 0.0750759f;
                b2 = 0.96900f * b2 + white * 0.1538520f;
                b3 = 0.86650f * b3 + white * 0.3104856f;
                b4 = 0.55000f * b4 + white * 0.5329522f;
                b5 = -0.7616f * b5 - white * 0.0168980f;
                b[i] = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362f) * 0.11f;
                b6 = white * 0.115926f;
            }
            return b;
        }

        /// <summary>Adds src into dst starting at 'start' seconds. wrap = write past the end back at the beginning (loops).</summary>
        public static void Mix(float[] dst, float[] src, float start = 0f, float gain = 1f, bool wrap = false)
        {
            int n = dst.Length;
            int i0 = (int)(start * Rate + 0.5f);
            for (int i = 0; i < src.Length; i++)
            {
                int idx = i0 + i;
                if (wrap)
                {
                    idx %= n;
                    if (idx < 0) idx += n;
                }
                else if (idx < 0) continue;
                else if (idx >= n) break;
                dst[idx] += src[i] * gain;
            }
        }

        public static void Mul(float[] b, float[] curve)
        {
            if (curve.Length == 0) return;
            int last = curve.Length - 1;
            for (int i = 0; i < b.Length; i++) b[i] *= curve[i < last ? i : last];
        }

        public static float Peak(float[] b)
        {
            float peak = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float a = b[i] < 0f ? -b[i] : b[i];
                if (a > peak) peak = a;
            }
            return peak;
        }

        /// <summary>Scales the buffer so its loudest sample sits at 'peak' (1 = full scale).</summary>
        public static void Normalize(float[] b, float peak)
        {
            float current = Peak(b);
            if (current < 1e-9f) return;
            float g = peak / current;
            for (int i = 0; i < b.Length; i++) b[i] *= g;
        }

        // ------------------------------------------------ oscillators ------------------------------------------------

        static float PolyBlep(float p, float dt)
        {
            if (p < dt)
            {
                p /= dt;
                return p + p - p * p - 1f;
            }
            if (p > 1f - dt)
            {
                p = (p - 1f) / dt;
                return p * p + p + p + 1f;
            }
            return 0f;
        }

        static float Oscillator(SynthWave wave, float p, float dt)
        {
            switch (wave)
            {
                case SynthWave.Sine:
                    return MathF.Sin(TwoPi * p);
                case SynthWave.Triangle:
                    return p < 0.5f ? 4f * p - 1f : 3f - 4f * p;
                case SynthWave.Saw:
                    return 2f * p - 1f - PolyBlep(p, dt);
                default:
                {
                    float v = p < 0.5f ? 1f : -1f;
                    v += PolyBlep(p, dt);
                    float p2 = p + 0.5f;
                    if (p2 >= 1f) p2 -= 1f;
                    v -= PolyBlep(p2, dt);
                    return v;
                }
            }
        }

        /// <summary>
        /// Adds one oscillator note into dst. It starts at 'start' seconds and lasts 'dur' seconds; the pitch glides
        /// exponentially from f0 to f1. Loudness = amp x attack ramp x exp(-t / decay) x release ramp (decay 0 = held).
        /// Saw and square are band-limited (PolyBLEP). wrap = notes running past the end continue at the start (loops).
        /// </summary>
        public static void Tone(float[] dst, float start, float dur, SynthWave wave, float f0, float f1, float amp,
            float attack = 0.003f, float decay = 0f, float release = 0.01f, float vibratoHz = 0f, float vibratoDepth = 0f, bool wrap = false)
        {
            int n = dst.Length;
            int i0 = (int)(start * Rate + 0.5f);
            int len = (int)(dur * Rate + 0.5f);
            if (len <= 0 || f0 <= 0f || f1 <= 0f) return;
            float ratio = f1 / f0;
            bool glide = Math.Abs(ratio - 1f) > 1e-4f;
            float attackSamples = Math.Max(1f, attack * Rate);
            float releaseSamples = Math.Max(1f, release * Rate);
            float decaySamples = decay > 0f ? decay * Rate : 0f;
            float invLen = 1f / len;
            double phase = 0.0;
            for (int i = 0; i < len; i++)
            {
                float f = glide ? f0 * MathF.Pow(ratio, i * invLen) : f0;
                if (vibratoHz > 0f) f *= 1f + vibratoDepth * MathF.Sin(TwoPi * vibratoHz * i / Rate);
                if (f > MaxFrequency) f = MaxFrequency;
                float dt = f / Rate;
                phase += dt;
                if (phase >= 1.0) phase -= 1.0;

                int idx = i0 + i;
                if (wrap)
                {
                    idx %= n;
                    if (idx < 0) idx += n;
                }
                else if (idx < 0) continue;
                else if (idx >= n) break;

                float env = amp;
                if (i < attackSamples) env *= i / attackSamples;
                int remaining = len - 1 - i;
                if (remaining < releaseSamples) env *= remaining / releaseSamples;
                if (decaySamples > 0f) env *= MathF.Exp(-i / decaySamples);
                dst[idx] += Oscillator(wave, (float)phase, dt) * env;
            }
        }

        /// <summary>
        /// A short burst of filtered noise (click, crackle, crunch, hiss) added into dst. The burst is levelled before
        /// mixing, so 'amp' is its real peak whatever the filter does to it.
        /// </summary>
        public static void Burst(float[] dst, float start, float dur, SynthRng rng, SynthFilter mode, float f0, float f1, float q,
            float amp, float attack, float decay, bool wrap = false)
        {
            float[] t = Noise(Samples(dur), rng);
            Filter(t, mode, f0, f1, q);
            Decay(t, attack, decay);
            Fade(t, 0f, Math.Min(dur * 0.3f, 0.01f));
            Normalize(t, 1f);
            Mix(dst, t, start, amp, wrap);
        }

        // ------------------------------------------------ filters ------------------------------------------------

        static void Coefficients(float cutoff, float k, out float a1, out float a2, out float a3)
        {
            if (cutoff < 10f) cutoff = 10f;
            if (cutoff > MaxFrequency) cutoff = MaxFrequency;
            float g = MathF.Tan(MathF.PI * cutoff / Rate);
            a1 = 1f / (1f + g * (g + k));
            a2 = g * a1;
            a3 = g * a2;
        }

        /// <summary>
        /// State-variable filter (trapezoidal form: stays stable while the cutoff moves), in place. The cutoff glides
        /// exponentially from f0 to f1 over the buffer. Band-pass output has unity gain at the centre frequency.
        /// </summary>
        public static void Filter(float[] b, SynthFilter mode, float f0, float f1, float q = 0.707f)
        {
            int n = b.Length;
            float k = 1f / Math.Max(0.05f, q);
            bool glide = Math.Abs(f1 - f0) > 0.01f && f0 > 0f && f1 > 0f;
            float ratio = glide ? f1 / f0 : 1f;
            float ic1 = 0f, ic2 = 0f, a1 = 0f, a2 = 0f, a3 = 0f;
            for (int i = 0; i < n; i++)
            {
                if (i == 0 || (glide && (i & 15) == 0))
                    Coefficients(glide ? f0 * MathF.Pow(ratio, (float)i / n) : f0, k, out a1, out a2, out a3);
                float v0 = b[i];
                float v3 = v0 - ic2;
                float v1 = a1 * ic1 + a2 * v3;
                float v2 = ic2 + a2 * ic1 + a3 * v3;
                ic1 = 2f * v1 - ic1;
                ic2 = 2f * v2 - ic2;
                b[i] = mode == SynthFilter.LowPass ? v2 : mode == SynthFilter.BandPass ? k * v1 : v0 - k * v1 - v2;
            }
        }

        /// <summary>Same filter with the cutoff given per sample (see Curve).</summary>
        public static void FilterCurve(float[] b, SynthFilter mode, float[] cutoff, float q = 0.707f)
        {
            int n = b.Length;
            if (cutoff.Length == 0) return;
            int last = cutoff.Length - 1;
            float k = 1f / Math.Max(0.05f, q);
            float ic1 = 0f, ic2 = 0f, a1 = 0f, a2 = 0f, a3 = 0f;
            for (int i = 0; i < n; i++)
            {
                if ((i & 15) == 0) Coefficients(cutoff[i < last ? i : last], k, out a1, out a2, out a3);
                float v0 = b[i];
                float v3 = v0 - ic2;
                float v1 = a1 * ic1 + a2 * v3;
                float v2 = ic2 + a2 * ic1 + a3 * v3;
                ic1 = 2f * v1 - ic1;
                ic2 = 2f * v2 - ic2;
                b[i] = mode == SynthFilter.LowPass ? v2 : mode == SynthFilter.BandPass ? k * v1 : v0 - k * v1 - v2;
            }
        }

        // ------------------------------------------------ envelopes ------------------------------------------------

        /// <summary>
        /// A control curve sampled once per audio sample. points = time0, value0, time1, value1, ... in seconds.
        /// Exponential interpolation is for frequencies and loudness (values must be above zero).
        /// </summary>
        public static float[] Curve(int samples, SynthCurve kind, params float[] points)
        {
            var c = new float[samples];
            int pairs = points.Length / 2;
            if (pairs == 0) return c;
            if (pairs == 1)
            {
                for (int i = 0; i < samples; i++) c[i] = points[1];
                return c;
            }
            int seg = 0;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / Rate;
                while (seg < pairs - 2 && t >= points[(seg + 1) * 2]) seg++;
                float t0 = points[seg * 2], v0 = points[seg * 2 + 1];
                float t1 = points[seg * 2 + 2], v1 = points[seg * 2 + 3];
                float u = t1 > t0 ? (t - t0) / (t1 - t0) : 1f;
                if (u < 0f) u = 0f;
                if (u > 1f) u = 1f;
                if (kind == SynthCurve.Smooth) u = u * u * (3f - 2f * u);
                c[i] = kind == SynthCurve.Exponential && v0 > 0f && v1 > 0f ? v0 * MathF.Pow(v1 / v0, u) : v0 + (v1 - v0) * u;
            }
            return c;
        }

        /// <summary>Percussive envelope over the whole buffer: linear attack, then exp(-t / tau) (tau 0 = no decay).</summary>
        public static void Decay(float[] b, float attack, float tau)
        {
            float attackSamples = Math.Max(1f, attack * Rate);
            float tauSamples = tau * Rate;
            for (int i = 0; i < b.Length; i++)
            {
                float e = i < attackSamples ? i / attackSamples : 1f;
                if (tau > 0f) e *= MathF.Exp(-i / tauSamples);
                b[i] *= e;
            }
        }

        /// <summary>Raised-cosine fades at both ends, so a clip never starts or stops on a click.</summary>
        public static void Fade(float[] b, float fadeIn, float fadeOut)
        {
            int n = b.Length;
            int a = Math.Min(n, (int)(fadeIn * Rate));
            int r = Math.Min(n, (int)(fadeOut * Rate));
            for (int i = 0; i < a; i++) b[i] *= 0.5f - 0.5f * MathF.Cos(MathF.PI * i / a);
            for (int i = 0; i < r; i++) b[n - 1 - i] *= 0.5f - 0.5f * MathF.Cos(MathF.PI * i / r);
        }

        /// <summary>Slow two-sine loudness wander for one-shots (rumble, flutter). depth 0..1.</summary>
        public static void Wobble(float[] b, float depth, float hzA, float hzB, float phase = 0f)
        {
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                b[i] *= 1f + depth * (0.6f * MathF.Sin(TwoPi * hzA * t + phase) + 0.4f * MathF.Sin(TwoPi * hzB * t + phase * 1.7f));
            }
        }

        /// <summary>Loudness wander for loops: whole numbers of cycles over the buffer, so the loop still closes.</summary>
        public static void LoopWobble(float[] b, float depth, int cyclesA, int cyclesB, float phase = 0f)
        {
            int n = b.Length;
            for (int i = 0; i < n; i++)
            {
                double u = 2.0 * Math.PI * i / n;
                b[i] *= 1f + depth * (0.6f * (float)Math.Sin(u * cyclesA + phase) + 0.4f * (float)Math.Sin(u * cyclesB + phase * 1.7f));
            }
        }

        /// <summary>Soft saturation (tanh) for weight and grit. Levels the buffer to full scale first; amount 1 = gentle, 3 = hot.</summary>
        public static void Drive(float[] b, float amount)
        {
            if (amount <= 0f) return;
            Normalize(b, 1f);
            float norm = 1f / MathF.Tanh(amount);
            for (int i = 0; i < b.Length; i++) b[i] = MathF.Tanh(b[i] * amount) * norm;
        }

        // ------------------------------------------------ space ------------------------------------------------

        /// <summary>
        /// Small room / canyon tail (eight damped combs into four all-passes). 'seconds' is the decay time and 'mix' is
        /// the wet level relative to the dry signal (wet energy = mix squared x dry energy). The tail is cut off at the
        /// end of the buffer, so leave room for it.
        /// </summary>
        public static void Reverb(float[] b, float mix, float seconds, float damp = 0.4f)
        {
            int n = b.Length;
            if (mix <= 0f || seconds <= 0f || n < 2) return;
            var wet = new float[n];
            for (int c = 0; c < CombLengths.Length; c++)
            {
                int len = CombLengths[c];
                var line = new float[len];
                float feedback = MathF.Pow(10f, -3f * len / (seconds * Rate));
                float store = 0f;
                int pos = 0;
                for (int i = 0; i < n; i++)
                {
                    float y = line[pos];
                    store = y * (1f - damp) + store * damp;
                    line[pos] = b[i] + store * feedback;
                    if (++pos == len) pos = 0;
                    wet[i] += y;
                }
            }
            for (int a = 0; a < AllpassLengths.Length; a++)
            {
                int len = AllpassLengths[a];
                var line = new float[len];
                int pos = 0;
                for (int i = 0; i < n; i++)
                {
                    float y = line[pos];
                    float x = wet[i];
                    line[pos] = x + y * 0.5f;
                    wet[i] = y - x;
                    if (++pos == len) pos = 0;
                }
            }
            double dryEnergy = 0.0, wetEnergy = 0.0;
            for (int i = 0; i < n; i++)
            {
                dryEnergy += (double)b[i] * b[i];
                wetEnergy += (double)wet[i] * wet[i];
            }
            if (wetEnergy < 1e-12) return;
            float g = mix * (float)Math.Sqrt(dryEnergy / wetEnergy);
            for (int i = 0; i < n; i++) b[i] += wet[i] * g;
        }

        // ------------------------------------------------ loops ------------------------------------------------

        /// <summary>
        /// Makes a seamless loop of loopSamples out of a longer take: the extra samples at the end (which carry on past
        /// the loop point) are cross-faded into the head with equal power, so the last sample runs straight into the first.
        /// </summary>
        public static float[] Seamless(float[] src, int loopSamples)
        {
            if (loopSamples > src.Length) loopSamples = src.Length;
            int fade = Math.Min(src.Length - loopSamples, loopSamples);
            var dst = new float[loopSamples];
            Array.Copy(src, dst, loopSamples);
            for (int i = 0; i < fade; i++)
            {
                float u = (i + 0.5f) / fade * HalfPi;
                dst[i] = src[i] * MathF.Sin(u) + src[loopSamples + i] * MathF.Cos(u);
            }
            return dst;
        }

        /// <summary>
        /// Turns a recording into a seamless loop: drops the quiet lead-in and lead-out (samples below trimThreshold x
        /// peak, plus a safety margin), then cross-fades the last 'crossfade' seconds into the head. Returns null when
        /// the recording is too short for that.
        /// </summary>
        public static float[] LoopFromRecording(float[] src, int rate, float crossfade, float trimThreshold = 0.03f, float margin = 0.05f)
        {
            int n = src.Length;
            float limit = Peak(src) * trimThreshold;
            int first = 0, last = n - 1;
            while (first < n && Math.Abs(src[first]) <= limit) first++;
            while (last > first && Math.Abs(src[last]) <= limit) last--;
            int pad = (int)(margin * rate);
            first += pad;
            last -= pad;
            int len = last - first + 1;
            int fade = (int)(crossfade * rate);
            if (fade < 1 || len < fade * 4) return null;
            var body = new float[len];
            Array.Copy(src, first, body, 0, len);
            return Seamless(body, len - fade);
        }

        /// <summary>Removes any constant offset (keeps loops from thumping when they start and stop).</summary>
        public static void RemoveMean(float[] b)
        {
            if (b.Length == 0) return;
            double sum = 0.0;
            for (int i = 0; i < b.Length; i++) sum += b[i];
            float mean = (float)(sum / b.Length);
            for (int i = 0; i < b.Length; i++) b[i] -= mean;
        }

        // ------------------------------------------------ files ------------------------------------------------

        /// <summary>16-bit PCM mono WAV file image of a buffer (samples outside -1..1 are clipped).</summary>
        public static byte[] ToWav16(float[] samples, int rate = Rate)
        {
            int dataBytes = samples.Length * 2;
            var w = new byte[44 + dataBytes];
            PutAscii(w, 0, "RIFF");
            PutInt(w, 4, 36 + dataBytes);
            PutAscii(w, 8, "WAVE");
            PutAscii(w, 12, "fmt ");
            PutInt(w, 16, 16);              // fmt chunk size
            PutShort(w, 20, 1);               // PCM
            PutShort(w, 22, 1);               // mono
            PutInt(w, 24, rate);
            PutInt(w, 28, rate * 2);        // bytes per second
            PutShort(w, 32, 2);               // block align
            PutShort(w, 34, 16);              // bits per sample
            PutAscii(w, 36, "data");
            PutInt(w, 40, dataBytes);
            int o = 44;
            for (int i = 0; i < samples.Length; i++)
            {
                float v = samples[i];
                if (float.IsNaN(v)) v = 0f;
                if (v < -1f) v = -1f;
                if (v > 1f) v = 1f;
                int s = (int)MathF.Round(v * 32767f);
                w[o++] = (byte)(s & 0xFF);
                w[o++] = (byte)((s >> 8) & 0xFF);
            }
            return w;
        }

        /// <summary>
        /// Reads a WAV file image (8/16/24/32-bit PCM or 32-bit float) into mono samples; channels are averaged.
        /// False when the file is not a WAV this reader understands.
        /// </summary>
        public static bool TryReadWav(byte[] file, out float[] samples, out int rate)
        {
            samples = null;
            rate = 0;
            if (file == null || file.Length < 44 || !HasTag(file, 0, "RIFF") || !HasTag(file, 8, "WAVE")) return false;
            int format = 0, channels = 0, bits = 0, dataAt = -1, dataLength = 0;
            int pos = 12;
            while (pos + 8 <= file.Length)
            {
                int size = GetInt(file, pos + 4);
                if (size < 0) return false;
                if (HasTag(file, pos, "fmt ") && size >= 16 && pos + 24 <= file.Length)
                {
                    format = GetShort(file, pos + 8);
                    channels = GetShort(file, pos + 10);
                    rate = GetInt(file, pos + 12);
                    bits = GetShort(file, pos + 22);
                    if (format == 0xFFFE && size >= 26 && pos + 34 <= file.Length) format = GetShort(file, pos + 32);   // extensible: real format is in the sub-type
                }
                else if (HasTag(file, pos, "data"))
                {
                    dataAt = pos + 8;
                    dataLength = Math.Min(size, file.Length - dataAt);
                    break;
                }
                pos += 8 + size + (size & 1);
            }
            int bytesPer = bits / 8;
            if (dataAt < 0 || channels < 1 || rate <= 0 || bytesPer < 1 || bytesPer > 4) return false;
            if (format != 1 && !(format == 3 && bytesPer == 4)) return false;
            int frames = dataLength / (bytesPer * channels);
            if (frames < 1) return false;
            samples = new float[frames];
            int o = dataAt;
            for (int i = 0; i < frames; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channels; c++, o += bytesPer)
                {
                    if (format == 3) sum += BitConverter.ToSingle(file, o);
                    else if (bytesPer == 1) sum += (file[o] - 128) / 128f;
                    else if (bytesPer == 2) sum += unchecked((short)(file[o] | (file[o + 1] << 8))) / 32768f;
                    else if (bytesPer == 3) sum += (file[o] | (file[o + 1] << 8) | (unchecked((sbyte)file[o + 2]) << 16)) / 8388608f;
                    else sum += GetInt(file, o) / 2147483648f;
                }
                samples[i] = sum / channels;
            }
            return true;
        }

        static bool HasTag(byte[] w, int at, string tag)
        {
            if (at + tag.Length > w.Length) return false;
            for (int i = 0; i < tag.Length; i++) if (w[at + i] != (byte)tag[i]) return false;
            return true;
        }

        static int GetInt(byte[] w, int at) { return w[at] | (w[at + 1] << 8) | (w[at + 2] << 16) | (w[at + 3] << 24); }

        static int GetShort(byte[] w, int at) { return w[at] | (w[at + 1] << 8); }

        static void PutAscii(byte[] w, int at, string text)
        {
            for (int i = 0; i < text.Length; i++) w[at + i] = (byte)text[i];
        }

        static void PutInt(byte[] w, int at, int value)
        {
            w[at] = (byte)(value & 0xFF);
            w[at + 1] = (byte)((value >> 8) & 0xFF);
            w[at + 2] = (byte)((value >> 16) & 0xFF);
            w[at + 3] = (byte)((value >> 24) & 0xFF);
        }

        static void PutShort(byte[] w, int at, int value)
        {
            w[at] = (byte)(value & 0xFF);
            w[at + 1] = (byte)((value >> 8) & 0xFF);
        }
    }
}
