using System;
using System.Collections.Generic;
using ScreenRecorderLib;

public class RecorderService
{
    private Recorder? _recorder;
    public bool IsRecording { get; private set; }
    public bool IsPaused { get; private set; }

    public void Start(string outputPath, bool recordMic, bool recordSpeaker, CaptureSourceItem selectedSource)
    {
        var audioOptions = new AudioOptions
        {
            IsAudioEnabled = recordMic || recordSpeaker,
            IsOutputDeviceEnabled = recordSpeaker,
            IsInputDeviceEnabled = recordMic
        };

        var videoSources = new List<RecordingSourceBase>();

        if (selectedSource.IsWindow)
        {
            videoSources.Add(new WindowRecordingSource(selectedSource.Handle));
        }
        else
        {
            videoSources.Add(new DisplayRecordingSource(selectedSource.DeviceName));
        }

        var options = new RecorderOptions
        {
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Bitrate = 8000000,
                Framerate = 60,
                IsHardwareEncodingEnabled = false
            },
            AudioOptions = audioOptions,
            SourceOptions = new SourceOptions
            {
                RecordingSources = videoSources
            }
        };

        _recorder = Recorder.CreateRecorder(options);
        _recorder.Record(outputPath);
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
            _recorder.Stop();
            IsRecording = false;
            IsPaused = false;
        }
    }
}