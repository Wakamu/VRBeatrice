using System.Globalization;
using System.IO.Pipes;
using System.Text;

namespace VRBeatrice.Core.Audio;

/// <summary>Sends lines to <c>MiniVSTHost.exe</c> over the <c>MiniVSTHost</c> named pipe (client side).</summary>
internal static class MiniVstHostPipeClient
{
    internal const string PipeName = "MiniVSTHost";
    internal const int PluginIndexBeatrice = 0;
    internal const int PluginIndexVerb = 1;
    private const int TimeoutMs = 5000;

    /// <summary>
    /// Pushes Bypass and Time for the verb plug-in. Bypass is 1 when reverb is bypassed/disabled in the overlay, 0 when enabled.
    /// </summary>
    public static void PushVerbBypassAndTime(bool reverbEnabled, float amountZeroToOne)
    {
        var bypass = reverbEnabled ? 0 : 1;
        var timeFormatted = Math.Clamp(amountZeroToOne, 0f, 1f);
        var timeStr = timeFormatted.ToString("0.0", CultureInfo.InvariantCulture);
        var bypassLine = $"PARAM|{PluginIndexVerb}|Bypass|{bypass}";
        var timeLine = $"PARAM|{PluginIndexVerb}|Time|{timeStr}";
        Console.WriteLine("MiniVSTHost pipe payloads ({0}) →", PipeName);
        Console.WriteLine(bypassLine);
        Console.WriteLine(timeLine);
        _ = Task.Run(() => TrySendLines(bypassLine, timeLine));
    }

    /// <summary>Opens the Beatrice editor for a new model slot (<c>UI|0|slot|1</c>).</summary>
    public static void OpenModelEditor(int slot) =>
        SendLine($"UI|{PluginIndexBeatrice}|{slot}|1");

    /// <summary>Asks the host to write a plug-in chunk (<c>SAVE|0|path</c>).</summary>
    public static void RequestSaveChunk(string chunkPath) =>
        SendLine($"SAVE|{PluginIndexBeatrice}|{chunkPath}");

    public static void SendLine(string line)
    {
        Console.WriteLine("MiniVSTHost pipe → {0}", line);
        _ = Task.Run(() => TrySendLines(line));
    }

    private static void TrySendLines(params string[] lines)
    {
        var enc = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        foreach (var line in lines)
        {
            try
            {
                using var pipeClient = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                pipeClient.Connect(TimeoutMs);
                var data = enc.GetBytes(line);
                pipeClient.Write(data, 0, data.Length);
                pipeClient.Flush();
            }
            catch (TimeoutException)
            {
                Console.Error.WriteLine(
                    "MiniVSTHost pipe: connect timed out ({0} ms). Is MiniVSTHost listening on '{1}'?",
                    TimeoutMs,
                    PipeName);
                return;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("MiniVSTHost pipe send failed ({0}): {1}", line, ex.Message);
                return;
            }
        }
    }
}
