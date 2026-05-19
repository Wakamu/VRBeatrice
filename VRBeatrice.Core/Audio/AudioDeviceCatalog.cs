using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VRBeatrice.Core.Audio;

internal static class AudioDeviceCatalog
{
    public static IReadOnlyList<AudioDeviceInfo> ListDevices(
        AudioDeviceDirection direction,
        AudioBackendKind? filter = null)
    {
        var devices = new List<AudioDeviceInfo>();

        if (filter is null or AudioBackendKind.Wasapi)
        {
            devices.AddRange(direction == AudioDeviceDirection.Input
                ? EnumerateWasapiDevices(DataFlow.Capture)
                : EnumerateWasapiDevices(DataFlow.Render));
        }

        if (filter is null or AudioBackendKind.Asio)
            devices.AddRange(EnumerateAsioDrivers());

        return devices
            .OrderBy(d => d.Backend)
            .ThenBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IEnumerable<AudioDeviceInfo> EnumerateWasapiDevices(DataFlow flow)
    {
        MMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                yield return new AudioDeviceInfo(
                    AudioBackendKind.Wasapi,
                    device.ID,
                    device.FriendlyName);
            }
        }
        finally
        {
            enumerator?.Dispose();
        }
    }

    private static IEnumerable<AudioDeviceInfo> EnumerateAsioDrivers()
    {
        string[] driverNames;
        try
        {
            driverNames = AsioOut.GetDriverNames();
        }
        catch (Exception)
        {
            yield break;
        }

        foreach (var driverName in driverNames)
        {
            if (string.IsNullOrWhiteSpace(driverName))
                continue;

            yield return new AudioDeviceInfo(
                AudioBackendKind.Asio,
                driverName,
                driverName);
        }
    }
}
