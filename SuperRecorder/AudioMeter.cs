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

    // ხელახლა იღებს default დინამიკსა და მიკროფონს (მაგ. მოწყობილობის შეცვლისას).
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

                _speakerDevice = TryGet(PreferredSpeakerId);
                if (_speakerDevice == null && _enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
                    _speakerDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

                // Communications პრიორიტეტი — mic-ი ჩვეულებრივ ამ Role-ით არის registered
                _micDevice = TryGet(PreferredMicId);
                if (_micDevice != null) { }
                else if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications))
                    _micDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                else if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia))
                    _micDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            }
            catch { /* იგნორი — შემდეგ წაკითხვაზე ისევ ვცდით */ }
        }
    }

    /// <summary>მიკროფონის silent capture — ააქტივებს AudioMeterInformation-ს.</summary>
    public static void StartMicMonitoring()
    {
        lock (_lock)
        {
            if (_micDevice == null) return;
            StopMicCaptureUnsafe();
            try
            {
                _micCapture = new WasapiCapture(_micDevice);
                _micCapture.DataAvailable += (_, _) => { };  // silent — მხოლოდ meter-ისთვის
                _micCapture.StartRecording();
            }
            catch (Exception ex) { AppLog.Write("AudioMeter.StartMicMonitoring", ex); _micCapture = null; }
        }
    }

    public static void StopMicMonitoring()
    {
        lock (_lock) { StopMicCaptureUnsafe(); }
    }

    private static void StopMicCaptureUnsafe()
    {
        try { _micCapture?.StopRecording(); _micCapture?.Dispose(); } catch { }
        _micCapture = null;
    }

    public static void Reset() { }

    // დინამიკის რეალური დონე (0..1). ხმა ისმის → მრიცხველი მოძრაობს.
    public static float GetSpeakerPeak()
    {
        lock (_lock)
        {
            try
            {
                if (_speakerDevice == null) RefreshDevices();
                return _speakerDevice?.AudioMeterInformation.MasterPeakValue ?? 0f;
            }
            catch
            {
                try { RefreshDevices(); } catch { }
                return 0f;
            }
        }
    }

    // მიკროფონის რეალური დონე (0..1).
    public static float GetMicPeak()
    {
        lock (_lock)
        {
            try
            {
                if (_micDevice == null) RefreshDevices();
                return _micDevice?.AudioMeterInformation.MasterPeakValue ?? 0f;
            }
            catch
            {
                try { RefreshDevices(); } catch { }
                return 0f;
            }
        }
    }
}