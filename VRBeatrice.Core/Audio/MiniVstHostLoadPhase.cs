namespace VRBeatrice.Core.Audio;

internal enum MiniVstHostLoadPhase
{
    /// <summary>No process, or host stopped after a successful run.</summary>
    Idle,

    /// <summary>Process started; waiting for stdout line <c>0</c>.</summary>
    Loading,

    /// <summary>Host printed <c>0</c> — model load complete.</summary>
    Ready,

    /// <summary>Beatrice editor open — waiting for user Save / Saved handshake.</summary>
    AddingModel,

    /// <summary>Process exited before signalling ready, or failed to start.</summary>
    Failed,
}
