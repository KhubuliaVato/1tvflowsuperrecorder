using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ScreenRecorderLib;

public class RecorderService
{
    private Recorder? _recorder;
    public bool IsRecording { get; private set; }
    public bool IsPaused { get; private set; }
    /// <summary>ჩაწერა გაჩერდა და ფაილი ჩვეულებრივ MP4-ად გადაეწყობა (IsRecording ჯერ true-ა).</summary>
    public bool IsSaving { get; private set; }
    /// <summary>გადაწყობის პროგრესი 0..1.</summary>
    public double SaveProgress { get; private set; }
    private System.Threading.CancellationTokenSource? _saveCancel;
    private volatile bool _skipSaving;

    /// <summary>გადაწყობა დაიწყო (ფონური thread-იდან) — ეკრანზე დარჩენილი ხელსაწყოები შეიძლება დაიხუროს.</summary>
    public event Action? Saving;

    /// <summary>პროგრამიდან გამოსვლისას: გადაწყობა აღარ გვინდა — ფაილი ისედაც იკითხება.</summary>
    public void SkipSaving()
    {
        _skipSaving = true;
        try { _saveCancel?.Cancel(); } catch (ObjectDisposedException) { }
    }

    /// <summary>ჩაწერა წარმატებით დასრულდა და ფაილი ჩაწერილია (ფონური thread-იდან).</summary>
    public event Action<string>? Completed;
    /// <summary>ჩაწერა შეწყდა შეცდომით (ფონური thread-იდან).</summary>
    public event Action<string>? Failed;

    /// <summary>სისტემის აუდიო მოწყობილობები (სახელი, id). input=true — მიკროფონები.</summary>
    public static List<(string Name, string Id)> GetAudioDevices(bool input)
    {
        var list = new List<(string, string)>();
        try
        {
            var src = input ? AudioDeviceSource.InputDevices : AudioDeviceSource.OutputDevices;
            foreach (var d in Recorder.GetSystemAudioDevices(src))
                list.Add((d.FriendlyName, d.DeviceName));
        }
        catch (Exception ex) { AppLog.Write("GetAudioDevices", ex); }
        return list;
    }

    // ── გადიდება ჩაწერისას ──────────────────────────────────
    // ვიდეოს ზომა უცვლელია; იცვლება მხოლოდ ის, თუ ეკრანის რომელი ნაწილი ივსებს კადრს
    private string? _viewSourceId;      // null = გადიდება შეუძლებელია (ფანჯრის ჩაწერა)
    private Point _displayOrigin;

    /// <summary>ჩასაწერი არე ეკრანის კოორდინატებით; ცარიელია, როცა გადიდება შეუძლებელია.</summary>
    public Rectangle CaptureArea { get; private set; }

    /// <summary>კადრში აჩვენებს მხოლოდ view-ს (ეკრანის კოორდინატები, CaptureArea-ს შიგნით).</summary>
    public bool SetView(Rectangle view)
    {
        if (_recorder == null || !IsRecording || IsSaving || _viewSourceId == null) return false;
        view.Intersect(CaptureArea);
        if (view.Width < 16 || view.Height < 16) return false;
        try
        {
            return _recorder.GetDynamicOptionsBuilder()
                .SetSourceRectForRecordingSource(_viewSourceId,
                    new ScreenRect(view.X - _displayOrigin.X, view.Y - _displayOrigin.Y, view.Width, view.Height))
                .Apply();
        }
        catch (Exception ex) { AppLog.Write("RecorderService.SetView", ex); return false; }
    }

    // ხმის მიმდინარე მდგომარეობა — ბიბლიოთეკას ოთხივე ერთად უნდა გადაეცეს
    private bool _micOn, _spkOn;
    private float _micVol = 1f, _spkVol = 1f;
    public bool MicOn => _micOn;
    public bool SpeakerOn => _spkOn;

    private static float Volume(int percent) => Math.Clamp(percent, 0, 100) / 100f;

    /// <summary>მიკროფონის / სისტემის ხმის ჩართვა-გამორთვა ჩაწერის დროს.</summary>
    public void SetAudioEnabled(bool mic, bool speaker) { _micOn = mic; _spkOn = speaker; ApplyAudio(); }

    /// <summary>ხმის სიმაღლე ჩაწერის დროს (0..100).</summary>
    public void SetVolumes(int mic, int speaker) { _micVol = Volume(mic); _spkVol = Volume(speaker); ApplyAudio(); }

    private void ApplyAudio()
    {
        if (_recorder == null || !IsRecording || IsSaving) return;
        try
        {
            _recorder.GetDynamicOptionsBuilder()
                .SetDynamicAudioOptions(new DynamicAudioOptions
                {
                    IsInputDeviceEnabled = _micOn, IsOutputDeviceEnabled = _spkOn,
                    InputVolume = _micVol, OutputVolume = _spkVol
                })
                .Apply();
        }
        catch (Exception ex) { AppLog.Write("RecorderService.ApplyAudio", ex); }
    }

    private static int BitrateFor(AppSettings cfg)
    {
        int baseRate = cfg.Quality switch { 0 => 4_000_000, 2 => 16_000_000, _ => 8_000_000 };
        return cfg.Fps >= 60 ? (int)(baseRate * 1.5) : baseRate;
    }

    public void Start(string outputPath, bool recordMic, bool recordSpeaker,
                      CaptureSourceItem selectedSource, AppSettings cfg, Rectangle? region = null)
    {
        if (IsRecording) return;
        DisposeRecorder();
        _skipSaving = false;
        bool fragmented = cfg.CrashProtection;

        _micOn = recordMic; _spkOn = recordSpeaker;
        _micVol = Volume(cfg.MicVolume); _spkVol = Volume(cfg.SpeakerVolume);

        // აუდიო ბილიკი ყოველთვის იქმნება, რომ ჩაწერის დროს ხმის ჩართვა შეიძლებოდეს
        var audioOptions = new AudioOptions
        {
            IsAudioEnabled = true,
            IsOutputDeviceEnabled = _spkOn,
            IsInputDeviceEnabled = _micOn,
            InputVolume = _micVol,
            OutputVolume = _spkVol
        };
        if (!string.IsNullOrEmpty(cfg.SpeakerDeviceId)) audioOptions.AudioOutputDevice = cfg.SpeakerDeviceId;
        if (!string.IsNullOrEmpty(cfg.MicDeviceId))     audioOptions.AudioInputDevice  = cfg.MicDeviceId;

        var videoSources = new List<RecordingSourceBase>();
        _viewSourceId = null;
        CaptureArea = Rectangle.Empty;
        ScreenSize? frameSize = null;

        // მონიტორის / არეს წყარო: კადრის ზომა ფიქსირდება, რომ ამოჭრილი ნაწილი მასზე გაიჭიმოს
        void AddDisplay(DisplayRecordingSource source, Rectangle area, Point origin)
        {
            var size = new ScreenSize(area.Width, area.Height);
            source.OutputSize = size;
            source.Stretch = StretchMode.Uniform;
            frameSize = size;
            videoSources.Add(source);
            _viewSourceId = source.ID;
            _displayOrigin = origin;
            CaptureArea = area;
        }

        if (selectedSource.IsWindow)
        {
            videoSources.Add(new WindowRecordingSource(selectedSource.Handle));
        }
        else if (selectedSource.IsRegion && region is Rectangle rg)
        {
            var scr = Screen.FromRectangle(rg);
            var rel = Rectangle.Intersect(
                new Rectangle(rg.X - scr.Bounds.X, rg.Y - scr.Bounds.Y, rg.Width, rg.Height),
                new Rectangle(0, 0, scr.Bounds.Width, scr.Bounds.Height));
            rel = new Rectangle(rel.X, rel.Y, rel.Width & ~1, rel.Height & ~1);
            AddDisplay(new DisplayRecordingSource(scr.DeviceName)
            {
                SourceRect = new ScreenRect(rel.Left, rel.Top, rel.Width, rel.Height)
            }, new Rectangle(scr.Bounds.X + rel.X, scr.Bounds.Y + rel.Y, rel.Width, rel.Height), scr.Bounds.Location);
        }
        else
        {
            var source = new DisplayRecordingSource(selectedSource.DeviceName);
            var scr = Array.Find(Screen.AllScreens, x => x.DeviceName == selectedSource.DeviceName);
            if (scr != null)
                AddDisplay(source, new Rectangle(scr.Bounds.X, scr.Bounds.Y, scr.Bounds.Width & ~1, scr.Bounds.Height & ~1),
                           scr.Bounds.Location);
            else videoSources.Add(source);
        }

        var options = new RecorderOptions
        {
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Bitrate = BitrateFor(cfg),
                Framerate = cfg.Fps >= 60 ? 60 : 30,
                IsHardwareEncodingEnabled = cfg.HardwareEncoding,
                // ფრაგმენტებად ჩაწერა: გათიშვისას უკვე ჩაწერილი ნაწილი იკითხება
                IsFragmentedMp4Enabled = cfg.CrashProtection
            },
            AudioOptions = audioOptions,
            MouseOptions = new MouseOptions
            {
                IsMousePointerEnabled = cfg.ShowCursor,
                IsMouseClicksDetected = cfg.ShowCursor && cfg.ClickHighlight
            },
            SourceOptions = new SourceOptions
            {
                RecordingSources = videoSources
            }
        };

        if (frameSize != null)
            options.OutputOptions = new OutputOptions { OutputFrameSize = frameSize, Stretch = StretchMode.Uniform };

        var rec = Recorder.CreateRecorder(options);
        rec.OnRecordingComplete += (_, e) =>
        {
            string file = e.FilePath ?? outputPath;
            IsPaused = false;
            if (fragmented) MakeOrdinaryMp4(file);
            IsRecording = false;
            Completed?.Invoke(file);
        };
        rec.OnRecordingFailed += (_, e) =>
        {
            IsRecording = false; IsPaused = false;
            Failed?.Invoke(e.Error ?? "Unknown recording error");
        };

        _recorder = rec;
        try
        {
            rec.Record(outputPath);
        }
        catch
        {
            DisposeRecorder();
            throw;
        }
        IsRecording = true;
        IsPaused = false;
    }

    // დაცვისთვის ფრაგმენტებად ჩაწერილი ფაილი ნორმალური დასრულების შემდეგ ჩვეულებრივ MP4-ად იქცევა.
    // ვერ მოხერხდა — რჩება ისე, როგორც ჩაიწერა.
    private void MakeOrdinaryMp4(string file)
    {
        if (_skipSaving) return;
        using var cancel = new System.Threading.CancellationTokenSource();
        _saveCancel = cancel;
        SaveProgress = 0;
        IsSaving = true;
        try
        {
            Saving?.Invoke();
            if (!_skipSaving) Mp4Finalizer.Finalize(file, p => SaveProgress = p, cancel.Token);
        }
        catch (Exception ex) { AppLog.Write("RecorderService.MakeOrdinaryMp4", ex); }
        finally { IsSaving = false; _saveCancel = null; }
    }

    public void Pause()
    {
        if (_recorder != null && IsRecording && !IsSaving && !IsPaused)
        {
            _recorder.Pause();
            IsPaused = true;
        }
    }

    public void Resume()
    {
        if (_recorder != null && IsRecording && IsPaused)
        {
            _recorder.Resume();
            IsPaused = false;
        }
    }

    public void Stop()
    {
        if (_recorder != null && IsRecording && !IsSaving)
        {
            // IsRecording-ს OnRecordingComplete/Failed ანულებს; აქ მხოლოდ ვაჩერებთ.
            _recorder.Stop();
            IsPaused = false;
        }
    }

    private void DisposeRecorder()
    {
        try { _recorder?.Dispose(); } catch { }
        _recorder = null;
    }
}
