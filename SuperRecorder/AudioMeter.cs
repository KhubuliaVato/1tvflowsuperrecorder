using System;
using NAudio.CoreAudioApi;
using NAudio.Wave;

// ნამდვილი აუდიო მრიცხველი Windows Core Audio-ით (NAudio).
// აბრუნებს default დინამიკისა და მიკროფონის რეალურ peak დონეს (0..1).
public static class AudioMeter
{
    private static MMDeviceEnumerator? _enumerator;
    private static MMDevice? _speakerDevice;
    private static MMDevice? _micDevice;
    private static readonly object _lock = new object();
    private static WasapiCapture? _micCapture;   // silent capture — activates meter
    private static bool _micWanted;              // მონიტორინგი ჩართული უნდა იყოს
    private static long _lastCheck;

    /// <summary>არჩეული მოწყობილობის id (ცარიელი = სისტემის default).</summary>
    public static string PreferredMicId = "";
    public static string PreferredSpeakerId = "";

    private static MMDevice? TryGet(string id)
    {
        if (string.IsNullOrEmpty(id) || _enumerator == null) return null;
        try
        {
            var d = _enumerator.GetDevice(id);
            return d.State == DeviceState.Active ? d : null;
        }
        catch { return null; }
    }

    static AudioMeter()
    {
        try
        {
            _enumerator = new MMDeviceEnumerator();
            RefreshDevices();
        }
        catch { /* აუდიო მოწყობილობა შეიძლება არ იყოს — მერე ვცადოთ */ }
    }

    private static MMDevice? ResolveSpeaker()
    {
        if (_enumerator == null) return null;
        var d = TryGet(PreferredSpeakerId);
        if (d == null && _enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            d = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        return d;
    }

    // Communications პრიორიტეტი — mic-ი ჩვეულებრივ ამ Role-ით არის registered
    private static MMDevice? ResolveMic()
    {
        if (_enumerator == null) return null;
        var d = TryGet(PreferredMicId);
        if (d != null) return d;
        if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications))
            return _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
        if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia))
            return _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
        return null;
    }

    // ხელახლა იღებს default დინამიკსა და მიკროფონს (მაგ. მოწყობილობის შეცვლისას).
    // თუ მიკროფონის მონიტორინგი ჩართული უნდა იყოს — ახალ მოწყობილობაზე ხელახლა ირთვება.
    public static void RefreshDevices()
    {
        lock (_lock)
        {
            try
            {
                _enumerator ??= new MMDeviceEnumerator();

                StopMicCaptureUnsafe();
                _speakerDevice?.Dispose();
                _micDevice?.Dispose();
                _speakerDevice = null;
                _micDevice = null;

                _speakerDevice = ResolveSpeaker();
                _micDevice = ResolveMic();
            }
            catch { /* იგნორი — შემდეგ შემოწმებაზე ისევ ვცდით */ }

            if (_micWanted) StartCaptureUnsafe();
        }
    }

    // ყოველ 2 წამში ვამოწმებთ: ხომ არ შეიცვალა/გაითიშა მოწყობილობა, ხომ არ გაჩერდა capture.
    // (მოწყობილობის არარსებობისას ყოველ tick-ზე თავიდან ცდა აღარ ხდება)
    private static void EnsureCurrentUnsafe()
    {
        long now = Environment.TickCount64;
        if (now - _lastCheck < 2000) return;
        _lastCheck = now;

        try
        {
            using var spk = ResolveSpeaker();
            using var mic = ResolveMic();
            bool captureDead = _micWanted && mic != null
                && (_micCapture == null || _micCapture.CaptureState == CaptureState.Stopped);
            if (spk?.ID != _speakerDevice?.ID || mic?.ID != _micDevice?.ID || captureDead)
                RefreshDevices();
        }
        catch { }
    }

    /// <summary>მიკროფონის silent capture — ააქტივებს AudioMeterInformation-ს.</summary>
    public static void StartMicMonitoring()
    {
        lock (_lock)
        {
            _micWanted = true;
            StartCaptureUnsafe();
        }
    }

    private static void StartCaptureUnsafe()
    {
        StopMicCaptureUnsafe();
        if (_micDevice == null) return;
        try
        {
            _micCapture = new WasapiCapture(_micDevice);
            _micCapture.DataAvailable += (_, _) => { };  // silent — მხოლოდ meter-ისთვის
            _micCapture.StartRecording();
        }
        catch (Exception ex)
        {
            AppLog.Write("AudioMeter.StartMicMonitoring", ex);
            StopMicCaptureUnsafe();
        }
    }

    public static void StopMicMonitoring()
    {
        lock (_lock)
        {
            _micWanted = false;
            StopMicCaptureUnsafe();
        }
    }

    private static void StopMicCaptureUnsafe()
    {
        try { _micCapture?.StopRecording(); _micCapture?.Dispose(); } catch { }
        _micCapture = null;
    }

    // დინამიკის რეალური დონე (0..1). ხმა ისმის → მრიცხველი მოძრაობს.
    public static float GetSpeakerPeak()
    {
        lock (_lock)
        {
            EnsureCurrentUnsafe();
            try { return _speakerDevice?.AudioMeterInformation.MasterPeakValue ?? 0f; }
            catch { return 0f; }
        }
    }

    // მიკროფონის რეალური დონე (0..1).
    public static float GetMicPeak()
    {
        lock (_lock)
        {
            EnsureCurrentUnsafe();
            try { return _micDevice?.AudioMeterInformation.MasterPeakValue ?? 0f; }
            catch { return 0f; }
        }
    }
}