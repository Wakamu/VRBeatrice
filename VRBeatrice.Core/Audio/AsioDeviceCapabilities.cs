using NAudio.Wave.Asio;

namespace VRBeatrice.Core.Audio;

internal sealed class AsioDeviceCapabilities
{
    public int InputChannelCount { get; }
    public int OutputChannelCount { get; }
    public IReadOnlyList<string> InputChannelNames { get; }
    public IReadOnlyList<string> OutputChannelNames { get; }

    private AsioDeviceCapabilities(
        int inputChannelCount,
        int outputChannelCount,
        IReadOnlyList<string> inputChannelNames,
        IReadOnlyList<string> outputChannelNames)
    {
        InputChannelCount = inputChannelCount;
        OutputChannelCount = outputChannelCount;
        InputChannelNames = inputChannelNames;
        OutputChannelNames = outputChannelNames;
    }

    public static AsioDeviceCapabilities? TryQuery(string? driverName)
    {
        if (string.IsNullOrWhiteSpace(driverName))
            return null;

        try
        {
            return AsioProbeRunner.Invoke(() => QueryOnStaThread(driverName));
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                "ASIO capability query failed for '{0}': {1}{2}",
                driverName,
                ex.Message,
                ex.InnerException is null ? "" : $" ({ex.InnerException.Message})");
            return null;
        }
    }

    private static AsioDeviceCapabilities? QueryOnStaThread(string driverName)
    {
        MiniVstHostLauncher.ReleaseForAsioProbe();

        AsioDriver? driver = null;
        try
        {
            driver = AsioDriver.GetAsioDriverByName(driverName);
            var hwnd = AsioProbeRunner.MessageWindowHandle;
            if (!driver.Init(hwnd))
            {
                Console.WriteLine(
                    "ASIO Init failed for '{0}': {1}",
                    driverName,
                    driver.GetErrorMessage());
                return null;
            }

            driver.GetChannels(out var inputCount, out var outputCount);
            inputCount = Math.Max(0, inputCount);
            outputCount = Math.Max(0, outputCount);

            return new AsioDeviceCapabilities(
                inputCount,
                outputCount,
                ReadChannelNames(driver, inputCount, isInput: true),
                ReadChannelNames(driver, outputCount, isInput: false));
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                "ASIO capability query failed for '{0}': {1}{2}",
                driverName,
                ex.Message,
                ex.InnerException is null ? "" : $" ({ex.InnerException.Message})");
            return null;
        }
        finally
        {
            if (driver is not null)
            {
                try
                {
                    driver.DisposeBuffers();
                }
                catch
                {
                }

                try
                {
                    driver.ReleaseComAsioDriver();
                }
                catch
                {
                }
            }
        }
    }

    private static IReadOnlyList<string> ReadChannelNames(AsioDriver driver, int count, bool isInput)
    {
        if (count <= 0)
            return Array.Empty<string>();

        var names = new string[count];
        for (var i = 0; i < count; i++)
        {
            var info = driver.GetChannelInfo(i, isInput);
            names[i] = string.IsNullOrWhiteSpace(info.name) ? $"Channel {i + 1}" : info.name.Trim();
        }

        return names;
    }
}
