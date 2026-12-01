using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

// ============================================================
// ფრაგმენტული MP4 → ჩვეულებრივი MP4, გადაკოდირების გარეშე (კადრები უცვლელად გადადის).
//
// "ჩანაწერის დაცვა" ფაილს ფრაგმენტებად წერს, რომ გათიშვისას არ დაიკარგოს. მაგრამ
// Windows-ის წამკითხველი ასეთ ფაილს ზოგჯერ შუაში "ჭრის" (გამოსახულება ჩერდება, ხმა გრძელდება),
// ზოგ სამონტაჟო პროგრამასაც უჭირს. ამიტომ ნორმალურად დასრულებული ჩანაწერი აქ გადაიწყობა.
//
// ⚠ ორიგინალს არ ვეხებით, სანამ ახალი ფაილი ბოლომდე არ ჩაიწერება: ნებისმიერი შეცდომისას
//   ან გაუქმებისას რჩება ის, რაც იყო.
// ============================================================
public static class Mp4Finalizer
{
    public const string TempSuffix = ".saving";
    private const uint NotSyncSample = 0x10000;

    private struct Sample { public long Offset; public int Size; public uint Duration; public int Shift; public bool Sync; }

    private sealed class Track
    {
        public readonly List<Sample> Samples = new();
        public readonly List<(int First, int Count)> Chunks = new();   // წყაროს ერთი ფრაგმენტი = ერთი ნაჭერი
        public long Clock;
        public uint DefaultDuration, DefaultSize, DefaultFlags;        // trex
        public long[] ChunkOffsets = Array.Empty<long>();
    }

    private sealed record Atom(string Type, byte[] Data, int Start, int Header, int Length)
    {
        public int Body => Start + Header;
        public int End => Start + Length;
        public byte[] Raw() => Data[Start..End];
    }

    /// <summary>true — ფაილი გადაეწყო; false — ფრაგმენტული არ იყო ან ვერ მოხერხდა (ორიგინალი უცვლელია).</summary>
    /// <param name="recover">გათიშვით შეწყვეტილი ფაილის აღდგენა: ბოლო, ნახევრად დაწერილი ნაჭერი იჭრება.
    /// ნორმალურად დასრულებულ ფაილზე false — იქ ნებისმიერი დაზიანება შეცდომაა.</param>
    public static bool Finalize(string path, Action<double>? progress = null, CancellationToken cancel = default,
                                bool recover = false)
    {
        string temp = path + TempSuffix;
        try
        {
            using (var input = OpenWhenFree(path, cancel))
            {
                var (ftyp, moov, tracks, order) = Read(input, cancel, recover);
                if (moov == null || ftyp == null || order.Count == 0) return false;      // ჩვეულებრივი MP4
                CheckSpace(path, input.Length);
                using var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
                Write(input, output, ftyp, moov, tracks, order, progress, cancel);
                output.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception ex) { AppLog.Write("Mp4Finalizer", ex); return false; }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) { AppLog.Write("Mp4Finalizer cleanup", ex); }
        }
    }

    // რეკორდერს ფაილი შეიძლება წამით კიდევ ეკავოს
    private static FileStream OpenWhenFree(string path, CancellationToken cancel)
    {
        for (int attempt = 0; ; attempt++)
        {
            cancel.ThrowIfCancellationRequested();
            try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16); }
            catch (IOException) when (attempt < 50) { Thread.Sleep(150); }
        }
    }

    private static void CheckSpace(string path, long needed)
    {
        long free;
        try { free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace; }
        catch { return; }           // ქსელური გზა — ვცდით; არ ეყო ადგილი, ორიგინალი რჩება
        if (free < needed + (50L << 20)) throw new IOException("დისკზე ადგილი არ ყოფნის ფაილის გადასაწყობად");
    }

    // ---------------- კითხვა ----------------
    private static (byte[]? Ftyp, Atom? Moov, Dictionary<uint, Track> Tracks, List<(Track, int)> Order)
        Read(FileStream input, CancellationToken cancel, bool recover)
    {
        byte[]? ftyp = null;
        Atom? moov = null;
        var tracks = new Dictionary<uint, Track>();
        var order = new List<(Track, int)>();       // ნაჭრები იმავე მიმდევრობით, როგორც წყაროში
        long length = input.Length, position = 0;
        var head = new byte[16];
        // ფრაგმენტის აღწერა (moof) მხოლოდ მაშინ ითვლება, როცა მისი მონაცემები (mdat) მთლიანად ადგილზეა
        (Atom Atom, long At)? pending = null;

        while (position + 8 <= length)
        {
            cancel.ThrowIfCancellationRequested();
            input.Position = position;
            input.ReadExactly(head, 0, 8);
            long size = U32(head, 0);
            string type = Encoding.ASCII.GetString(head, 4, 4);
            int header = 8;
            if (size == 1)
            {
                if (recover && position + 16 > length) break;
                input.ReadExactly(head, 8, 8); size = (long)U64(head, 8); header = 16;
            }
            if (size == 0) size = length - position;
            if (size < header || position + size > length)
            {
                if (recover) break;
                throw new InvalidDataException($"დაზიანებული ბლოკი: {type}");
            }

            if (type is "ftyp" or "moov" or "moof")
            {
                if (size > 64 << 20) throw new InvalidDataException($"მოულოდნელად დიდი ბლოკი: {type}");
                var data = new byte[size];
                input.Position = position;
                input.ReadExactly(data);
                var atom = new Atom(type, data, 0, header, (int)size);
                if (type == "ftyp") ftyp = data;
                else if (type == "moov")
                {
                    moov = atom;
                    foreach (var trex in Children(Find(atom, "mvex")))
                    {
                        if (trex.Type != "trex") continue;
                        var track = Get(tracks, U32(trex.Data, trex.Body + 4));
                        track.DefaultDuration = U32(trex.Data, trex.Body + 12);
                        track.DefaultSize     = U32(trex.Data, trex.Body + 16);
                        track.DefaultFlags    = U32(trex.Data, trex.Body + 20);
                    }
                }
                else pending = (atom, position);
            }
            else if (type == "mdat" && pending is var (fragment, at))
            {
                ReadFragment(fragment, at, position + size, tracks, order);
                pending = null;
            }
            position += size;
        }
        if (pending != null && !recover) throw new InvalidDataException("ბოლო ფრაგმენტს მონაცემები აკლია");
        return (ftyp, moov, tracks, order);
    }

    private static Track Get(Dictionary<uint, Track> tracks, uint id)
    {
        if (!tracks.TryGetValue(id, out var track)) tracks[id] = track = new Track();
        return track;
    }

    private static void ReadFragment(Atom moof, long moofAt, long fileLength,
                                     Dictionary<uint, Track> tracks, List<(Track, int)> order)
    {
        long previousEnd = moofAt;
        foreach (var traf in Children(moof))
        {
            if (traf.Type != "traf") continue;
            Track? track = null;
            long baseOffset = previousEnd, next = previousEnd;
            uint duration = 0, size = 0, flags = 0;

            foreach (var box in Children(traf))
            {
                var d = box.Data;
                int at = box.Body;
                uint f = U32(d, at) & 0xFFFFFF;
                if (box.Type == "tfhd")
                {
                    track = Get(tracks, U32(d, at + 4));
                    int o = at + 8;
                    if ((f & 0x01) != 0) { baseOffset = (long)U64(d, o); o += 8; }
                    else if ((f & 0x020000) != 0) baseOffset = moofAt;
                    if ((f & 0x02) != 0) o += 4;
                    duration = (f & 0x08) != 0 ? U32(d, o) : track.DefaultDuration; if ((f & 0x08) != 0) o += 4;
                    size     = (f & 0x10) != 0 ? U32(d, o) : track.DefaultSize;     if ((f & 0x10) != 0) o += 4;
                    flags    = (f & 0x20) != 0 ? U32(d, o) : track.DefaultFlags;
                    next = baseOffset;
                }
                else if (box.Type == "tfdt" && track != null)
                {
                    long start = d[at] == 1 ? (long)U64(d, at + 4) : U32(d, at + 4);
                    // დროში ნახვრეტი (მაგ. პაუზის შემდეგ) — წინა კადრი გრძელდება, რომ ხმა და სურათი არ აცდეს
                    if (track.Samples.Count > 0)
                    {
                        var last = track.Samples[^1];
                        long stretched = last.Duration + (start - track.Clock);
                        if (stretched > 0 && stretched <= uint.MaxValue)
                        {
                            last.Duration = (uint)stretched;
                            track.Samples[^1] = last;
                            track.Clock = start;
                        }
                    }
                }
                else if (box.Type == "trun" && track != null)
                {
                    int count = checked((int)U32(d, at + 4));
                    int o = at + 8;
                    if ((f & 0x001) != 0) { next = baseOffset + (int)U32(d, o); o += 4; }
                    uint? first = null;
                    if ((f & 0x004) != 0) { first = U32(d, o); o += 4; }
                    if (count == 0) continue;
                    int start = track.Samples.Count;
                    for (int i = 0; i < count; i++)
                    {
                        var sample = new Sample { Offset = next, Duration = duration };
                        uint sampleSize = size, sampleFlags = i == 0 && first != null ? first.Value : flags;
                        if ((f & 0x100) != 0) { sample.Duration = U32(d, o); o += 4; }
                        if ((f & 0x200) != 0) { sampleSize = U32(d, o); o += 4; }
                        if ((f & 0x400) != 0) { sampleFlags = U32(d, o); o += 4; }
                        if ((f & 0x800) != 0) { sample.Shift = (int)U32(d, o); o += 4; }
                        sample.Size = checked((int)sampleSize);
                        sample.Sync = (sampleFlags & NotSyncSample) == 0;
                        if (sample.Offset < 0 || sample.Offset + sample.Size > fileLength)
                            throw new InvalidDataException("კადრი ფაილის საზღვარს სცდება");
                        track.Samples.Add(sample);
                        track.Clock += sample.Duration;
                        next += sample.Size;
                    }
                    order.Add((track, track.Chunks.Count));
                    track.Chunks.Add((start, count));
                }
            }
            previousEnd = next;
        }
    }

    // ---------------- ჩაწერა ----------------
    private static void Write(FileStream input, FileStream output, byte[] ftyp, Atom moov,
                              Dictionary<uint, Track> tracks, List<(Track Track, int Chunk)> order,
                              Action<double>? progress, CancellationToken cancel)
    {
        long total = 0;
        foreach (var track in tracks.Values)
        {
            track.ChunkOffsets = new long[track.Chunks.Count];
            foreach (var s in track.Samples) total += s.Size;
        }

        output.Write(ftyp);
        var mdat = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(mdat, 1);                      // 64-ბიტიანი ზომა — დიდი ფაილისთვის
        Encoding.ASCII.GetBytes("mdat", mdat.AsSpan(4));
        BinaryPrimitives.WriteUInt64BigEndian(mdat.AsSpan(8), (ulong)(total + 16));
        output.Write(mdat);

        var buffer = new byte[1 << 20];
        long copied = 0, reported = 0;
        foreach (var (track, chunk) in order)
        {
            cancel.ThrowIfCancellationRequested();
            track.ChunkOffsets[chunk] = output.Position;
            var (first, count) = track.Chunks[chunk];
            // ნაჭრის კადრები წყაროშიც ზედიზედ დევს — ერთიანად ვკოპირებთ
            for (int i = first; i < first + count;)
            {
                long from = track.Samples[i].Offset, run = 0;
                while (i < first + count && track.Samples[i].Offset == from + run) run += track.Samples[i++].Size;
                input.Position = from;
                while (run > 0)
                {
                    int n = (int)Math.Min(run, buffer.Length);
                    input.ReadExactly(buffer, 0, n);
                    output.Write(buffer, 0, n);
                    run -= n; copied += n;
                }
            }
            if (total > 0 && copied - reported > total / 100) { reported = copied; progress?.Invoke((double)copied / total); }
        }
        if (copied != total) throw new InvalidDataException("კადრები სრულად არ გადაიწერა");

        output.Write(BuildMovie(moov, tracks));
        progress?.Invoke(1);
    }

    private static byte[] BuildMovie(Atom moov, Dictionary<uint, Track> tracks)
    {
        var parts = Children(moov).ConvertAll(a => a);
        var header = parts.Find(a => a.Type == "mvhd") ?? throw new InvalidDataException("mvhd ვერ მოიძებნა");
        uint movieScale = U32(header.Data, header.Body + (header.Data[header.Body] == 1 ? 20 : 12));

        long longest = 0;
        var traks = new Dictionary<Atom, byte[]>();
        foreach (var trak in parts)
        {
            if (trak.Type != "trak") continue;
            var tkhd = Need(trak, "tkhd");
            uint id = U32(tkhd.Data, tkhd.Body + (tkhd.Data[tkhd.Body] == 1 ? 20 : 12));
            if (!tracks.TryGetValue(id, out var track)) throw new InvalidDataException("უცნობი ბილიკი");

            var mdia = Need(trak, "mdia");
            var mdhd = Need(mdia, "mdhd");
            uint scale = U32(mdhd.Data, mdhd.Body + (mdhd.Data[mdhd.Body] == 1 ? 20 : 12));
            if (scale == 0) throw new InvalidDataException("ბილიკის დროის ერთეული 0-ია");
            long mediaDuration = 0;
            foreach (var s in track.Samples) mediaDuration += s.Duration;
            long movieDuration = (long)((Int128)mediaDuration * movieScale / scale);
            longest = Math.Max(longest, movieDuration);

            var minf = Need(mdia, "minf");
            var stsd = Need(Need(minf, "stbl"), "stsd");
            byte[] newStbl = Box("stbl", SampleTables(stsd.Raw(), track));
            byte[] newMinf = Rebuild(minf, a => a.Type == "stbl" ? newStbl : a.Raw());
            byte[] newMdia = Rebuild(mdia, a => a.Type == "minf" ? newMinf
                                              : a.Type == "mdhd" ? WithDuration(a, mediaDuration, 16, 24) : a.Raw());
            traks[trak] = Rebuild(trak, a => a.Type == "mdia" ? newMdia
                                           : a.Type == "tkhd" ? WithDuration(a, movieDuration, 20, 28) : a.Raw());
        }

        var result = new List<byte[]>();
        foreach (var part in parts)
        {
            if (part.Type == "mvex") continue;                         // ფრაგმენტულობის ნიშანი აღარ გვჭირდება
            if (part.Type == "trak") result.Add(traks[part]);
            else if (part.Type == "mvhd") result.Add(WithDuration(part, longest, 16, 24));
            else result.Add(part.Raw());
        }
        return Box("moov", result.ToArray());
    }

    private static byte[][] SampleTables(byte[] stsd, Track track)
    {
        var samples = track.Samples;
        var tables = new List<byte[]> { stsd };

        tables.Add(RunTable("stts", 0, samples.Count, i => samples[i].Duration));
        if (samples.Exists(s => s.Shift != 0))
            tables.Add(RunTable("ctts", 1, samples.Count, i => (uint)samples[i].Shift));

        if (samples.Exists(s => !s.Sync))
        {
            var keys = new List<uint>();
            for (int i = 0; i < samples.Count; i++) if (samples[i].Sync) keys.Add((uint)i + 1);
            tables.Add(Table("stss", 0, new[] { (uint)keys.Count }, keys));
        }

        var perChunk = new List<uint>();
        uint entries = 0, previous = 0;
        for (int i = 0; i < track.Chunks.Count; i++)
        {
            uint count = (uint)track.Chunks[i].Count;
            if (count == previous) continue;
            perChunk.Add((uint)i + 1); perChunk.Add(count); perChunk.Add(1);
            previous = count; entries++;
        }
        tables.Add(Table("stsc", 0, new[] { entries }, perChunk));

        var sizes = new List<uint>(samples.Count);
        foreach (var s in samples) sizes.Add((uint)s.Size);
        tables.Add(Table("stsz", 0, new[] { 0u, (uint)samples.Count }, sizes));

        bool large = track.ChunkOffsets.Length > 0 && Array.Exists(track.ChunkOffsets, o => o > uint.MaxValue);
        var offsets = new List<uint>();
        foreach (long o in track.ChunkOffsets)
        {
            if (large) offsets.Add((uint)(o >> 32));
            offsets.Add((uint)o);
        }
        tables.Add(Table(large ? "co64" : "stco", 0, new[] { (uint)track.ChunkOffsets.Length }, offsets));
        return tables.ToArray();
    }

    // ერთნაირი მეზობელი მნიშვნელობები ერთ ჩანაწერად: (რამდენი, მნიშვნელობა)
    private static byte[] RunTable(string type, byte version, int count, Func<int, uint> value)
    {
        var rows = new List<uint>();
        for (int i = 0; i < count;)
        {
            uint v = value(i); int from = i;
            while (i < count && value(i) == v) i++;
            rows.Add((uint)(i - from)); rows.Add(v);
        }
        return Table(type, version, new[] { (uint)(rows.Count / 2) }, rows);
    }

    private static byte[] Table(string type, byte version, uint[] head, List<uint> values)
    {
        var body = new byte[4 + (head.Length + values.Count) * 4];
        body[0] = version;
        int at = 4;
        foreach (uint v in head) { BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(at), v); at += 4; }
        foreach (uint v in values) { BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(at), v); at += 4; }
        return Box(type, body);
    }

    // mvhd / tkhd / mdhd — ხანგრძლივობის ველი; offset-ები ბლოკის შიგთავსის ათვლით (ვერსია 0 / 1)
    private static byte[] WithDuration(Atom atom, long duration, int offset0, int offset1)
    {
        var raw = atom.Raw();
        if (raw[atom.Header] == 1)
            BinaryPrimitives.WriteUInt64BigEndian(raw.AsSpan(atom.Header + offset1), (ulong)duration);
        else
            BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(atom.Header + offset0),
                (uint)Math.Min(duration, uint.MaxValue));
        return raw;
    }

    // ---------------- ბლოკები ----------------
    private static List<Atom> Children(Atom? parent)
    {
        var list = new List<Atom>();
        if (parent == null) return list;
        var d = parent.Data;
        int at = parent.Body;
        while (at + 8 <= parent.End)
        {
            long size = U32(d, at);
            int header = 8;
            if (size == 1) { size = (long)U64(d, at + 8); header = 16; }
            if (size < header || at + size > parent.End) throw new InvalidDataException("დაზიანებული ბლოკი");
            list.Add(new Atom(Encoding.ASCII.GetString(d, at + 4, 4), d, at, header, (int)size));
            at += (int)size;
        }
        return list;
    }

    private static Atom? Find(Atom parent, string type) => Children(parent).Find(a => a.Type == type);
    private static Atom Need(Atom parent, string type) =>
        Find(parent, type) ?? throw new InvalidDataException($"{type} ვერ მოიძებნა");

    private static byte[] Rebuild(Atom parent, Func<Atom, byte[]> child)
    {
        var parts = new List<byte[]>();
        foreach (var a in Children(parent))
            if (a.Type != "edts") parts.Add(child(a));
        return Box(parent.Type, parts.ToArray());
    }

    private static byte[] Box(string type, params byte[][] parts)
    {
        int length = 8;
        foreach (var p in parts) length += p.Length;
        var box = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)length);
        Encoding.ASCII.GetBytes(type, box.AsSpan(4));
        int at = 8;
        foreach (var p in parts) { p.CopyTo(box, at); at += p.Length; }
        return box;
    }

    private static uint U32(byte[] d, long at) => BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan((int)at));
    private static ulong U64(byte[] d, long at) => BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan((int)at));
}
