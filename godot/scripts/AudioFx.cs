using Chronicle.Sim.Chronicle;
using Godot;

namespace ChronicleLands;

/// <summary>
/// Sound effects and a quiet ambient pad, synthesised at startup so the game ships without audio files.
/// Each sound is rate-limited, so 10× speed doesn't turn into noise.
/// </summary>
public partial class AudioFx : Node
{
    const int Rate = 22050;

    readonly Dictionary<string, AudioStreamWav> sounds = [];
    readonly Dictionary<string, double> lastPlayed = [];
    readonly List<AudioStreamPlayer> voices = [];
    AudioStreamPlayer ambient = null!;
    double clock;
    int nextVoice;

    public bool Enabled { get; private set; } = true;

    public override void _Ready()
    {
        sounds["clash"] = Wav(Clash());
        sounds["horn"] = Wav(Horn());
        sounds["fanfare"] = Wav(Arpeggio([523.25, 659.25, 783.99, 1046.5], 0.13, 0.55));
        sounds["chime"] = Wav(Arpeggio([880, 1318.5], 0.09, 0.7));
        sounds["drum"] = Wav(Drum());
        sounds["dark"] = Wav(Chord([110, 130.8, 164.8], 1.4, 0.35));
        sounds["bless"] = Wav(Arpeggio([659.25, 783.99, 987.77, 1318.5], 0.08, 0.45));
        sounds["earth"] = Wav(Rumble());
        sounds["click"] = Wav(Arpeggio([660], 0.0, 0.06));

        for (int i = 0; i < 8; i++)
        {
            var p = new AudioStreamPlayer();
            AddChild(p);
            voices.Add(p);
        }
        var pad = Wav(AmbientPad(), loop: true);
        ambient = new AudioStreamPlayer { Stream = pad, VolumeDb = -20 };
        AddChild(ambient);
        ambient.Play();
    }

    public override void _Process(double delta) => clock += delta;

    public void SetEnabled(bool on)
    {
        Enabled = on;
        ambient.StreamPaused = !on;
        if (!on) foreach (var v in voices) v.Stop();
    }

    public void Play(string key, float volumeDb = -6, double minGap = 0.25)
    {
        if (!Enabled || !sounds.TryGetValue(key, out var stream)) return;
        if (lastPlayed.TryGetValue(key, out double t) && clock - t < minGap) return;
        lastPlayed[key] = clock;
        var v = voices[nextVoice++ % voices.Count];
        v.Stream = stream;
        v.VolumeDb = volumeDb;
        v.PitchScale = 0.94f + (float)(Random.Shared.NextDouble() * 0.12);
        v.Play();
    }

    public void OnEvent(SimEvent e)
    {
        switch (e.Type)
        {
            case EventType.WarDeclared: Play("horn", -8, 0.8); break;
            case EventType.EraFirst: Play("fanfare", -6, 1.0); break;
            case EventType.EraEntered: Play("chime", -14, 0.6); break;
            case EventType.AllianceFormed or EventType.AllianceJoined: Play("chime", -9, 0.6); break;
            case EventType.NationFell or EventType.Collapse: Play("drum", -6, 0.8); break;
            case EventType.CityCaptured when e.Flag: Play("drum", -10, 0.6); break;
        }
    }

    public void OnCue(VisualCue cue)
    {
        if (cue.Kind == CueKind.Battle) Play("clash", -12, 0.18);
        else if (cue.Kind == CueKind.Death) Play("clash", -18, 0.12);
    }

    // ---------------------------------------------------------------- synthesis

    static AudioStreamWav Wav(float[] samples, bool loop = false)
    {
        var data = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = (short)(Math.Clamp(samples[i], -1f, 1f) * 32000);
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        var wav = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data };
        if (loop) { wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward; wav.LoopBegin = 0; wav.LoopEnd = samples.Length; }
        return wav;
    }

    static float Envelope(double t, double attack, double length) =>
        (float)(t < attack ? t / attack : Math.Max(0, 1 - (t - attack) / Math.Max(0.001, length - attack)));

    static float[] Clash()
    {
        int n = (int)(Rate * 0.35);
        var s = new float[n];
        var r = new Random(7);
        float lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            float noise = (float)(r.NextDouble() * 2 - 1);
            lp += (noise - lp) * 0.35f;
            float ring = (float)(Math.Sin(t * Mathf.Tau * 1870) * 0.5 + Math.Sin(t * Mathf.Tau * 2730) * 0.3);
            s[i] = (lp * 0.7f + ring * (float)Math.Exp(-t * 18)) * (float)Math.Exp(-t * 14);
        }
        return s;
    }

    static float[] Horn()
    {
        int n = (int)(Rate * 1.3);
        var s = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double f = t < 0.45 ? 110 : 146.8;
            double v = 0;
            for (int h = 1; h <= 6; h++) v += Math.Sin(t * Mathf.Tau * f * h) / h;
            s[i] = (float)(v * 0.35) * Envelope(t, 0.08, 1.3);
        }
        return s;
    }

    static float[] Drum()
    {
        int n = (int)(Rate * 0.9);
        var s = new float[n];
        var r = new Random(3);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double f = 70 * Math.Exp(-t * 2.5) + 40;
            s[i] = (float)(Math.Sin(t * Mathf.Tau * f) * Math.Exp(-t * 5) + (r.NextDouble() * 2 - 1) * 0.15 * Math.Exp(-t * 30));
        }
        return s;
    }

    static float[] Rumble()
    {
        int n = (int)(Rate * 0.4);
        var s = new float[n];
        var r = new Random(11);
        float lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            lp += ((float)(r.NextDouble() * 2 - 1) - lp) * 0.04f;
            s[i] = lp * 2.2f * Envelope(t, 0.03, 0.4);
        }
        return s;
    }

    static float[] Arpeggio(double[] notes, double step, double ring)
    {
        double total = step * (notes.Length - 1) + ring;
        int n = (int)(Rate * total);
        var s = new float[n];
        for (int k = 0; k < notes.Length; k++)
        {
            int start = (int)(Rate * step * k);
            for (int i = start; i < n; i++)
            {
                double t = (i - start) / (double)Rate;
                if (t > ring) break;
                double tri = 2 / Math.PI * Math.Asin(Math.Sin(t * Mathf.Tau * notes[k]));
                s[i] += (float)(tri * 0.28 * Math.Exp(-t * 6 / ring));
            }
        }
        return s;
    }

    static float[] Chord(double[] notes, double length, double gain)
    {
        int n = (int)(Rate * length);
        var s = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double v = notes.Sum(f => Math.Sin(t * Mathf.Tau * f));
            s[i] = (float)(v / notes.Length * gain) * Envelope(t, 0.15, length);
        }
        return s;
    }

    /// <summary>A 16-second loop of two slow chords. Every frequency completes whole cycles over the loop, so it repeats without a click.</summary>
    static float[] AmbientPad()
    {
        const double length = 16;
        int n = (int)(Rate * length);
        var s = new float[n];
        double Snap(double f) => Math.Round(f * length) / length;
        double[] a = [Snap(220), Snap(261.63), Snap(329.63), Snap(392)];
        double[] b = [Snap(196), Snap(246.94), Snap(293.66), Snap(349.23)];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double mixB = 0.5 - 0.5 * Math.Cos(t / length * Mathf.Tau); // fades from chord A to B and back
            double va = a.Sum(f => Math.Sin(t * Mathf.Tau * f)), vb = b.Sum(f => Math.Sin(t * Mathf.Tau * f));
            double shimmer = 0.85 + 0.15 * Math.Sin(t / length * Mathf.Tau * 4);
            s[i] = (float)((va * (1 - mixB) + vb * mixB) / 4 * 0.22 * shimmer);
        }
        return s;
    }
}
