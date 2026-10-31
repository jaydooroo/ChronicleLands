using Godot;

namespace ChronicleLands;

/// <summary>
/// Background music, composed and synthesised in code at startup (on a worker thread) so the game ships without
/// audio files. Three looping pieces: a pentatonic peace theme for the early ages, a piano-and-strings theme for the
/// later ones, and a war theme of drums, low strings and brass. <see cref="SetMood"/> crossfades between them.
/// Every piece is a whole number of bars, and reverb tails are wrapped round to the start, so the loops are seamless.
/// </summary>
public partial class Music : Node
{
    public enum Mood { PeaceAncient, PeaceModern, War }

    const int Rate = 22050;
    const float Volume = -15;

    readonly Dictionary<Mood, AudioStreamWav> tracks = [];
    readonly AudioStreamPlayer[] players = new AudioStreamPlayer[2];
    int current;
    Mood? playing;
    Mood wanted = Mood.PeaceAncient;
    bool enabled = true;

    public override void _Ready()
    {
        for (int i = 0; i < 2; i++)
        {
            players[i] = new AudioStreamPlayer { VolumeDb = -80 };
            AddChild(players[i]);
        }
        // Composing takes a moment; do it off the main thread and start playing when it is ready.
        Task.Run(() =>
        {
            var built = new Dictionary<Mood, float[]>
            {
                [Mood.PeaceAncient] = PeaceAncient(),
                [Mood.PeaceModern] = PeaceModern(),
                [Mood.War] = War(),
            };
            Callable.From(() =>
            {
                foreach (var (mood, samples) in built) tracks[mood] = Wav(samples);
            }).CallDeferred();
        });
    }

    /// <summary>Composes every piece and saves it as a WAV file in <paramref name="dir"/>, for listening outside the game.</summary>
    public static void ExportAll(string dir)
    {
        DirAccess.MakeDirRecursiveAbsolute(dir);
        Wav(PeaceAncient()).SaveToWav(dir + "/peace_ancient.wav");
        Wav(PeaceModern()).SaveToWav(dir + "/peace_modern.wav");
        Wav(War()).SaveToWav(dir + "/war.wav");
    }

    public void SetEnabled(bool on)
    {
        enabled = on;
        foreach (var p in players) p.StreamPaused = !on;
    }

    public void SetMood(Mood mood) => wanted = mood;

    public override void _Process(double delta)
    {
        if (!enabled || tracks.Count == 0) return;
        if (playing != wanted && tracks.TryGetValue(wanted, out var next))
        {
            // The old piece fades out on one player while the new one fades in on the other.
            current = 1 - current;
            players[current].Stream = next;
            players[current].VolumeDb = -40;
            players[current].Play();
            playing = wanted;
        }
        float step = (float)delta * 12; // about three seconds for a full crossfade
        var on = players[current];
        var off = players[1 - current];
        on.VolumeDb = Mathf.MoveToward(on.VolumeDb, Volume, step);
        if (off.Playing)
        {
            off.VolumeDb = Mathf.MoveToward(off.VolumeDb, -60, step);
            if (off.VolumeDb <= -59) off.Stop();
        }
    }

    // ---------------------------------------------------------------- the pieces

    static double Midi(int note) => 440 * Math.Pow(2, (note - 69) / 12.0);

    /// <summary>The early ages: a drone on D and A, a plucked pentatonic melody that answers itself, a soft hand drum.</summary>
    static float[] PeaceAncient()
    {
        const double bpm = 72;
        double beat = 60 / bpm;
        var song = new Song(8 * 4 * beat);
        int[] scale = [62, 64, 67, 69, 72, 74, 76]; // D pentatonic (dorian colour)
        song.Pad([50, 57], 0, 8 * 4 * beat, 0.07);   // the drone
        song.Pad([45, 52], 0, 8 * 4 * beat, 0.04);
        var rng = new Random(17);
        // A two-bar phrase, played, answered a step lower, played again with a new ending.
        var phrase = new List<(double at, int degree, double len)>();
        double t = 0;
        int deg = 3;
        while (t < 8 * beat - 0.01)
        {
            double len = rng.NextDouble() < 0.35 ? beat * 0.5 : beat;
            if (rng.NextDouble() < 0.2) { t += len; continue; } // a breath
            deg = Math.Clamp(deg + rng.Next(-2, 3), 0, scale.Length - 1);
            phrase.Add((t, deg, len));
            t += len;
        }
        for (int rep = 0; rep < 4; rep++)
        {
            double start = rep * 8 * beat;
            int shift = rep == 1 ? -1 : rep == 3 ? 1 : 0;
            foreach (var (at, d, len) in phrase)
            {
                bool lastNote = at > 7 * beat;
                int note = scale[Math.Clamp(d + shift, 0, scale.Length - 1)];
                if (rep == 3 && lastNote) note = 62; // come home to D
                song.Pluck(note, start + at, 1.6, 0.28);
            }
        }
        for (int b = 0; b < 32; b++)
        {
            song.Drum(start: b * beat, pitch: 140, gain: b % 4 == 0 ? 0.22 : 0.09);
            if (b % 2 == 1) song.Drum(start: b * beat + beat * 0.5, pitch: 220, gain: 0.05);
        }
        return song.Render();
    }

    /// <summary>The later ages: G – D – Em – C twice, piano arpeggios over strings, and a singing melody on top.</summary>
    static float[] PeaceModern()
    {
        const double bpm = 84;
        double beat = 60 / bpm, bar = 4 * beat;
        var song = new Song(8 * bar);
        int[][] chords = [[55, 59, 62], [50, 54, 57], [52, 55, 59], [48, 52, 55]];
        for (int b = 0; b < 8; b++)
        {
            var c = chords[b % 4];
            song.Pad([c[0] - 12, c[0], c[1], c[2]], b * bar, bar, 0.05);
            int[] arp = [c[0], c[1], c[2], c[1] + 12, c[2], c[1], c[2] + 12, c[1]];
            for (int k = 0; k < 8; k++) song.Piano(arp[k] + 12, b * bar + k * beat * 0.5, 1.4, 0.13);
        }
        int[] tune = [74, 76, 74, 71, 69, 71, 74, 79, 78, 76, 74, 71, 72, 71, 69, 67];
        double[] lens = [1, 0.5, 0.5, 2, 1, 1, 1, 1, 1, 0.5, 0.5, 2, 1, 1, 1, 1];
        double at = 0;
        for (int k = 0; k < tune.Length; k++)
        {
            song.Piano(tune[k], 2 * bar + at * beat, 2.2, 0.2);
            at += lens[k];
            if (at >= 16) break;
        }
        return song.Render();
    }

    /// <summary>War: drums on every beat with rolls between, low strings driving eighth notes, a brass call over A – A – F – G.</summary>
    static float[] War()
    {
        const double bpm = 104;
        double beat = 60 / bpm, bar = 4 * beat;
        var song = new Song(8 * bar);
        int[] roots = [45, 45, 41, 43, 45, 45, 41, 43];
        for (int b = 0; b < 8; b++)
        {
            int r = roots[b];
            song.Pad([r, r + 7, r + 12], b * bar, bar, 0.05);
            for (int k = 0; k < 8; k++) song.Bow(r - 12, b * bar + k * beat * 0.5, beat * 0.45, k % 2 == 0 ? 0.16 : 0.1);
            for (int k = 0; k < 4; k++)
            {
                song.Drum(b * bar + k * beat, pitch: 60, gain: k % 2 == 0 ? 0.42 : 0.28);
                if (k == 3) for (int roll = 0; roll < 4; roll++) song.Drum(b * bar + (k + roll * 0.25) * beat, pitch: 190, gain: 0.08 + roll * 0.03);
            }
        }
        // The brass call: a short rising figure, then a longer answer in the second half.
        int[] call = [57, 57, 60, 57, 55, 57];
        double[] callAt = [0, 0.75, 1, 2, 3, 3.5];
        for (int rep = 0; rep < 4; rep++)
            for (int k = 0; k < call.Length; k++)
                song.Brass(call[k] + (rep % 2 == 1 ? 3 : 0), rep * 2 * bar + callAt[k] * beat, beat * (k == call.Length - 1 ? 1.5 : 0.6), 0.16);
        int[] answer = [69, 72, 74, 72, 69, 67, 69];
        for (int k = 0; k < answer.Length; k++) song.Brass(answer[k], 4 * bar + k * beat * 2, beat * 1.8, 0.12);
        return song.Render();
    }

    // ---------------------------------------------------------------- a tiny synthesiser

    /// <summary>A loop of fixed length that instruments write into; anything ringing past the end wraps to the start.</summary>
    sealed class Song(double seconds)
    {
        readonly int length = (int)(seconds * Rate);
        readonly float[] buffer = new float[(int)(seconds * Rate)];

        void Add(int i, double v) => buffer[((i % length) + length) % length] += (float)v;

        /// <summary>A plucked string (Karplus–Strong): a burst of noise in a tuned delay line that softens as it rings.</summary>
        public void Pluck(int note, double start, double ring, double gain)
        {
            int period = Math.Max(2, (int)(Rate / Midi(note)));
            var line = new float[period];
            var r = new Random(note * 31 + (int)(start * 100));
            for (int k = 0; k < period; k++) line[k] = (float)(r.NextDouble() * 2 - 1);
            // Smooth the burst first, so the string sounds warm rather than scratchy.
            for (int pass = 0; pass < 3; pass++)
                for (int k = 0; k < period; k++) line[k] = (line[k] + line[(k + 1) % period]) * 0.5f;
            int s0 = (int)(start * Rate), n = (int)(ring * Rate);
            for (int i = 0; i < n; i++)
            {
                int k = i % period, k2 = (i + 1) % period;
                float v = line[k];
                line[k] = (line[k] + line[k2]) * 0.4985f;
                double env = Math.Min(1, i / 60.0) * Math.Min(1, (n - i) / 400.0); // no click at either end
                Add(s0 + i, v * gain * env);
            }
        }

        /// <summary>A soft piano: a few harmonics that die away, the upper ones faster.</summary>
        public void Piano(int note, double start, double ring, double gain)
        {
            double f = Midi(note);
            int s0 = (int)(start * Rate), n = (int)(ring * Rate);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                double v = Math.Sin(Math.Tau * f * t) * Math.Exp(-t * 2.2)
                         + 0.4 * Math.Sin(Math.Tau * f * 2 * t) * Math.Exp(-t * 4)
                         + 0.15 * Math.Sin(Math.Tau * f * 3.01 * t) * Math.Exp(-t * 6);
                Add(s0 + i, v * gain * Math.Min(1, t * 400));
            }
        }

        /// <summary>Sustained strings: several slightly detuned voices swelling in and out over the span.</summary>
        public void Pad(int[] notes, double start, double span, double gain)
        {
            int s0 = (int)(start * Rate), n = (int)(span * Rate);
            // A drone that lasts the whole loop never fades, and is tuned to complete whole cycles so the loop is seamless.
            bool drone = s0 == 0 && n >= length;
            foreach (int note in notes)
            {
                double f = drone ? Math.Round(Midi(note) * seconds) / seconds : Midi(note);
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)Rate, env = drone ? 1 : Math.Min(1, Math.Min(t / 0.25, (span - t) / 0.25));
                    double v = 0;
                    foreach (double detune in new[] { 0.997, 1.0, 1.003 })
                        for (int h = 1; h <= 4; h++) v += Math.Sin(Math.Tau * f * detune * h * t) / (h * h);
                    Add(s0 + i, v / 3 * gain * Math.Max(0, env));
                }
            }
        }

        /// <summary>A short bowed note for driving rhythms.</summary>
        public void Bow(int note, double start, double len, double gain)
        {
            double f = Midi(note);
            int s0 = (int)(start * Rate), n = (int)(len * Rate);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, env = Math.Min(1, t / 0.02) * Math.Max(0, 1 - t / len);
                double v = 0;
                for (int h = 1; h <= 6; h++) v += Math.Sin(Math.Tau * f * h * t) / h;
                Add(s0 + i, v * 0.5 * gain * env);
            }
        }

        /// <summary>Brass: bright harmonics that open up after the attack.</summary>
        public void Brass(int note, double start, double len, double gain)
        {
            double f = Midi(note);
            int s0 = (int)(start * Rate), n = (int)((len + 0.15) * Rate);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                double env = Math.Min(1, t / 0.05) * (t < len ? 1 : Math.Max(0, 1 - (t - len) / 0.15));
                double bright = Math.Min(1, t / 0.12);
                double v = 0;
                for (int h = 1; h <= 7; h++) v += Math.Sin(Math.Tau * f * h * t) / h * (h == 1 ? 1 : bright);
                Add(s0 + i, v * 0.4 * gain * env);
            }
        }

        /// <summary>A drum: a falling pitch with a puff of noise.</summary>
        public void Drum(double start, double pitch, double gain)
        {
            int s0 = (int)(start * Rate), n = (int)(0.5 * Rate);
            var r = new Random((int)(start * 1000) + (int)pitch);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate;
                double f = pitch * (1 + Math.Exp(-t * 30));
                double v = Math.Sin(Math.Tau * f * t) * Math.Exp(-t * 7) + (r.NextDouble() * 2 - 1) * 0.3 * Math.Exp(-t * 40);
                Add(s0 + i, v * gain);
            }
        }

        /// <summary>Adds a little room (two feedback echoes that also wrap round the loop), then evens out the level.</summary>
        public float[] Render()
        {
            foreach (var (delay, fb) in new[] { (0.113, 0.32), (0.171, 0.25) })
            {
                int d = (int)(delay * Rate);
                for (int pass = 0; pass < 2; pass++) // twice round, so the echo tail carries over the loop point
                    for (int i = 0; i < length; i++) buffer[i] += buffer[((i - d) % length + length) % length] * (float)fb * (pass == 0 ? 1 : 0.3f);
            }
            float peak = buffer.Max(Math.Abs);
            if (peak > 0) for (int i = 0; i < length; i++) buffer[i] = buffer[i] / peak * 0.8f;
            return buffer;
        }
    }

    static AudioStreamWav Wav(float[] samples)
    {
        var data = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = (short)(Math.Clamp(samples[i], -1f, 1f) * 32000);
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopBegin = 0, LoopEnd = samples.Length,
        };
    }
}
