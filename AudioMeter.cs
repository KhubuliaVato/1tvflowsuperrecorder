using System;
using NAudio.CoreAudioApi;

// ნამდვილი აუდიო მრიცხველი Windows Core Audio-ით (NAudio).
// აბრუნებს default დინამიკისა და მიკროფონის რეალურ peak დონეს (0..1).
public static class AudioMeter
{
    private static MMDeviceEnumerator? _enumerator;
    private static MMDevice? _speakerDevice;
    private static MMDevice? _micDevice;
    private static readonly object _lock = new object();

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

                _speakerDevice?.Dispose();
                _micDevice?.Dispose();
                _speakerDevice = null;
                _micDevice = null;

                if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
                    _speakerDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

                if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia))
                    _micDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            }
            catch { /* იგნორი — შემდეგ წაკითხვაზე ისევ ვცდით */ }
        }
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