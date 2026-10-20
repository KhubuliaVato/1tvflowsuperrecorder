using System;
using System.IO;
using System.Media;

// მოკლე სიგნალები: უკუთვლა / ჩაწერის დაწყება / გაჩერება.
// WAV მეხსიერებაში გენერირდება — გარე ფაილები არ სჭირდება.
public static class Sfx
{
    private static readonly SoundPlayer? _tick = Make(660, 70, 0.30);
    private static readonly SoundPlayer? _go   = Make(988, 150, 0.35);
    private static readonly SoundPlayer? _stop = Make(523, 210, 0.35);

    public static void Tick() => Play(_tick);
    public static void Go()   => Play(_go);
    public static void Stop() => Play(_stop);

    private static void Play(SoundPlayer? p)
    {
        try { p?.Play(); } catch { }
    }

    private static SoundPlayer? Make(double freq, int ms, double volume)
    {
        try
        {
            const int sr = 44100;
            int n = sr * ms / 1000;
            using var ms2 = new MemoryStream();
            using (var w = new BinaryWriter(ms2, System.Text.Encoding.ASCII, leaveOpen: true))
            {
                int dataLen = n * 2;
                w.Write("RIFF".ToCharArray()); w.Write(36 + dataLen);
                w.Write("WAVE".ToCharArray());
                w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(sr); w.Write(sr * 2); w.Write((short)2); w.Write((short)16);
                w.Write("data".ToCharArray()); w.Write(dataLen);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / n;
                    double env = Math.Sin(Math.PI * Math.Min(1.0, t * 1.0));   // რბილი დაწყება/დასრულება
                    double v = Math.Sin(2 * Math.PI * freq * i / sr) * env * volume;
                    w.Write((short)(v * short.MaxValue));
                }
            }
            ms2.Position = 0;
            var player = new SoundPlayer(new MemoryStream(ms2.ToArray()));
            player.Load();
            return player;
        }
        catch { return null; }
    }
}
