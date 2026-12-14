using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace TomatoMix.Services;

/// <summary>
/// Mirrors everything played on a source render device to a second render device
/// by capturing the source via WASAPI loopback and re-playing it on the target.
/// </summary>
public class AudioMirrorEngine : IDisposable
{
    private WasapiLoopbackCapture? _capture;
    private WasapiOut? _output;
    private BufferedWaveProvider? _buffer;
    private readonly object _lock = new();

    public bool IsRunning { get; private set; }

    public bool Start(MMDevice? sourceDevice, MMDevice? targetDevice)
    {
        Stop();
        if (sourceDevice == null || targetDevice == null || sourceDevice.ID == targetDevice.ID) return false;

        lock (_lock)
        {
            try
            {
                _capture = new WasapiLoopbackCapture(sourceDevice);
                _buffer = new BufferedWaveProvider(_capture.WaveFormat)
                {
                    DiscardOnBufferOverflow = true,
                    BufferDuration = TimeSpan.FromMilliseconds(300),
                    ReadFully = true
                };

                _capture.DataAvailable += (_, e) =>
                {
                    if (e.BytesRecorded > 0) _buffer?.AddSamples(e.Buffer, 0, e.BytesRecorded);
                };

                _output = new WasapiOut(targetDevice, AudioClientShareMode.Shared, true, 60);
                _output.Init(_buffer);
                _capture.StartRecording();
                _output.Play();
                IsRunning = true;
                return true;
            }
            catch
            {
                StopInternal();
                return false;
            }
        }
    }

    public void Stop()
    {
        lock (_lock) StopInternal();
    }

    private void StopInternal()
    {
        IsRunning = false;
        try
        {
            _capture?.StopRecording();
            _capture?.Dispose();
        }
        catch
        {
        }
        _capture = null;

        try
        {
            _output?.Stop();
            _output?.Dispose();
        }
        catch
        {
        }
        _output = null;
        _buffer = null;
    }

    public void Dispose() => Stop();
}
