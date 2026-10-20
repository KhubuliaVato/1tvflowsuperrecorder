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

        var audioOptions = new AudioOptions
        {
            IsAudioEnabled = recordMic || recordSpeaker,
            IsOutputDeviceEnabled = recordSpeaker,
            IsInputDeviceEnabled = recordMic
        };
        if (!string.IsNullOrEmpty(cfg.SpeakerDeviceId)) audioOptions.AudioOutputDevice = cfg.SpeakerDeviceId;
        if (!string.IsNullOrEmpty(cfg.MicDeviceId))     audioOptions.AudioInputDevice  = cfg.MicDeviceId;

        var videoSources = new List<RecordingSourceBase>();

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
            videoSources.Add(new DisplayRecordingSource(scr.DeviceName)
            {
                SourceRect = new ScreenRect(rel.Left, rel.Top, rel.Width, rel.Height)
            });
        }
        else
        {
            videoSources.Add(new DisplayRecordingSource(selectedSource.DeviceName));
        }

        var options = new RecorderOptions
        {
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Bitrate = BitrateFor(cfg),
                Framerate = cfg.Fps >= 60 ? 60 : 30,
                IsHardwareEncodingEnabled = cfg.HardwareEncoding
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

        var rec = Recorder.CreateRecorder(options);
        rec.OnRecordingComplete += (_, e) =>
        {
            IsRecording = false; IsPaused = false;
            Completed?.Invoke(e.FilePath ?? outputPath);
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

    public void Pause()
    {
        if (_recorder != null && IsRecording && !IsPaused)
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
        if (_recorder != null && IsRecording)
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
