using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

// ============================================================
// ვიდეოსთან მუშაობა Windows-ის საკუთარი საშუალებებით:
// კადრის ამოღება და დასაწყისის / ბოლოს მოჭრა. ორიგინალი ფაილი არ იცვლება.
// ============================================================
public sealed class VideoSource
{
    private readonly StorageFile _file;
    private readonly MediaComposition _composition;

    public TimeSpan Duration { get; }

    private VideoSource(StorageFile file, MediaComposition composition, TimeSpan duration)
    { _file = file; _composition = composition; Duration = duration; }

    public static async Task<VideoSource> OpenAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
        var clip = await MediaClip.CreateFromFileAsync(file);
        var composition = new MediaComposition();
        composition.Clips.Add(clip);
        return new VideoSource(file, composition, clip.OriginalDuration);
    }

    /// <summary>კადრი მითითებულ დროს; width/height — მაქსიმალური ზომა (0 = ორიგინალის პროპორციით).</summary>
    public async Task<Bitmap> FrameAsync(TimeSpan at, int width, int height)
    {
        // ბოლო მილიწამებზე კადრი შეიძლება აღარ არსებობდეს
        var last = Duration - TimeSpan.FromMilliseconds(80);
        if (at > last) at = last;
        if (at < TimeSpan.Zero) at = TimeSpan.Zero;

        using var image = await _composition.GetThumbnailAsync(at, width, height, VideoFramePrecision.NearestFrame);
        using var stream = image.AsStreamForRead();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        memory.Position = 0;
        using var decoded = new Bitmap(memory);
        return new Bitmap(decoded);           // ნაკადისგან დამოუკიდებელი ასლი
    }

    /// <summary>ინახავს [from, to] მონაკვეთს ახალ ფაილად. progress: 0..100.</summary>
    public async Task TrimAsync(TimeSpan from, TimeSpan to, string outputPath,
                                IProgress<double>? progress, CancellationToken cancel)
    {
        if (to - from < TimeSpan.FromMilliseconds(200)) throw new InvalidOperationException("მონაკვეთი ძალიან მოკლეა");

        var clip = await MediaClip.CreateFromFileAsync(_file);
        clip.TrimTimeFromStart = from;
        clip.TrimTimeFromEnd = Duration - to > TimeSpan.Zero ? Duration - to : TimeSpan.Zero;
        var composition = new MediaComposition();
        composition.Clips.Add(clip);

        var profile = await MediaEncodingProfile.CreateFromFileAsync(_file);   // იგივე ზომა და ხარისხი

        string folderPath = Path.GetDirectoryName(Path.GetFullPath(outputPath))!;
        var folder = await StorageFolder.GetFolderFromPathAsync(folderPath);
        var output = await folder.CreateFileAsync(Path.GetFileName(outputPath), CreationCollisionOption.FailIfExists);
        bool done = false;
        try
        {
            var render = composition.RenderToFileAsync(output, MediaTrimmingPreference.Precise, profile);
            var result = await render.AsTask(cancel, new Progress<double>(p => progress?.Report(p)));
            if (result != TranscodeFailureReason.None)
                throw new InvalidOperationException("Windows-მა ვიდეო ვერ დაამუშავა: " + result);
            done = true;
        }
        finally
        {
            // გაუქმებისას ან შეცდომისას ნახევრად ჩაწერილი ფაილი არ უნდა დარჩეს
            if (!done)
                try { File.Delete(outputPath); }
                catch (Exception ex) { AppLog.Write("VideoSource.TrimAsync cleanup", ex); }
        }
    }
}
