namespace VRBeatrice.Core.Ui;

internal sealed class OverlayUiHostActions(Action requestQuit, Action requestHide)
{
    public Action RequestQuit { get; } = requestQuit;
    public Action RequestHide { get; } = requestHide;
}
